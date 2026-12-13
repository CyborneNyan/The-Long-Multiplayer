using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using Container = Il2Cpp.Container;
using ContainerManager = Il2Cpp.ContainerManager;
using ObjectGuid = Il2Cpp.ObjectGuid;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.2: durchsuchte Container synchron (entschieden 2026-12-13: beim anderen leeren, für die Sitzung merken).
    /// Durchsucht ein Spieler einen Container, wird er beim Mitspieler als durchsucht markiert und geleert.
    /// Der Inhalt selbst wird nicht übertragen (Items folgen in 3.3).
    /// Beide Seiten merken sich die Einträge der Sitzung; der Host schickt beim Verbinden alle gemerkten Einträge.
    /// Angewendet wird nur, was ein anderer durchsucht hat, und jeder Eintrag nur einmal pro Sitzung.
    /// Erkannt wird durch regelmäßige Prüfung von ContainerManager.m_Containers (Feld m_Inspected), nicht per Patch:
    /// Container.MarkAsInspected wird im Spiel nicht als eigene Methode aufgerufen (Test 2026-12-13, vermutlich eingebettet).
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class ContainerSync
    {
        private sealed class Entry
        {
            public string Scene;
            public string Guid;
            public ulong SearchedBy;
            public bool Applied;
            public bool NotFoundLogged;
            public bool Opened;
        }

        // Schlüssel: Szene + "|" + GUID
        private static readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        private static float _lastCheck = float.NegativeInfinity;
        private static float _lastPoll = float.NegativeInfinity;
        // Bereits durchsuchte Container der aktuellen Szene (Instanz-ID), damit nur neu durchsuchte gemeldet werden
        private static readonly HashSet<int> _knownInspected = new HashSet<int>();
        private static string _knownScene;
        private static bool _registered;

        /// <summary>true, während die Mod selbst einen Container markiert (Patch soll das nicht melden).</summary>
        public static bool Applying { get; private set; }

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            MessageRouter.Register(MessageId.ContainerSearched, OnContainerSearched);
            PeerConnections.Connected += OnPeerConnected;
            PeerConnections.Removed += OnPeerRemoved;
            NetworkSession.Ended += () =>
            {
                _entries.Clear();
                _knownInspected.Clear();
                _knownScene = null;
                _lastCheck = _lastPoll = float.NegativeInfinity;
            };
        }

        /// <summary>Alle Container der Szene prüfen: neu als durchsucht markierte melden.</summary>
        private static void Poll(float now)
        {
            if (!WorldIds.LocalReady(now) || now - _lastPoll < Config.ContainerCheckSeconds) return;
            _lastPoll = now;
            string scene = PlayerSync.LocalScene;
            bool baseline = scene != _knownScene; // erste Prüfung in der Szene: nur merken
            if (baseline)
            {
                _knownInspected.Clear();
                _knownScene = scene;
            }

            var containers = ContainerManager.m_Containers;
            if (containers == null) return;
            for (int i = 0; i < containers.Count; i++)
            {
                Container container = containers[i];
                if (container == null || !container.m_Inspected) continue;
                if (!_knownInspected.Add(container.GetInstanceID()) || baseline) continue;
                OnLocalSearched(container);
            }
        }

        /// <summary>Eigener Spieler hat einen Container durchsucht.</summary>
        private static void OnLocalSearched(Container container)
        {
            if (Applying || container == null) return;
            if (PeerConnections.GetConnected().Count == 0) return;
            string scene = PlayerSync.LocalScene;
            if (scene == null) return;

            string guid = GetGuid(container);
            if (string.IsNullOrEmpty(guid))
            {
                Log.Warning($"ContainerSync: durchsuchter Container '{container.name}' hat keine GUID, nicht gemeldet");
                return;
            }

            string key = Key(scene, guid);
            if (_entries.ContainsKey(key)) return;
            ulong self = NetworkSession.LocalSteamId;
            _entries[key] = new Entry { Scene = scene, Guid = guid, SearchedBy = self, Applied = true };
            Log.Info($"ContainerSync: Container '{container.name}' in {scene} durchsucht ({guid}), an Mitspieler gemeldet");
            SendToAll(Build(scene, guid, self));
        }

        /// <summary>Jeden Frame: gemerkte Einträge der eigenen Szene anwenden, sobald die Szene geladen ist.</summary>
        public static void Update(float now)
        {
            Poll(now);
            if (_entries.Count == 0) return;
            string scene = PlayerSync.LocalScene;
            if (scene == null) return;
            if (now - PlayerSync.LocalSceneChangedAt < Config.SceneSettleSeconds) return;
            if (now - _lastCheck < Config.ContainerCheckSeconds) return;
            _lastCheck = now;

            foreach (Entry entry in _entries.Values)
            {
                if (entry.Applied || entry.Scene != scene) continue;
                TryApply(entry);
            }
        }

        // ---- Empfang ----

        private static void OnContainerSearched(ulong sender, MessageReader reader)
        {
            string scene = reader.ReadString();
            string guid = reader.ReadString();
            ulong searchedBy = reader.ReadULong();
            if (!PeerConnections.IsConnected(sender)) return;

            string key = Key(scene, guid);
            if (_entries.ContainsKey(key)) return;
            bool own = searchedBy == NetworkSession.LocalSteamId;
            _entries[key] = new Entry { Scene = scene, Guid = guid, SearchedBy = searchedBy, Applied = own };
            if (own) return;

            Log.Info($"ContainerSync: {NetworkSession.GetName(searchedBy)} hat in {scene} einen Container durchsucht ({guid})");
            _lastCheck = float.NegativeInfinity; // in der eigenen Szene sofort anwenden
        }

        private static void OnPeerConnected(ulong steamId)
        {
            if (!PeerConnections.IsHost || _entries.Count == 0) return;
            Log.Info($"ContainerSync: {_entries.Count} gemerkte durchsuchte Container an {NetworkSession.GetName(steamId)} geschickt");
            foreach (Entry entry in _entries.Values)
                SteamP2P.Send(steamId, Build(entry.Scene, entry.Guid, entry.SearchedBy), reliable: true);
        }

        private static void OnPeerRemoved(ulong steamId)
        {
            // Der Client vergisst beim Verlassen alles; beim nächsten Verbinden schickt der Host seine Liste.
            if (PeerConnections.IsHost) return;
            _entries.Clear();
        }

        // ---- Anwenden ----

        private static void TryApply(Entry entry)
        {
            try
            {
                Container container = ContainerManager.FindContainerByGuid(entry.Guid);
                if (container == null)
                {
                    if (!entry.NotFoundLogged)
                    {
                        entry.NotFoundLogged = true;
                        Log.Warning($"ContainerSync: Container {entry.Guid} in {entry.Scene} nicht gefunden, versuche es weiter");
                    }
                    return;
                }

                if (container.m_Inspected)
                {
                    // Bereits lokal benutzt, z. B. als Lager vor dem erneuten Beitritt.
                    entry.Applied = entry.Opened = true;
                    return;
                }
                Applying = true;
                string result = Clear(container);
                entry.Applied = true;
                Log.Info($"ContainerSync: Container '{container.name}' in {entry.Scene} als durchsucht markiert und geleert (durchsucht von {NetworkSession.GetName(entry.SearchedBy)}; {result})");
            }
            catch (Exception ex)
            {
                entry.Applied = true; // nicht jede Sekunde erneut scheitern
                Log.Error($"ContainerSync: Container {entry.Guid} konnte nicht angewendet werden", ex);
            }
            finally
            {
                Applying = false;
            }
        }

        /// <summary>
        /// Aus den Patches: Container wird gerade geöffnet bzw. sein Inhalt angezeigt.
        /// Hat der Mitspieler ihn durchsucht, jetzt (erneut) leeren: Im Test 2026-12-13 war ein beim Betreten
        /// geleerter Container beim Öffnen wieder voll (das Spiel stellt den Inhalt danach wieder her).
        /// </summary>
        public static void BeforeOpen(Container container, string where)
        {
            if (Applying || container == null || _entries.Count == 0) return;
            try
            {
                string scene = PlayerSync.LocalScene;
                string guid = GetGuid(container);
                if (scene == null || guid == null) return;
                if (!_entries.TryGetValue(Key(scene, guid), out Entry entry)) return;
                if (entry.SearchedBy == NetworkSession.LocalSteamId) return; // selbst durchsucht: nicht anfassen
                if (entry.Opened) return;
                entry.Opened = true;
                if (!entry.Applied && container.m_Inspected)
                {
                    entry.Applied = true;
                    return;
                }

                Applying = true;
                string result = Clear(container);
                entry.Applied = true;
                Log.Info($"ContainerSync: Container '{container.name}' beim Öffnen ({where}) geleert, durchsucht von {NetworkSession.GetName(entry.SearchedBy)} ({result})");
            }
            catch (Exception ex)
            {
                Log.Error("ContainerSync: Container konnte beim Öffnen nicht geleert werden", ex);
            }
            finally
            {
                Applying = false;
            }
        }

        /// <summary>Container leeren und als durchsucht markieren. Gibt eine Beschreibung fürs Log zurück.</summary>
        private static string Clear(Container container)
        {
            int itemsBefore = container.m_Items != null ? container.m_Items.Count : -1;
            int pendingBefore = container.m_GearToInstantiate != null ? container.m_GearToInstantiate.Count : -1;
            bool wasNotPopulated = container.m_NotPopulated;
            container.MarkAsInspected();
            // MarkAsInspected allein reichte im Test nicht, daher die Felder direkt setzen.
            // Noch nicht befüllte Container würden ihren Inhalt sonst beim Öffnen erst auswürfeln.
            container.m_Inspected = true;
            container.m_NotPopulated = false;
            container.m_RolledSpawnChance = true;
            if (container.m_GearToInstantiate != null) container.m_GearToInstantiate.Clear();
            container.DestroyAllGear();
            int itemsAfter = container.m_Items != null ? container.m_Items.Count : -1;
            return $"vorher {itemsBefore} Gegenstände, {pendingBefore} ausstehend, unbefüllt {wasNotPopulated}; nachher {itemsAfter} Gegenstände, durchsucht {container.IsInspected()}, leer {container.IsEmpty()}";
        }

        // ---- Hilfen ----

        private static string GetGuid(Container container)
        {
            try
            {
                return ObjectGuid.GetGuidFromGameObject(container.gameObject);
            }
            catch (Exception ex)
            {
                Log.Error("ContainerSync: GUID konnte nicht gelesen werden", ex);
                return null;
            }
        }

        private static byte[] Build(string scene, string guid, ulong searchedBy) =>
            new MessageWriter(MessageId.ContainerSearched).WriteString(scene).WriteString(guid).WriteULong(searchedBy).ToArray();

        private static void SendToAll(byte[] data)
        {
            foreach (ulong id in PeerConnections.GetConnected())
                SteamP2P.Send(id, data, reliable: true);
        }

        private static string Key(string scene, string guid) => scene + "|" + guid;
    }
}
