using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using UnityEngine;
using GearItem = Il2Cpp.GearItem;
using GameManager = Il2Cpp.GameManager;
using Inventory = Il2Cpp.Inventory;
using PlayerManager = Il2Cpp.PlayerManager;
using World = TLDMultiplayer.Sync.WorldItemSync;

namespace TLDMultiplayer.Sync
{
    public static class ItemSync
    {
        private sealed class Visit
        {
            public string Scene;
            public long Number;
            public float SendAt;
            public bool Started;
        }

        private sealed class Watch
        {
            public GearItem Gear;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Until;
        }

        private sealed class Request
        {
            public string Id;
            public GearItem Gear;
            public Func<bool> Resume;
            public bool Granted;
            public float Started;
        }

        private static readonly Dictionary<ulong, Visit> Visits = new();
        private static readonly Dictionary<string, ulong> Reservations = new();
        private static readonly Dictionary<string, Watch> Watching = new();
        private static readonly HashSet<string> Retired = new();
        private static readonly Dictionary<string, Dictionary<string, World.Item>> Deferred = new();
        private static readonly List<string> Expired = new();
        private static Request _request;
        private static ulong _host;
        private static long _visit;
        private static string _scene;
        private static bool _ready, _registered, _restore;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            ItemChannel.Init();
            PeerConnections.Connected += id =>
            {
                if (PeerConnections.IsHost) return;
                _host = id;
                ChangeScene(PlayerSync.LocalScene);
            };
            PeerConnections.Removed += id =>
            {
                Visits.Remove(id);
                Release(id);
                if (id == _host) Reset();
            };
            NetworkSession.Ended += Reset;
        }

        private static void Reset()
        {
            _host = 0;
            Visits.Clear();
            Deferred.Clear();
            Retired.Clear();
            Reservations.Clear();
            World.EndSession();
            ChangeScene(null);
        }

        private static void ChangeScene(string scene)
        {
            Finish(false);
            _scene = scene;
            _ready = false;
            World.Reset();
            Watching.Clear();
            _restore = true;
            foreach (var v in Visits.Values)
            {
                v.Started = false;
                v.SendAt = Time.unscaledTime + Config.WorldItemsDelaySeconds;
            }
            if (_host != 0)
                ItemChannel.Send(_host, MessageId.ItemScene, scene, ++_visit, null);
        }

        public static void Update(float now)
        {
            if (_scene != PlayerSync.LocalScene) ChangeScene(PlayerSync.LocalScene);
            ItemChannel.Update(now);
            if (string.IsNullOrEmpty(_scene) || !WorldIds.LocalReady(now)) return;
            World.RetryMissing(now);

            if (PeerConnections.IsHost)
            {
                if (_restore)
                {
                    _restore = false;
                    World.Restore(_scene, Retired);
                }
                if (Deferred.TryGetValue(_scene, out var waiting))
                {
                    try
                    {
                        WorldIds.Applying = true;
                        foreach (var item in waiting.Values) World.Upsert(item);
                        Deferred.Remove(_scene);
                    }
                    catch (Exception ex) { Log.Error("ItemSync: vorgemerkte Ablage fehlgeschlagen", ex); return; }
                    finally { WorldIds.Applying = false; }
                }
                foreach (var pair in Visits)
                {
                    Visit v = pair.Value;
                    if (v.Scene != _scene || v.Started || now < v.SendAt) continue;
                    var manager = GameManager.GetPlayerManagerComponent();
                    if (manager == null || manager.m_InspectModeActive) continue;
                    try
                    {
                        World.Send(pair.Key, _scene, v.Number);
                        v.Started = true;
                    }
                    catch (Exception ex)
                    {
                        v.SendAt = now + Config.ItemRetrySeconds;
                        Log.Error("WorldItemSync: Liste nicht bereit, erneuter Versuch folgt", ex);
                    }
                }
            }
            else if (_request != null && _request.Granted)
            {
                // Das Prüffenster wurde ohne Mitnehmen geschlossen.
                var manager = GameManager.GetPlayerManagerComponent();
                if (_request.Gear == null || manager == null) Finish(false);
                else if (_request.Gear.m_InPlayerInventory) Finish(true);
                else if (!manager.m_InspectModeActive && now - _request.Started > 2f)
                    Finish(false);
            }
            WatchPlacement(now);
        }

        private static bool Connected => _host != 0 || Visits.Count != 0;

        // Früh abfangen, damit das Spiel erst nach Freigabe mit Untersuchung/Ausrüsten beginnt.
        internal static bool BeforeInteraction(PlayerManager manager, GearItem gear, bool equip, bool immediate, bool silent)
        {
            if (WorldIds.Applying || !Connected || !World.IsWorld(gear)) return true;
            string id = World.IdOf(gear);
            if (PeerConnections.IsHost) return id == null || !Reservations.ContainsKey(id);
            if (Together && !_ready) return false;
            if (_request != null && id != _request.Id) return false;
            if (id == null)
            {
                if (!Together) return true;
                // Seit der letzten Liste neu entstandenes Weltobjekt erst eindeutig zuordnen.
                _ready = false;
                ItemChannel.Send(_host, MessageId.ItemScene, _scene, ++_visit, null);
                Log.Info("ItemSync: unbekannter Gegenstand, neuer Weltabgleich angefordert");
                return false;
            }
            return RequestPickup(gear, id, () => manager != null &&
                manager.ProcessPickupItemInteraction(gear, equip, immediate, silent));
        }

        // Auch direkte AddGear-Aufrufe berücksichtigen. Herstellung und Container ohne Welt-ID bleiben lokal.
        internal static bool BeforeAdd(Inventory inventory, GearItem gear, bool notify, out string id)
        {
            id = null;
            if (WorldIds.Applying || !Connected || gear == null || gear.m_InPlayerInventory || gear.m_InsideContainer)
                return true;
            id = World.IdOf(gear);
            if (id == null) return true;
            if (PeerConnections.IsHost) return !Reservations.ContainsKey(id);
            return RequestPickup(gear, id, () =>
            {
                if (inventory == null) return false;
                inventory.AddGear(gear, notify);
                return true;
            });
        }

        private static bool RequestPickup(GearItem gear, string id, Func<bool> resume)
        {
            if (_request != null) return _request.Id == id && _request.Granted;
            if (!_ready && !World.PendingDrops.Contains(id)) return false;
            _request = new Request { Id = id, Gear = gear, Resume = resume };
            ItemChannel.Send(_host, MessageId.ItemRequest, _scene, _visit, w => w.WriteString(id));
            return false;
        }

        private static bool Together => _host != 0 && !string.IsNullOrEmpty(_scene)
            && PlayerSync.GetRemote(_host)?.Scene == _scene;

        internal static void AfterAdd(string id)
        {
            if (id == null) return;
            if (PeerConnections.IsHost) Taken(id);
            else if (_request?.Id == id && _request.Granted) Finish(true);
        }

        private static void Decide(string id, bool granted)
        {
            var request = _request;
            if (request == null || request.Id != id) return;
            if (!granted || request.Gear == null || World.IdOf(request.Gear) != id)
            {
                Finish(false);
                return;
            }
            request.Granted = true;
            request.Started = Time.unscaledTime;
            try
            {
                if (!request.Resume()) Finish(false);
            }
            catch (Exception ex)
            {
                Finish(false);
                Log.Error("ItemSync: Aufheben abgebrochen", ex);
            }
        }

        private static void Finish(bool taken)
        {
            if (_request == null) return;
            string id = _request.Id;
            _request = null;
            if (taken)
            {
                Watching.Remove(id);
                World.Forget(id);
            }
            if (_host != 0)
                ItemChannel.Send(_host, MessageId.ItemFinish, _scene, _visit, w => w.WriteString(id).WriteBool(taken));
        }

        private static void Release(ulong peer)
        {
            foreach (string id in new List<string>(Reservations.Keys))
                if (Reservations[id] == peer) Reservations.Remove(id);
        }

        private static void Taken(string id)
        {
            Watching.Remove(id);
            World.Forget(id);
            Retired.Add(id);
            Broadcast(MessageId.ItemPickedUp, w => w.WriteString(id));
            Log.Info($"ItemSync: {id} aufgehoben in {_scene}");
        }

        private static void Broadcast(MessageId type, Action<MessageWriter> write)
        {
            foreach (var pair in Visits)
                if (pair.Value.Scene == _scene && pair.Value.Started)
                    ItemChannel.Send(pair.Key, type, _scene, pair.Value.Number, write);
        }

        internal static void OnLocalDropped(GearItem gear)
        {
            if (!Connected || WorldIds.Applying || gear == null || string.IsNullOrEmpty(_scene)) return;
            try
            {
                string id = World.IdOf(gear) ?? World.Bind(gear);
                if (!PeerConnections.IsHost) World.PendingDrops.Add(id);
                var watch = new Watch { Gear = gear, Until = Time.unscaledTime + Config.ItemPlacementWatchSeconds };
                Watching[id] = watch;
                Publish(id, watch);
            }
            catch (Exception ex) { Log.Error("ItemSync: Ablegen fehlgeschlagen", ex); }
        }

        private static void Publish(string id, Watch watch)
        {
            World.Item item = World.Describe(watch.Gear, id);
            watch.Position = item.Position;
            watch.Rotation = item.Rotation;
            if (PeerConnections.IsHost) Broadcast(MessageId.ItemDropped, item.Write);
            else ItemChannel.Send(_host, MessageId.ItemDropped, _scene, _visit, item.Write);
        }

        private static void WatchPlacement(float now)
        {
            Expired.Clear();
            foreach (var pair in Watching)
            {
                Watch w = pair.Value;
                if (now > w.Until || World.IdOf(w.Gear) != pair.Key || w.Gear.m_InPlayerInventory)
                {
                    Expired.Add(pair.Key);
                    continue;
                }
                Transform t = w.Gear.transform;
                if (Vector3.Distance(w.Position, t.position) > 0.05f || Quaternion.Angle(w.Rotation, t.rotation) > 2f)
                    Publish(pair.Key, w);
            }
            foreach (var id in Expired) Watching.Remove(id);
        }

        internal static void Receive(ulong peer, string scene, long visit, MessageReader reader)
        {
            if (PeerConnections.IsHost)
            {
                ReceiveHost(peer, scene, visit, reader);
                return;
            }
            if (peer != _host || visit != _visit || scene != _scene) return;
            if (!WorldIds.LocalReady(Time.unscaledTime))
                throw new InvalidOperationException("Szene noch nicht geladen");
            if (reader.Id == MessageId.ItemDecision)
            {
                Decide(reader.ReadString(), reader.ReadBool());
                return;
            }
            WorldIds.Applying = true;
            try
            {
                switch (reader.Id)
                {
                    case MessageId.WorldItems:
                        _ready = World.Receive(reader);
                        break;
                    case MessageId.ItemPickedUp:
                        string id = reader.ReadString();
                        if (_request?.Id == id) Finish(false);
                        Watching.Remove(id);
                        World.Remove(id);
                        break;
                    case MessageId.ItemDropped:
                        var item = World.Item.Read(reader);
                        World.PendingDrops.Remove(item.Id);
                        // Die Bestätigung einer eigenen Ablage kann der laufenden Platzierung hinterherhinken.
                        if (!Watching.ContainsKey(item.Id)) World.Upsert(item);
                        break;
                }
            }
            finally { WorldIds.Applying = false; }
        }

        private static void ReceiveHost(ulong peer, string scene, long visit, MessageReader reader)
        {
            if (reader.Id == MessageId.ItemScene)
            {
                Release(peer);
                Visits[peer] = new Visit { Scene = scene, Number = visit, SendAt = Time.unscaledTime + Config.WorldItemsDelaySeconds };
                return;
            }
            if (!Visits.TryGetValue(peer, out var v) || v.Scene != scene || v.Number != visit) return;
            if (reader.Id == MessageId.ItemRequest)
            {
                string id = reader.ReadString();
                bool loaded = scene == _scene && WorldIds.LocalReady(Time.unscaledTime) && !_restore;
                bool known = loaded ? World.IsWorld(World.Find(id)) :
                    World.Known(scene, id) || (Deferred.TryGetValue(scene, out var pending) && pending.ContainsKey(id));
                bool granted = known && !Retired.Contains(id) && Reservations.TryAdd(id, peer);
                ItemChannel.Send(peer, MessageId.ItemDecision, scene, visit, w => w.WriteString(id).WriteBool(granted));
                return;
            }
            if (reader.Id == MessageId.ItemFinish)
            {
                string id = reader.ReadString();
                bool taken = reader.ReadBool();
                if (!Reservations.TryGetValue(id, out ulong owner) || owner != peer) return;
                if (taken)
                {
                    if (Deferred.TryGetValue(scene, out var pending)) pending.Remove(id);
                    if (scene == _scene)
                    {
                        World.Remove(id);
                        Taken(id);
                    }
                    else Retired.Add(id);
                }
                Reservations.Remove(id);
                return;
            }
            if (reader.Id != MessageId.ItemDropped) return;
            var data = World.Item.Read(reader);
            if (Retired.Contains(data.Id)) return;
            if (scene != _scene || !WorldIds.LocalReady(Time.unscaledTime))
            {
                if (!Deferred.TryGetValue(scene, out var items)) Deferred[scene] = items = new();
                items[data.Id] = data;
                return;
            }

            WorldIds.Applying = true;
            try { World.Upsert(data); }
            finally { WorldIds.Applying = false; }
            Broadcast(MessageId.ItemDropped, data.Write);
        }
    }
}
