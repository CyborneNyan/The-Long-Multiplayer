using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using UnityEngine;
using GameManager = Il2Cpp.GameManager;
using GearItem = Il2Cpp.GearItem;
using GearManager = Il2Cpp.GearManager;
using ObjectGuid = Il2Cpp.ObjectGuid;
using PlayerManager = Il2Cpp.PlayerManager;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.3: aufgehobene und abgelegte Gegenstände (entschieden 2026-12-13: abgelegt erscheint beim anderen, wer zuerst nimmt).
    /// Aufheben: Gegenstand mit derselben GUID verschwindet beim Mitspieler; gibt es die GUID nicht (herumliegende Gegenstände
    /// haben je Spielstand eigene GUIDs, Test 2026-12-13), der nächste Gegenstand gleichen Namens im Umkreis Config.ItemMatchRadius.
    /// Ablegen: Gegenstand erscheint beim Mitspieler an derselben Stelle (Art, Menge, Zustand), mit derselben GUID.
    /// Erzeugt wird über PlayerManager.InstantiateItemAtLocation (Spielfunktion für Gegenstände in der Welt);
    /// GearItem.InstantiateAndDeserializeGearItem ergab im Test 2026-12-13 keinen sichtbaren Gegenstand.
    /// Nach dem Ablegen wird der Gegenstand eine Weile beobachtet: Wird er noch platziert (z. B. auf den Ofen gestellt),
    /// geht die neue Position erneut raus.
    /// Je GUID gilt der letzte Stand; gemerkt für die Sitzung (SessionRecords).
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class ItemSync
    {
        private const string CloneSuffix = "(Clone)";
        private const float MoveThresholdMeters = 0.05f;
        private const float RotateThresholdDegrees = 2f;

        private sealed class Watched
        {
            public GearItem Item;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Until;
        }

        private static SessionRecords _records;
        private static readonly Dictionary<string, Watched> _watched = new Dictionary<string, Watched>();
        private static readonly List<string> _remove = new List<string>();
        private static bool _registered;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            _records = new SessionRecords("ItemSync", Apply);
            MessageRouter.Register(MessageId.ItemPickedUp, OnReceived);
            MessageRouter.Register(MessageId.ItemDropped, OnReceived);
        }

        public static void Update(float now)
        {
            _records?.Update(now);
            WatchPlacement(now);
        }

        /// <summary>Aus dem Patch: Gegenstand aus der Welt kommt ins eigene Inventar.</summary>
        public static void OnLocalPickedUp(GearItem item)
        {
            if (!ShouldReport() || item == null) return;
            // Nur was sichtbar in der Welt lag (nicht aus Containern, nicht frisch hergestellt)
            if (!item.gameObject.activeInHierarchy) return;
            string guid = WorldIds.GetGuid(item.gameObject);
            if (guid == null) return;
            _watched.Remove(guid);
            string scene = PlayerSync.LocalScene;
            byte[] data = new MessageWriter(MessageId.ItemPickedUp).WriteString(scene).WriteString(guid)
                .WriteString(PrefabName(item)).WriteVector3(item.transform.position).ToArray();
            _records.RememberAndSend(guid, scene, data);
            Log.Info($"ItemSync: '{PrefabName(item)}' in {scene} aufgehoben ({guid}), an Mitspieler gemeldet");
        }

        /// <summary>Aus dem Patch: Gegenstand wurde abgelegt (dropped = der abgelegte Gegenstand).</summary>
        public static void OnLocalDropped(GearItem dropped)
        {
            if (!ShouldReport() || dropped == null) return;
            try
            {
                string guid = WorldIds.GetGuid(dropped.gameObject);
                if (guid == null)
                {
                    dropped.ForceGUIDSetup();
                    guid = WorldIds.GetGuid(dropped.gameObject);
                }
                if (guid == null)
                {
                    Log.Warning($"ItemSync: abgelegter Gegenstand '{dropped.name}' hat keine GUID, nicht gemeldet");
                    return;
                }

                SendDropped(dropped, guid, "abgelegt");
                _watched[guid] = new Watched
                {
                    Item = dropped,
                    Position = dropped.transform.position,
                    Rotation = dropped.transform.rotation,
                    Until = Time.unscaledTime + Config.ItemPlacementWatchSeconds,
                };
            }
            catch (Exception ex)
            {
                Log.Error("ItemSync: Ablegen konnte nicht gemeldet werden", ex);
            }
        }

        // ---- Platzieren beobachten ----

        private static void WatchPlacement(float now)
        {
            if (_watched.Count == 0) return;
            _remove.Clear();
            foreach (KeyValuePair<string, Watched> pair in _watched)
            {
                Watched w = pair.Value;
                try
                {
                    if (now > w.Until || w.Item == null || w.Item.m_InPlayerInventory || PlayerSync.LocalScene == null)
                    {
                        _remove.Add(pair.Key);
                        continue;
                    }
                    Transform t = w.Item.transform;
                    bool moved = Vector3.Distance(t.position, w.Position) > MoveThresholdMeters
                                 || Quaternion.Angle(t.rotation, w.Rotation) > RotateThresholdDegrees;
                    if (!moved) continue;
                    w.Position = t.position;
                    w.Rotation = t.rotation;
                    SendDropped(w.Item, pair.Key, "platziert");
                }
                catch (Exception)
                {
                    _remove.Add(pair.Key); // Gegenstand nicht mehr gültig
                }
            }
            foreach (string guid in _remove) _watched.Remove(guid);
        }

        private static void SendDropped(GearItem item, string guid, string what)
        {
            string scene = PlayerSync.LocalScene;
            string prefab = PrefabName(item);
            Transform t = item.transform;
            int units = item.m_StackableItem != null ? item.m_StackableItem.m_Units : 1;
            float hp = item.CurrentHP;
            byte[] data = new MessageWriter(MessageId.ItemDropped)
                .WriteString(scene).WriteString(guid).WriteString(prefab)
                .WriteVector3(t.position).WriteQuaternion(t.rotation).WriteInt(units).WriteFloat(hp)
                .ToArray();
            _records.RememberAndSend(guid, scene, data);
            Log.Info($"ItemSync: '{prefab}' ×{units} in {scene} {what} bei {PlayerSync.Format(t.position)} ({guid}), an Mitspieler gemeldet");
        }

        // ---- Empfang und Anwenden ----

        private static void OnReceived(ulong sender, MessageReader reader)
        {
            if (!PeerConnections.IsConnected(sender)) return;
            string scene = reader.ReadString();
            string guid = reader.ReadString();
            var writer = new MessageWriter(reader.Id).WriteString(scene).WriteString(guid);
            string text;
            if (reader.Id == MessageId.ItemPickedUp)
            {
                string prefab = reader.ReadString();
                Vector3 position = reader.ReadVector3();
                writer.WriteString(prefab).WriteVector3(position);
                text = $"'{prefab}' aufgehoben bei {PlayerSync.Format(position)}";
            }
            else
            {
                string prefab = reader.ReadString();
                Vector3 position = reader.ReadVector3();
                Quaternion rotation = reader.ReadQuaternion();
                int units = reader.ReadInt();
                float hp = reader.ReadFloat();
                writer.WriteString(prefab).WriteVector3(position).WriteQuaternion(rotation).WriteInt(units).WriteFloat(hp);
                text = $"'{prefab}' ×{units} abgelegt bei {PlayerSync.Format(position)}";
            }
            _records.Remember(guid, scene, writer.ToArray(), applied: false);
            Log.Info($"ItemSync: {NetworkSession.GetName(sender)}: {text} in {scene} ({guid})");
        }

        private static ApplyResult Apply(MessageReader reader)
        {
            string scene = reader.ReadString();
            string guid = reader.ReadString();
            GameObject existing = WorldIds.FindByGuid(guid);
            GearItem existingItem = existing != null ? existing.GetComponent<GearItem>() : null;
            bool inInventory = existingItem != null && existingItem.m_InPlayerInventory;

            if (reader.Id == MessageId.ItemPickedUp)
            {
                string pickedPrefab = reader.ReadString();
                Vector3 pickedPosition = reader.ReadVector3();
                if (existingItem == null)
                {
                    existingItem = FindNearby(pickedPrefab, pickedPosition, out float distance);
                    if (existingItem == null)
                    {
                        Log.Info($"ItemSync: aufgehobener Gegenstand '{pickedPrefab}' ({guid}) existiert bei uns nicht (auch nicht im Umkreis von {Config.ItemMatchRadius} m), nichts zu tun");
                        return ApplyResult.Done;
                    }
                    Log.Info($"ItemSync: '{pickedPrefab}' über Name und Ort gefunden ({distance:F2} m entfernt)");
                    inInventory = false;
                }
                if (inInventory) return ApplyResult.Done; // gehört schon uns, nicht wegnehmen
                string name = PrefabName(existingItem);
                GearManager.DestroyGearObject(existingItem);
                Log.Info($"ItemSync: '{name}' ({guid}) entfernt, vom Mitspieler aufgehoben");
                return ApplyResult.Done;
            }

            string prefab = reader.ReadString();
            Vector3 position = reader.ReadVector3();
            Quaternion rotation = reader.ReadQuaternion();
            int units = reader.ReadInt();
            float hp = reader.ReadFloat();

            if (existingItem != null)
            {
                if (inInventory) return ApplyResult.Done; // schon in unserem Inventar
                existingItem.transform.SetPositionAndRotation(position, rotation); // nachträglich platziert
                Log.Info($"ItemSync: '{prefab}' ({guid}) nach {PlayerSync.Format(position)} verschoben");
                return ApplyResult.Done;
            }

            PlayerManager playerManager = GameManager.GetPlayerManagerComponent();
            GearItem item = playerManager != null ? playerManager.InstantiateItemAtLocation(prefab, units, position, false) : null;
            if (item == null)
            {
                Log.Warning($"ItemSync: '{prefab}' konnte nicht erzeugt werden");
                return ApplyResult.Done;
            }
            item.transform.SetPositionAndRotation(position, rotation);
            if (hp > 0f) item.CurrentHP = hp;
            ObjectGuid.MaybeAttachObjectGuidAddOrReplace(item.gameObject, guid);
            Log.Info($"ItemSync: '{prefab}' ×{units} ({guid}) bei {PlayerSync.Format(item.transform.position)} erzeugt, vom Mitspieler abgelegt (sichtbar: {item.gameObject.activeInHierarchy}, GUID jetzt {WorldIds.GetGuid(item.gameObject)})");
            return ApplyResult.Done;
        }

        // ---- Hilfen ----

        private static bool ShouldReport() =>
            !WorldIds.Applying && PeerConnections.GetConnected().Count > 0 && WorldIds.LocalReady(Time.unscaledTime);

        /// <summary>Nächster in der Welt liegender Gegenstand gleichen Namens im Umkreis Config.ItemMatchRadius.</summary>
        private static GearItem FindNearby(string prefab, Vector3 position, out float distance)
        {
            GearItem best = null;
            distance = float.MaxValue;
            foreach (GearItem item in UnityEngine.Object.FindObjectsByType<GearItem>(FindObjectsSortMode.None))
            {
                if (item == null || item.m_InPlayerInventory || !item.gameObject.activeInHierarchy) continue;
                if (PrefabName(item) != prefab) continue;
                float d = Vector3.Distance(item.transform.position, position);
                if (d > Config.ItemMatchRadius || d >= distance) continue;
                best = item;
                distance = d;
            }
            return best;
        }

        /// <summary>Prefab-Name ohne "(Clone)", z. B. GEAR_CoffeeCup.</summary>
        internal static string PrefabName(GearItem item)
        {
            string name = item.name ?? string.Empty;
            return name.EndsWith(CloneSuffix, StringComparison.Ordinal) ? name.Substring(0, name.Length - CloneSuffix.Length).Trim() : name;
        }
    }
}
