using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;

namespace TLDMultiplayer.Sync
{
    /// <summary>Ergebnis beim Anwenden eines gemerkten Eintrags.</summary>
    public enum ApplyResult
    {
        /// <summary>Angewendet (oder nichts mehr zu tun).</summary>
        Done,
        /// <summary>Objekt (noch) nicht gefunden, später erneut versuchen.</summary>
        NotFound,
    }

    /// <summary>
    /// Merkt sich Welt-Änderungen der Sitzung (Roadmap 3.3–3.5), wie bei 3.2:
    /// je Objekt der letzte Stand als fertige Nachricht. Einträge der eigenen Szene werden angewendet, sobald sie geladen ist;
    /// der Host schickt beim Verbinden alle Einträge, der Client vergisst sie beim Trennen.
    /// </summary>
    public sealed class SessionRecords
    {
        private sealed class Record
        {
            public string Scene;
            public byte[] Data;
            public bool Applied;
            public bool NotFoundLogged;
        }

        private readonly string _name;
        private readonly Func<MessageReader, ApplyResult> _apply;
        private readonly Dictionary<string, Record> _records = new Dictionary<string, Record>();
        private float _lastCheck = float.NegativeInfinity;

        /// <param name="name">Name fürs Log, z. B. "ItemSync".</param>
        /// <param name="apply">Wendet eine gemerkte Nachricht an (Reader steht hinter der MessageId).</param>
        public SessionRecords(string name, Func<MessageReader, ApplyResult> apply)
        {
            _name = name;
            _apply = apply;
            PeerConnections.Connected += OnPeerConnected;
            PeerConnections.Removed += OnPeerRemoved;
            NetworkSession.Ended += () =>
            {
                _records.Clear();
                _lastCheck = float.NegativeInfinity;
            };
        }

        /// <summary>Stand merken. applied = true: bei uns schon so (eigene Änderung).</summary>
        public void Remember(string key, string scene, byte[] data, bool applied)
        {
            _records[key] = new Record { Scene = scene, Data = data, Applied = applied };
            if (!applied) _lastCheck = float.NegativeInfinity; // bald anwenden
        }

        /// <summary>Eigene Änderung merken und an alle senden.</summary>
        public void RememberAndSend(string key, string scene, byte[] data)
        {
            Remember(key, scene, data, applied: true);
            foreach (ulong id in PeerConnections.GetConnected())
                SteamP2P.Send(id, data, reliable: true);
        }

        /// <summary>Jeden Frame: Einträge der eigenen Szene anwenden.</summary>
        public void Update(float now)
        {
            if (_records.Count == 0 || !WorldIds.LocalReady(now)) return;
            if (now - _lastCheck < Config.ContainerCheckSeconds) return;
            _lastCheck = now;
            string scene = PlayerSync.LocalScene;

            foreach (KeyValuePair<string, Record> pair in _records)
            {
                Record record = pair.Value;
                if (record.Applied || record.Scene != scene) continue;
                ApplyResult result;
                WorldIds.Applying = true;
                try
                {
                    var reader = new MessageReader(record.Data);
                    result = _apply(reader);
                }
                catch (Exception ex)
                {
                    Log.Error($"{_name}: Eintrag {pair.Key} konnte nicht angewendet werden", ex);
                    result = ApplyResult.Done; // nicht jede Sekunde erneut scheitern
                }
                finally
                {
                    WorldIds.Applying = false;
                }

                if (result == ApplyResult.Done)
                {
                    record.Applied = true;
                }
                else if (!record.NotFoundLogged)
                {
                    record.NotFoundLogged = true;
                    Log.Warning($"{_name}: Objekt {pair.Key} in {scene} nicht gefunden, versuche es weiter");
                }
            }
        }

        private void OnPeerConnected(ulong steamId)
        {
            if (!PeerConnections.IsHost || _records.Count == 0) return;
            Log.Info($"{_name}: {_records.Count} gemerkte Einträge an {NetworkSession.GetName(steamId)} geschickt");
            foreach (Record record in _records.Values)
                SteamP2P.Send(steamId, record.Data, reliable: true);
        }

        private void OnPeerRemoved(ulong steamId)
        {
            if (PeerConnections.IsHost) return;
            _records.Clear();
        }
    }
}
