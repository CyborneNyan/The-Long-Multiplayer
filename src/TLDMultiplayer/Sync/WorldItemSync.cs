using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using UnityEngine;
using GameManager = Il2Cpp.GameManager;
using GearItem = Il2Cpp.GearItem;
using GearManager = Il2Cpp.GearManager;
using PlayerManager = Il2Cpp.PlayerManager;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.6: Weltstand des Hosts für herumliegende Gegenstände (entschieden 2026-12-13: Host-Welt gilt).
    /// Sind Host und Client Config.WorldItemsDelaySeconds lang in derselben Szene, schickt der Host die Liste seiner
    /// herumliegenden Gegenstände (Name, Position, Drehung, Menge, Zustand). Der Client gleicht ab:
    /// Gegenstand gleichen Namens im Umkreis Config.ItemMatchRadius = derselbe; bei ihm übrige werden entfernt,
    /// fehlende erzeugt. Gegenstände in Containern und im Inventar zählen nicht (nur aktive, nicht im Inventar).
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class WorldItemSync
    {
        private struct ItemInfo
        {
            public string Prefab;
            public Vector3 Position;
            public Quaternion Rotation;
            public int Units;
            public float Hp;
        }

        // Host: je Client, seit wann beide in welcher Szene sind und ob schon gesendet
        private sealed class Together
        {
            public string Scene;
            public float Since;
            public bool Sent;
        }

        // Client: empfangene Teile einer Liste
        private sealed class Incoming
        {
            public string Scene;
            public int PartCount;
            public readonly Dictionary<int, List<ItemInfo>> Parts = new Dictionary<int, List<ItemInfo>>();
        }

        private static readonly Dictionary<ulong, Together> _together = new Dictionary<ulong, Together>();
        private static Incoming _incoming;
        private static List<ItemInfo> _pendingList;
        private static string _pendingScene;
        private static bool _registered;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            MessageRouter.Register(MessageId.WorldItems, OnWorldItems);
            PeerConnections.Removed += id =>
            {
                _together.Remove(id);
                _incoming = null;
                _pendingList = null;
            };
        }

        public static void Update(float now)
        {
            if (PeerConnections.IsHost) UpdateHost(now);
            else UpdateClient(now);
        }

        // ---- Host ----

        private static void UpdateHost(float now)
        {
            string scene = PlayerSync.LocalScene;
            foreach (ulong id in PeerConnections.GetConnected())
            {
                PlayerSync.RemoteState remote = PlayerSync.GetRemote(id);
                bool together = scene != null && remote != null && remote.InGame && remote.Scene == scene;
                if (!_together.TryGetValue(id, out Together t))
                {
                    t = new Together();
                    _together[id] = t;
                }
                if (!together)
                {
                    t.Scene = null;
                    continue;
                }
                if (t.Scene != scene)
                {
                    t.Scene = scene;
                    t.Since = now;
                    t.Sent = false;
                }
                if (t.Sent || now - t.Since < Config.WorldItemsDelaySeconds || !WorldIds.LocalReady(now)) continue;
                t.Sent = true;
                SendList(id, scene);
            }
        }

        private static void SendList(ulong steamId, string scene)
        {
            try
            {
                List<ItemInfo> items = new List<ItemInfo>();
                foreach (GearItem item in GetWorldItems())
                    items.Add(Describe(item));

                int perMessage = Math.Max(1, Config.WorldItemsPerMessage);
                int parts = Math.Max(1, (items.Count + perMessage - 1) / perMessage);
                for (int part = 0; part < parts; part++)
                {
                    int start = part * perMessage;
                    int count = Math.Min(perMessage, items.Count - start);
                    var writer = new MessageWriter(MessageId.WorldItems).WriteString(scene).WriteInt(part).WriteInt(parts).WriteInt(Math.Max(0, count));
                    for (int i = 0; i < count; i++)
                    {
                        ItemInfo info = items[start + i];
                        writer.WriteString(info.Prefab).WriteVector3(info.Position).WriteQuaternion(info.Rotation).WriteInt(info.Units).WriteFloat(info.Hp);
                    }
                    SteamP2P.Send(steamId, writer.ToArray(), reliable: true);
                }
                Log.Info($"WorldItemSync: {items.Count} herumliegende Gegenstände in {scene} an {NetworkSession.GetName(steamId)} geschickt ({parts} Teil(e))");
            }
            catch (Exception ex)
            {
                Log.Error("WorldItemSync: Gegenstandsliste konnte nicht gesendet werden", ex);
            }
        }

        // ---- Client ----

        private static void OnWorldItems(ulong sender, MessageReader reader)
        {
            string scene = reader.ReadString();
            int part = reader.ReadInt();
            int parts = reader.ReadInt();
            int count = reader.ReadInt();
            var list = new List<ItemInfo>(Math.Max(0, count));
            for (int i = 0; i < count; i++)
            {
                list.Add(new ItemInfo
                {
                    Prefab = reader.ReadString(),
                    Position = reader.ReadVector3(),
                    Rotation = reader.ReadQuaternion(),
                    Units = reader.ReadInt(),
                    Hp = reader.ReadFloat(),
                });
            }
            if (PeerConnections.IsHost || !PeerConnections.IsConnected(sender)) return;

            if (_incoming == null || _incoming.Scene != scene || _incoming.PartCount != parts || part == 0)
                _incoming = new Incoming { Scene = scene, PartCount = parts };
            _incoming.Parts[part] = list;
            if (_incoming.Parts.Count < _incoming.PartCount) return;

            var all = new List<ItemInfo>();
            for (int p = 0; p < _incoming.PartCount; p++)
                if (_incoming.Parts.TryGetValue(p, out List<ItemInfo> partList)) all.AddRange(partList);
            _incoming = null;
            _pendingList = all;
            _pendingScene = scene;
            Log.Info($"WorldItemSync: Gegenstandsliste vom Host für {scene} erhalten ({all.Count} Gegenstände)");
        }

        private static void UpdateClient(float now)
        {
            if (_pendingList == null || !WorldIds.LocalReady(now)) return;
            if (PlayerSync.LocalScene != _pendingScene)
            {
                // Schon in einer anderen Szene: Liste verwerfen, beim nächsten Zusammentreffen kommt eine neue
                _pendingList = null;
                return;
            }
            List<ItemInfo> hostItems = _pendingList;
            _pendingList = null;
            Reconcile(hostItems);
        }

        private static void Reconcile(List<ItemInfo> hostItems)
        {
            WorldIds.Applying = true;
            try
            {
                List<GearItem> local = GetWorldItems();
                var matched = new bool[local.Count];
                var missing = new List<ItemInfo>();

                foreach (ItemInfo host in hostItems)
                {
                    int best = -1;
                    float bestDistance = Config.ItemMatchRadius;
                    for (int i = 0; i < local.Count; i++)
                    {
                        if (matched[i] || ItemSync.PrefabName(local[i]) != host.Prefab) continue;
                        float d = Vector3.Distance(local[i].transform.position, host.Position);
                        if (d > bestDistance) continue;
                        best = i;
                        bestDistance = d;
                    }
                    if (best >= 0) matched[best] = true;
                    else missing.Add(host);
                }

                int removed = 0;
                for (int i = 0; i < local.Count; i++)
                {
                    if (matched[i] || local[i] == null) continue;
                    Log.Info($"WorldItemSync: '{ItemSync.PrefabName(local[i])}' bei {PlayerSync.Format(local[i].transform.position)} entfernt (liegt beim Host nicht)");
                    GearManager.DestroyGearObject(local[i]);
                    removed++;
                }

                int created = 0;
                PlayerManager playerManager = GameManager.GetPlayerManagerComponent();
                foreach (ItemInfo info in missing)
                {
                    GearItem item = playerManager != null ? playerManager.InstantiateItemAtLocation(info.Prefab, info.Units, info.Position, false) : null;
                    if (item == null)
                    {
                        Log.Warning($"WorldItemSync: '{info.Prefab}' konnte nicht erzeugt werden");
                        continue;
                    }
                    item.transform.SetPositionAndRotation(info.Position, info.Rotation);
                    if (info.Hp > 0f) item.CurrentHP = info.Hp;
                    Log.Info($"WorldItemSync: '{info.Prefab}' ×{info.Units} bei {PlayerSync.Format(info.Position)} ergänzt (liegt beim Host)");
                    created++;
                }

                Log.Info($"WorldItemSync: Abgleich mit dem Host in {PlayerSync.LocalScene}: Host {hostItems.Count}, bei uns {local.Count}, gleich {local.Count - removed}, entfernt {removed}, ergänzt {created}");
            }
            catch (Exception ex)
            {
                Log.Error("WorldItemSync: Abgleich mit dem Host fehlgeschlagen", ex);
            }
            finally
            {
                WorldIds.Applying = false;
            }
        }

        // ---- Hilfen ----

        /// <summary>Herumliegende Gegenstände der Szene: aktiv und nicht im Inventar (Container-Inhalt ist inaktiv).</summary>
        private static List<GearItem> GetWorldItems()
        {
            var result = new List<GearItem>();
            foreach (GearItem item in UnityEngine.Object.FindObjectsByType<GearItem>(FindObjectsSortMode.None))
            {
                if (item == null || item.m_InPlayerInventory || !item.gameObject.activeInHierarchy) continue;
                result.Add(item);
            }
            return result;
        }

        private static ItemInfo Describe(GearItem item)
        {
            Transform t = item.transform;
            return new ItemInfo
            {
                Prefab = ItemSync.PrefabName(item),
                Position = t.position,
                Rotation = t.rotation,
                Units = item.m_StackableItem != null ? item.m_StackableItem.m_Units : 1,
                Hp = item.CurrentHP,
            };
        }
    }
}
