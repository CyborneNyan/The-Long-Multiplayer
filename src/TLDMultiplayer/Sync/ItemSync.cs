using System;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using UnityEngine;
using GearItem = Il2Cpp.GearItem;
using GearManager = Il2Cpp.GearManager;
using ObjectGuid = Il2Cpp.ObjectGuid;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.3: aufgehobene und abgelegte Gegenstände (entschieden 2026-12-13: abgelegt erscheint beim anderen, wer zuerst nimmt).
    /// Aufheben: Gegenstand mit derselben GUID verschwindet beim Mitspieler.
    /// Ablegen: Gegenstand erscheint beim Mitspieler an derselben Stelle (Art, Zustand, Menge über die Spielstand-Daten), mit derselben GUID.
    /// Je GUID gilt der letzte Stand; gemerkt für die Sitzung (SessionRecords).
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class ItemSync
    {
        private const string CloneSuffix = "(Clone)";
        private static SessionRecords _records;
        private static bool _registered;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            _records = new SessionRecords("ItemSync", Apply);
            MessageRouter.Register(MessageId.ItemPickedUp, OnReceived);
            MessageRouter.Register(MessageId.ItemDropped, OnReceived);
        }

        public static void Update(float now) => _records?.Update(now);

        /// <summary>Aus dem Patch: Gegenstand aus der Welt kommt ins eigene Inventar.</summary>
        public static void OnLocalPickedUp(GearItem item)
        {
            if (!ShouldReport() || item == null) return;
            // Nur was sichtbar in der Welt lag (nicht aus Containern, nicht frisch hergestellt)
            if (!item.gameObject.activeInHierarchy) return;
            string guid = WorldIds.GetGuid(item.gameObject);
            if (guid == null) return;
            string scene = PlayerSync.LocalScene;
            byte[] data = new MessageWriter(MessageId.ItemPickedUp).WriteString(scene).WriteString(guid).ToArray();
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

                string scene = PlayerSync.LocalScene;
                string prefab = PrefabName(dropped);
                Transform t = dropped.transform;
                string state = dropped.SerializeToString() ?? string.Empty;
                byte[] data = new MessageWriter(MessageId.ItemDropped)
                    .WriteString(scene).WriteString(guid).WriteString(prefab)
                    .WriteVector3(t.position).WriteQuaternion(t.rotation).WriteString(state)
                    .ToArray();
                _records.RememberAndSend(guid, scene, data);
                Log.Info($"ItemSync: '{prefab}' in {scene} abgelegt bei {PlayerSync.Format(t.position)} ({guid}), an Mitspieler gemeldet");
            }
            catch (Exception ex)
            {
                Log.Error("ItemSync: Ablegen konnte nicht gemeldet werden", ex);
            }
        }

        // ---- Empfang und Anwenden ----

        private static void OnReceived(ulong sender, MessageReader reader)
        {
            if (!PeerConnections.IsConnected(sender)) return;
            byte[] data = Rebuild(reader, out string scene, out string guid, out string text);
            _records.Remember(guid, scene, data, applied: false);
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
                if (existingItem == null)
                {
                    // Gab es bei uns nicht (Spielstände verteilen Gegenstände zufällig): nichts zu tun
                    Log.Debug($"ItemSync: aufgehobener Gegenstand {guid} existiert bei uns nicht");
                    return ApplyResult.Done;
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
            string state = reader.ReadString();
            if (existingItem != null) return ApplyResult.Done; // liegt schon da (oder ist schon in unserem Inventar)

            GearItem item = GearItem.InstantiateAndDeserializeGearItem(prefab, state, null, false, null);
            if (item == null)
            {
                Log.Warning($"ItemSync: '{prefab}' konnte nicht erzeugt werden");
                return ApplyResult.Done;
            }
            item.transform.SetPositionAndRotation(position, rotation);
            ObjectGuid.MaybeAttachObjectGuidAddOrReplace(item.gameObject, guid);
            Log.Info($"ItemSync: '{prefab}' ({guid}) bei {PlayerSync.Format(position)} erzeugt, vom Mitspieler abgelegt");
            return ApplyResult.Done;
        }

        // ---- Hilfen ----

        private static bool ShouldReport() =>
            !WorldIds.Applying && PeerConnections.GetConnected().Count > 0 && WorldIds.LocalReady(Time.unscaledTime);

        private static byte[] Rebuild(MessageReader reader, out string scene, out string guid, out string text)
        {
            scene = reader.ReadString();
            guid = reader.ReadString();
            var writer = new MessageWriter(reader.Id).WriteString(scene).WriteString(guid);
            if (reader.Id == MessageId.ItemPickedUp)
            {
                text = "aufgehoben";
                return writer.ToArray();
            }
            string prefab = reader.ReadString();
            Vector3 position = reader.ReadVector3();
            Quaternion rotation = reader.ReadQuaternion();
            string state = reader.ReadString();
            text = $"'{prefab}' abgelegt bei {PlayerSync.Format(position)}";
            return writer.WriteString(prefab).WriteVector3(position).WriteQuaternion(rotation).WriteString(state).ToArray();
        }

        private static string PrefabName(GearItem item)
        {
            string name = item.name ?? string.Empty;
            return name.EndsWith(CloneSuffix, StringComparison.Ordinal) ? name.Substring(0, name.Length - CloneSuffix.Length).Trim() : name;
        }
    }
}
