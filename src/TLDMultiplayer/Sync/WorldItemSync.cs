using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using UnityEngine;
using GearItem = Il2Cpp.GearItem;
using GearManager = Il2Cpp.GearManager;
using GameManager = Il2Cpp.GameManager;

namespace TLDMultiplayer.Sync
{
    // Netzwerk-IDs gelten für genau eine Ablage in der Welt. Die PDIDs der Spielstände bleiben lokal.
    internal static class WorldItemSync
    {
        internal sealed class Item
        {
            public string Id, Prefab;
            public string LocalGuid; // Nur für die erneute Zuordnung im selben Spielstand.
            public Vector3 Position;
            public Quaternion Rotation;
            public int Units;
            public float Hp;

            public void Write(MessageWriter w) => w.WriteString(Id).WriteString(Prefab).WriteVector3(Position)
                .WriteQuaternion(Rotation).WriteInt(Units).WriteFloat(Hp);

            public static Item Read(MessageReader r)
            {
                var item = new Item
                {
                    Id = r.ReadString(), Prefab = r.ReadString(), Position = r.ReadVector3(),
                    Rotation = r.ReadQuaternion(), Units = r.ReadInt(), Hp = r.ReadFloat()
                };
                if (!Guid.TryParseExact(item.Id, "N", out _) || string.IsNullOrWhiteSpace(item.Prefab)
                    || item.Units < 1 || !float.IsFinite(item.Hp) || !float.IsFinite(item.Position.sqrMagnitude)
                    || !float.IsFinite(Quaternion.Dot(item.Rotation, item.Rotation)))
                    throw new MessageFormatException("Ungültige Item-Daten");
                return item;
            }
        }

        private static readonly Dictionary<string, GearItem> ById = new();
        private static readonly Dictionary<string, Dictionary<string, Item>> HostScenes = new();
        private static readonly Dictionary<int, string> ByInstance = new();
        private static readonly List<Item> Incoming = new();
        private static readonly Dictionary<string, Item> Missing = new();
        private static float _nextRetry;
        private static int _nextPart, _parts;
        internal static readonly HashSet<string> PendingDrops = new();

        public static void EndSession() => HostScenes.Clear();

        private static void Remember(Item item)
        {
            if (!PeerConnections.IsHost) return;
            string scene = PlayerSync.LocalScene;
            if (!HostScenes.TryGetValue(scene, out var saved)) HostScenes[scene] = saved = new();
            saved[item.Id] = item;
        }

        public static bool Known(string scene, string id) =>
            HostScenes.TryGetValue(scene, out var saved) && saved.ContainsKey(id);

        // Der Host kann ein Gebäude verlassen, während der Client dort bleibt.
        // Bereits vergebene IDs vor dem nächsten Abgleich wieder den lokalen Objekten zuordnen.
        public static void Restore(string scene, HashSet<string> retired)
        {
            if (!HostScenes.Remove(scene, out var saved)) return;
            List<GearItem> local = null;
            foreach (Item data in saved.Values)
            {
                GearItem match = null;
                if (!string.IsNullOrEmpty(data.LocalGuid))
                {
                    var go = WorldIds.FindByGuid(data.LocalGuid);
                    if (go != null) match = go.GetComponent<GearItem>();
                }
                else
                {
                    float nearest = Config.ItemMatchRadius;
                    local ??= FindAll();
                    foreach (var gear in local)
                    {
                        if (IdOf(gear) != null || Prefab(gear) != data.Prefab) continue;
                        float distance = Vector3.Distance(gear.transform.position, data.Position);
                        if (distance > nearest) continue;
                        match = gear;
                        nearest = distance;
                    }
                }
                if (!IsWorld(match) || IdOf(match) != null || Prefab(match) != data.Prefab) continue;
                if (string.IsNullOrEmpty(data.LocalGuid)) local.Remove(match);
                Bind(match, data.Id);
                if (retired.Contains(data.Id)) Remove(data.Id);
                else Remember(data);
            }
        }

        public static void Reset()
        {
            ById.Clear();
            ByInstance.Clear();
            PendingDrops.Clear();
            Incoming.Clear();
            Missing.Clear();
            _nextRetry = 0;
            _nextPart = _parts = 0;
        }

        public static bool IsWorld(GearItem item) => item != null && !item.m_InPlayerInventory &&
            !item.m_InsideContainer && item.gameObject.activeInHierarchy;

        private static List<GearItem> FindAll()
        {
            var result = new List<GearItem>();
            foreach (var item in UnityEngine.Object.FindObjectsByType<GearItem>(FindObjectsSortMode.None))
                if (IsWorld(item)) result.Add(item);
            return result;
        }

        public static GearItem Find(string id) => ById.TryGetValue(id, out var item) && item != null ? item : null;

        public static string IdOf(GearItem item) =>
            item != null && ByInstance.TryGetValue(item.GetInstanceID(), out string id) && Find(id) == item ? id : null;

        public static void Forget(string id)
        {
            if (ById.Remove(id, out GearItem item))
            {
                if (item != null) ByInstance.Remove(item.GetInstanceID());
                if (PeerConnections.IsHost && PlayerSync.LocalScene != null &&
                    HostScenes.TryGetValue(PlayerSync.LocalScene, out var saved)) saved.Remove(id);
            }
            PendingDrops.Remove(id);
            Missing.Remove(id);
        }

        public static string Bind(GearItem item, string id = null)
        {
            string old = IdOf(item);
            if (old != null) Forget(old);
            id ??= Guid.NewGuid().ToString("N");
            ById[id] = item;
            ByInstance[item.GetInstanceID()] = id;
            return id;
        }

        public static void Remove(string id)
        {
            GearItem item = Find(id);
            if (item != null && !item.m_InPlayerInventory && !item.m_InsideContainer)
                GearManager.DestroyGearObject(item);
            Forget(id);
        }

        private static string Prefab(GearItem item)
        {
            const string suffix = "(Clone)";
            string name = (item.name ?? string.Empty).Trim();
            if (name.EndsWith(suffix, StringComparison.Ordinal)) name = name[..^suffix.Length].TrimEnd();
            // Fest in der Szene liegende Gegenstände heißen z. B. „GEAR_RecycledCan (3)“; die Nummer gehört nicht zum Prefab
            // (Test 2026-12-15: InstantiateItemAtLocation scheiterte daran mit NullReferenceException)
            return System.Text.RegularExpressions.Regex.Replace(name, @"\s*\(\d+\)$", string.Empty);
        }

        public static Item Describe(GearItem item, string id)
        {
            var data = new Item
            {
                Id = id, Prefab = Prefab(item), Position = item.transform.position, Rotation = item.transform.rotation,
                Units = item.m_StackableItem != null ? item.m_StackableItem.m_Units : 1, Hp = item.CurrentHP,
                LocalGuid = WorldIds.GetGuid(item.gameObject)
            };
            Remember(data);
            return data;
        }

        // Nach tatsächlicher Bytezahl aufteilen. Erst nach vollständiger Vorbereitung in die Sendewarteschlange legen.
        public static void Send(ulong peer, string scene, long visit)
        {
            int header = ItemChannel.Header(MessageId.WorldItems, 0, scene, visit).ToArray().Length + 3 * sizeof(int);
            int limit = Config.MaxMessageBytes;
            var parts = new List<List<Item>> { new() };
            int bytes = header;
            var local = FindAll();
            foreach (GearItem gear in local)
            {
                Item item = Describe(gear, IdOf(gear) ?? Bind(gear));
                var probe = new MessageWriter(MessageId.WorldItems);
                item.Write(probe);
                int size = probe.ToArray().Length - 1;
                if (size + header > limit || string.IsNullOrEmpty(item.Prefab) || item.Units < 1)
                    throw new InvalidOperationException($"Ungültiger oder zu großer Gegenstand: {item.Prefab}");
                if (bytes + size > limit || parts[^1].Count >= Math.Max(1, Config.WorldItemsPerMessage))
                {
                    parts.Add(new List<Item>());
                    bytes = header;
                }
                parts[^1].Add(item);
                bytes += size;
            }
            for (int p = 0; p < parts.Count; p++)
            {
                var part = parts[p];
                ItemChannel.Send(peer, MessageId.WorldItems, scene, visit, w =>
                {
                    w.WriteInt(p).WriteInt(parts.Count).WriteInt(part.Count);
                    foreach (Item item in part) item.Write(w);
                });
            }
            Log.Info($"WorldItemSync: {local.Count} Gegenstände in {scene}, {parts.Count} Teil(e) zur Übertragung bereit");
        }

        public static bool Receive(MessageReader r)
        {
            int part = r.ReadInt(), parts = r.ReadInt(), count = r.ReadInt();
            if (parts < 1 || part < 0 || part >= parts || count < 0 || count > r.Remaining / 40 ||
                (part != 0 && (part != _nextPart || parts != _parts)))
                throw new MessageFormatException("Unvollständige Weltliste");
            var list = new List<Item>();
            for (int i = 0; i < count; i++) list.Add(Item.Read(r));
            if (r.Remaining != 0) throw new MessageFormatException("Unerwartete Daten in Weltliste");
            if (part == 0) { Incoming.Clear(); _parts = parts; }
            if (part + 1 != parts)
            {
                Incoming.AddRange(list);
                _nextPart = part + 1;
                return false;
            }
            // Letztes Paket erst nach erfolgreichem Abgleich bestätigen. Wiederholung bleibt möglich.
            var all = new List<Item>(Incoming);
            all.AddRange(list);
            Reconcile(all);
            Incoming.Clear();
            _nextPart = _parts = 0;
            return true;
        }

        // Ein noch nicht geladenes Prefab darf die folgenden Aktionen nicht blockieren.
        // Eine neuere Platzierung ersetzt den offenen Versuch, Aufheben entfernt ihn.
        public static void RetryMissing(float now)
        {
            if (Missing.Count == 0 || now < _nextRetry) return;
            _nextRetry = now + Math.Max(1f, Config.ItemRetrySeconds);
            WorldIds.Applying = true;
            try
            {
                foreach (var data in new List<Item>(Missing.Values)) Upsert(data);
            }
            finally { WorldIds.Applying = false; }
        }

        public static bool Upsert(Item data, GearItem match = null)
        {
            GearItem item = match != null ? match : Find(data.Id);
            try
            {
                if (item == null)
                {
                    var manager = GameManager.GetPlayerManagerComponent();
                    if (manager == null) throw new InvalidOperationException("Spieler noch nicht geladen");
                    item = manager.InstantiateItemAtLocation(data.Prefab, data.Units, data.Position, false);
                    if (item == null) throw new InvalidOperationException("Erzeugen fehlgeschlagen");
                }
                if (item.m_InPlayerInventory || item.m_InsideContainer)
                    throw new InvalidOperationException("Gegenstand ist nicht mehr in der Welt");
                if (IdOf(item) != data.Id) Bind(item, data.Id);
                item.transform.SetPositionAndRotation(data.Position, data.Rotation);
                if (item.m_StackableItem != null) item.m_StackableItem.m_Units = data.Units;
                item.CurrentHP = data.Hp;
                if (PeerConnections.IsHost)
                {
                    data.LocalGuid = WorldIds.GetGuid(item.gameObject);
                    Remember(data);
                }
                Missing.Remove(data.Id);
                return true;
            }
            catch (Exception ex)
            {
                if (!Missing.ContainsKey(data.Id))
                    Log.Warning($"ItemSync: {data.Prefab} ({data.Id}) wird erneut versucht: {ex.Message}");
                Missing[data.Id] = data;
                return false;
            }
        }

        private static void Reconcile(List<Item> items)
        {
            var ids = new HashSet<string>();
            foreach (var data in items)
                if (!ids.Add(data.Id)) throw new MessageFormatException("Doppelte Netzwerk-ID");
            Missing.Clear();

            var local = FindAll();
            var candidates = new Dictionary<string, List<GearItem>>();
            foreach (GearItem gear in local)
            {
                string id = IdOf(gear);
                if (id != null && (ids.Contains(id) || PendingDrops.Contains(id))) continue;
                string name = Prefab(gear);
                if (!candidates.TryGetValue(name, out var group)) candidates[name] = group = new();
                group.Add(gear);
            }

            foreach (Item data in items)
            {
                GearItem match = Find(data.Id);
                if (match == null && candidates.TryGetValue(data.Prefab, out var group))
                {
                    float best = Config.ItemMatchRadius;
                    foreach (GearItem gear in group)
                    {
                        float distance = Vector3.Distance(gear.transform.position, data.Position);
                        if (distance > best) continue;
                        match = gear;
                        best = distance;
                    }
                    if (match != null) group.Remove(match);
                }
                PendingDrops.Remove(data.Id);
                Upsert(data, match);
            }

            // Bei unvollständiger Erzeugung kein lokales Objekt auf Verdacht löschen.
            if (Missing.Count != 0)
            {
                Log.Warning($"WorldItemSync: {Missing.Count} Gegenstände ausstehend, lokale Reste bleiben bis zum nächsten Abgleich");
                return;
            }
            int removed = 0;
            foreach (var group in candidates.Values)
            foreach (GearItem gear in group)
            {
                if (!IsWorld(gear)) continue;
                string id = IdOf(gear);
                if (id != null) Forget(id);
                GearManager.DestroyGearObject(gear);
                removed++;
            }
            Log.Info($"WorldItemSync: Abgleich mit dem Host in {PlayerSync.LocalScene}: Host {items.Count}, lokal {local.Count}, entfernt {removed}");
        }
    }
}
