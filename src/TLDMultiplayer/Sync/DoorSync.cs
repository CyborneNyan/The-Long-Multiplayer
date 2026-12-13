using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using UnityEngine;
using Lock = Il2Cpp.Lock;
using LockState = Il2Cpp.LockState;
using OpenClose = Il2Cpp.OpenClose;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.5: Türen und Interaktionen (entschieden 2026-12-13: Öffnen/Schließen und Aufbrechen).
    /// Schränke, Schubladen und Türen (OpenClose) gehen beim Mitspieler mit auf und zu;
    /// Schloss-Änderungen (Lock.SetLockState, z. B. aufgebrochen) werden übernommen.
    /// Kennung über WorldIds (GUID oder Pfad in der Szene); je Objekt gilt der letzte Stand, gemerkt für die Sitzung.
    /// Erkannt wird durch regelmäßige Prüfung aller OpenClose/Lock der Szene (m_IsOpen, m_LockState), nicht per Patch:
    /// Die gepatchten Methoden wurden im Test 2026-12-13 nie aufgerufen.
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class DoorSync
    {
        private static SessionRecords _records;
        private static bool _registered;
        private static float _lastPoll = float.NegativeInfinity;
        private static string _knownScene;
        // Letzter bekannter Stand je Objekt (Instanz-ID) der aktuellen Szene
        private static readonly Dictionary<int, bool> _knownOpen = new Dictionary<int, bool>();
        private static readonly Dictionary<int, LockState> _knownLock = new Dictionary<int, LockState>();

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            _records = new SessionRecords("DoorSync", Apply);
            MessageRouter.Register(MessageId.DoorState, OnReceived);
            MessageRouter.Register(MessageId.LockState, OnReceived);
            NetworkSession.Ended += () => { _knownScene = null; _knownOpen.Clear(); _knownLock.Clear(); };
        }

        public static void Update(float now)
        {
            _records?.Update(now);
            if (!WorldIds.LocalReady(now) || now - _lastPoll < Config.ContainerCheckSeconds) return;
            _lastPoll = now;
            Poll();
        }

        /// <summary>Alle Türen/Schränke/Schlösser der Szene prüfen und Änderungen melden.</summary>
        private static void Poll()
        {
            string scene = PlayerSync.LocalScene;
            bool baseline = scene != _knownScene; // erste Prüfung in der Szene: nur merken
            if (baseline)
            {
                _knownOpen.Clear();
                _knownLock.Clear();
                _knownScene = scene;
            }

            foreach (OpenClose openClose in UnityEngine.Object.FindObjectsByType<OpenClose>(FindObjectsSortMode.None))
            {
                if (openClose == null) continue;
                int key = openClose.GetInstanceID();
                bool open = openClose.m_IsOpen;
                bool known = _knownOpen.TryGetValue(key, out bool before);
                _knownOpen[key] = open;
                if (!baseline && known && before != open) OnLocalOpenClose(openClose, open);
            }

            foreach (Lock lockObject in UnityEngine.Object.FindObjectsByType<Lock>(FindObjectsSortMode.None))
            {
                if (lockObject == null) continue;
                int key = lockObject.GetInstanceID();
                LockState state = lockObject.m_LockState;
                bool known = _knownLock.TryGetValue(key, out LockState before);
                _knownLock[key] = state;
                if (!baseline && known && before != state) OnLocalLockState(lockObject, state);
            }
        }

        /// <summary>Eigener Spieler hat etwas geöffnet oder geschlossen.</summary>
        private static void OnLocalOpenClose(OpenClose openClose, bool open)
        {
            if (!ShouldReport() || openClose == null) return;
            try
            {
                string scene = PlayerSync.LocalScene;
                string id = WorldIds.GetId(openClose.gameObject);
                byte[] data = new MessageWriter(MessageId.DoorState).WriteString(scene).WriteString(id).WriteBool(open).ToArray();
                _records.RememberAndSend("door|" + id, scene, data);
                Log.Info($"DoorSync: '{openClose.name}' in {scene} {(open ? "geöffnet" : "geschlossen")} ({id}), an Mitspieler gemeldet");
            }
            catch (Exception ex)
            {
                Log.Error("DoorSync: Öffnen/Schließen konnte nicht gemeldet werden", ex);
            }
        }

        /// <summary>Schloss-Zustand hat sich geändert.</summary>
        private static void OnLocalLockState(Lock lockObject, LockState state)
        {
            if (!ShouldReport() || lockObject == null) return;
            try
            {
                string scene = PlayerSync.LocalScene;
                string id = WorldIds.GetId(lockObject.gameObject);
                byte[] data = new MessageWriter(MessageId.LockState).WriteString(scene).WriteString(id).WriteInt((int)state).ToArray();
                _records.RememberAndSend("lock|" + id, scene, data);
                Log.Info($"DoorSync: Schloss '{lockObject.name}' in {scene} jetzt {state} ({id}), an Mitspieler gemeldet");
            }
            catch (Exception ex)
            {
                Log.Error("DoorSync: Schloss-Zustand konnte nicht gemeldet werden", ex);
            }
        }

        // ---- Empfang und Anwenden ----

        private static void OnReceived(ulong sender, MessageReader reader)
        {
            if (!PeerConnections.IsConnected(sender)) return;
            string scene = reader.ReadString();
            string id = reader.ReadString();
            var writer = new MessageWriter(reader.Id).WriteString(scene).WriteString(id);
            string text;
            string key;
            if (reader.Id == MessageId.DoorState)
            {
                bool open = reader.ReadBool();
                writer.WriteBool(open);
                text = open ? "geöffnet" : "geschlossen";
                key = "door|" + id;
            }
            else
            {
                int state = reader.ReadInt();
                writer.WriteInt(state);
                text = $"Schloss jetzt {(LockState)state}";
                key = "lock|" + id;
            }
            _records.Remember(key, scene, writer.ToArray(), applied: false);
            Log.Info($"DoorSync: {NetworkSession.GetName(sender)}: {text} in {scene} ({id})");
        }

        private static ApplyResult Apply(MessageReader reader)
        {
            string scene = reader.ReadString();
            string id = reader.ReadString();
            GameObject go = WorldIds.FindById(id);

            if (reader.Id == MessageId.DoorState)
            {
                bool open = reader.ReadBool();
                OpenClose openClose = go != null ? go.GetComponent<OpenClose>() : null;
                if (openClose == null) return ApplyResult.NotFound;
                if (openClose.IsOpen() == open) return ApplyResult.Done;
                if (open) openClose.Open(false, false);
                else openClose.Close(false, false);
                _knownOpen[openClose.GetInstanceID()] = open; // kein Echo
                Log.Info($"DoorSync: '{openClose.name}' {(open ? "geöffnet" : "geschlossen")} (vom Mitspieler)");
                return ApplyResult.Done;
            }

            var state = (LockState)reader.ReadInt();
            Lock lockObject = go != null ? go.GetComponent<Lock>() : null;
            if (lockObject == null) return ApplyResult.NotFound;
            if (lockObject.m_LockState == state) return ApplyResult.Done;
            lockObject.SetLockState(state);
            _knownLock[lockObject.GetInstanceID()] = lockObject.m_LockState; // kein Echo
            Log.Info($"DoorSync: Schloss '{lockObject.name}' jetzt {state} (vom Mitspieler)");
            return ApplyResult.Done;
        }

        private static bool ShouldReport() =>
            !WorldIds.Applying && PeerConnections.GetConnected().Count > 0 && WorldIds.LocalReady(Time.unscaledTime);
    }
}
