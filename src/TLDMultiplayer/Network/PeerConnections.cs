using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using UnityEngine;

namespace TLDMultiplayer.Network
{
    /// <summary>
    /// Verbindungen zu den Mitspielern: Aufbau (Hello), Versionsprüfung beim Host (Welcome/Reject) und Abmelden (Goodbye).
    /// Beide Seiten senden Hello wiederholt, bis die Verbindung steht. So nimmt jede Seite die Steam-Sitzung der
    /// anderen automatisch an, ohne Steam-Callback (siehe docs\Steam.md).
    /// </summary>
    public static class PeerConnections
    {
        private enum PeerState { Connecting, Connected, Rejected }

        private sealed class Peer
        {
            public PeerState State = PeerState.Connecting;
            public float AddedAt;
            public float LastHelloSent = float.NegativeInfinity;
            public float LastHeartbeatSent = float.NegativeInfinity;
            public float LastReceived;
            public bool Background;
            public bool? BackgroundSent;
        }

        /// <summary>Verbindung zu einem Spieler steht (Versionen geprüft).</summary>
        public static event Action<ulong> Connected;
        /// <summary>Nur Client: Der Host hat die Verbindung abgelehnt (Grund als Text).</summary>
        public static event Action<ulong, string> Rejected;
        /// <summary>Ein Spieler hat sich sauber abgemeldet.</summary>
        public static event Action<ulong> GoodbyeReceived;
        /// <summary>Von einem verbundenen Spieler kam zu lange nichts (Absturz, Internet weg, …).</summary>
        public static event Action<ulong> ConnectionLost;
        /// <summary>Die Verbindung zu einem Spieler kam innerhalb des Zeitlimits nicht zustande.</summary>
        public static event Action<ulong> ConnectTimedOut;
        /// <summary>Ein Spieler wurde entfernt (egal aus welchem Grund).</summary>
        public static event Action<ulong> Removed;

        /// <summary>true, wenn dieser Spieler der Host ist (prüft die Versionen der Clients).</summary>
        public static bool IsHost { get; set; }

        private static readonly Dictionary<ulong, Peer> _peers = new Dictionary<ulong, Peer>();
        private static bool _registered;

        /// <summary>Einmal aufrufen: meldet die Empfänger für die Verbindungsnachrichten an.</summary>
        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            // Reihenfolge wichtig: zuerst Lebenszeichen merken, dann verteilen
            SteamP2P.MessageReceived += OnAnyMessage;
            SteamP2P.MessageReceived += MessageRouter.Dispatch;
            MessageRouter.Register(MessageId.Hello, OnHello);
            MessageRouter.Register(MessageId.Welcome, OnWelcome);
            MessageRouter.Register(MessageId.Reject, OnReject);
            MessageRouter.Register(MessageId.Goodbye, OnGoodbye);
            MessageRouter.Register(MessageId.Heartbeat, (sender, reader) => { }); // Zeitstempel setzt OnAnyMessage
            MessageRouter.Register(MessageId.Background, (sender, reader) =>
            {
                if (IsConnected(sender)) _peers[sender].Background = reader.ReadBool();
            });
        }

        public static bool IsConnected(ulong steamId) => _peers.TryGetValue(steamId, out Peer p) && p.State == PeerState.Connected;

        /// <summary>SteamIDs aller verbundenen Spieler (Kopie, darf beim Durchlaufen verändert werden).</summary>
        public static List<ulong> GetConnected()
        {
            var list = new List<ulong>();
            foreach (var pair in _peers)
                if (pair.Value.State == PeerState.Connected) list.Add(pair.Key);
            return list;
        }

        /// <summary>Spieler aufnehmen; ab jetzt wird Hello gesendet, bis die Verbindung steht.</summary>
        public static void Add(ulong steamId)
        {
            if (_peers.ContainsKey(steamId)) return;
            float now = Time.unscaledTime;
            _peers[steamId] = new Peer { AddedAt = now, LastReceived = now };
            Log.Info($"P2P: Verbindungsaufbau zu {steamId} …");
        }

        /// <summary>Spieler entfernen und Sitzung schließen; optional vorher Goodbye senden.</summary>
        public static void Remove(ulong steamId, bool sendGoodbye)
        {
            if (!_peers.Remove(steamId)) return;
            if (sendGoodbye) SteamP2P.Send(steamId, new MessageWriter(MessageId.Goodbye).ToArray(), reliable: true);
            SteamP2P.CloseSession(steamId);
            Log.Info($"P2P: Verbindung zu {steamId} getrennt");
            Removed?.Invoke(steamId);
        }

        public static void RemoveAll(bool sendGoodbye)
        {
            foreach (ulong id in new List<ulong>(_peers.Keys))
                Remove(id, sendGoodbye);
        }

        /// <summary>
        /// Das eigene Spiel stand still (keine Frames). Zeitlimits für alle Mitspieler neu starten,
        /// damit man nicht trennt, nur weil man selbst gehangen hat (Roadmap 2.8).
        /// </summary>
        public static void RestartTimers(float now)
        {
            foreach (Peer peer in _peers.Values)
            {
                peer.LastReceived = now;
                if (peer.State == PeerState.Connecting) peer.AddedAt = now;
            }
        }

        /// <summary>Jeden Frame: Nachrichten abholen, Hello wiederholen.</summary>
        public static void Update(float now)
        {
            SteamP2P.ReceiveAll();

            var lost = new List<ulong>();
            var timedOut = new List<ulong>();
            foreach (var pair in _peers)
            {
                ulong id = pair.Key;
                Peer peer = pair.Value;
                switch (peer.State)
                {
                    case PeerState.Connecting:
                        if (now - peer.AddedAt > Config.ConnectTimeoutSeconds)
                        {
                            timedOut.Add(id);
                            break;
                        }
                        if (now - peer.LastHelloSent >= Config.HelloResendSeconds)
                        {
                            peer.LastHelloSent = now;
                            SendHello(id);
                            Log.Debug($"P2P: Hello an {id} gesendet");
                        }
                        break;

                    case PeerState.Connected:
                        if (now - peer.LastReceived > TimeoutFor(peer))
                        {
                            lost.Add(id);
                            break;
                        }
                        ReportFocus(id, peer, Application.isFocused);
                        if (now - peer.LastHeartbeatSent >= Config.HeartbeatSeconds)
                        {
                            peer.LastHeartbeatSent = now;
                            SteamP2P.Send(id, new MessageWriter(MessageId.Heartbeat).ToArray(), reliable: false);
                        }
                        break;
                }
            }

            // Ereignisse erst nach der Schleife auslösen: Empfänger dürfen Spieler entfernen
            foreach (ulong id in timedOut)
            {
                Log.Warning($"P2P: Verbindungsaufbau zu {id} nach {Config.ConnectTimeoutSeconds} s abgebrochen");
                ConnectTimedOut?.Invoke(id);
            }
            foreach (ulong id in lost)
            {
                if (!_peers.ContainsKey(id)) continue;
                Log.Warning($"P2P: Verbindung zu {id} verloren (seit {TimeoutFor(_peers[id])} s keine Nachricht)");
                ConnectionLost?.Invoke(id);
            }
        }

        private static float TimeoutFor(Peer peer) => peer.Background
            ? Math.Max(Config.ConnectionTimeoutSeconds, Config.BackgroundTimeoutSeconds)
            : Config.ConnectionTimeoutSeconds;

        internal static void ReportFocus(bool focused)
        {
            foreach (var pair in _peers)
                if (pair.Value.State == PeerState.Connected) ReportFocus(pair.Key, pair.Value, focused);
        }

        private static void ReportFocus(ulong id, Peer peer, bool focused)
        {
            if (peer.BackgroundSent == !focused) return;
            var message = new MessageWriter(MessageId.Background).WriteBool(!focused).ToArray();
            if (SteamP2P.Send(id, message, reliable: true)) peer.BackgroundSent = !focused;
        }

        private static void OnAnyMessage(ulong sender, byte[] data)
        {
            if (_peers.TryGetValue(sender, out Peer peer)) peer.LastReceived = Time.unscaledTime;
        }

        private static void SendHello(ulong steamId)
        {
            byte[] hello = new MessageWriter(MessageId.Hello)
                .WriteInt(ModInfo.ProtocolVersion)
                .WriteString(ModInfo.Version)
                .ToArray();
            SteamP2P.Send(steamId, hello, reliable: true);
        }

        private static void OnHello(ulong sender, MessageReader reader)
        {
            if (!_peers.TryGetValue(sender, out Peer peer))
            {
                Log.Debug($"P2P: Hello von unbekanntem Spieler {sender} ignoriert");
                return;
            }

            int protocol = reader.ReadInt();
            string modVersion = reader.ReadString();

            if (!IsHost)
            {
                // Hello vom Host öffnet nur die Sitzung; entschieden wird per Welcome/Reject
                Log.Debug($"P2P: Hello vom Host {sender} (Mod {modVersion}, Protokoll {protocol})");
                return;
            }

            if (peer.State == PeerState.Rejected) return;

            string reason = CheckVersions(protocol, modVersion);
            if (reason != null)
            {
                peer.State = PeerState.Rejected;
                SteamP2P.Send(sender, new MessageWriter(MessageId.Reject).WriteString(reason).ToArray(), reliable: true);
                Log.Warning($"P2P: {sender} abgelehnt: {reason}");
                return;
            }

            // Auch bei wiederholtem Hello erneut Welcome senden (falls das erste verloren ging)
            SteamP2P.Send(sender, new MessageWriter(MessageId.Welcome).ToArray(), reliable: true);
            MarkConnected(sender, peer, $"Mod {modVersion}, Protokoll {protocol}");
        }

        private static void OnWelcome(ulong sender, MessageReader reader)
        {
            if (IsHost || !_peers.TryGetValue(sender, out Peer peer)) return;
            MarkConnected(sender, peer, "vom Host angenommen");
        }

        private static void OnReject(ulong sender, MessageReader reader)
        {
            if (IsHost || !_peers.TryGetValue(sender, out Peer peer)) return;
            string reason = reader.ReadString();
            peer.State = PeerState.Rejected;
            Log.Warning($"P2P: Host {sender} hat die Verbindung abgelehnt: {reason}");
            Rejected?.Invoke(sender, reason);
        }

        private static void OnGoodbye(ulong sender, MessageReader reader)
        {
            if (!_peers.ContainsKey(sender)) return;
            Log.Info($"P2P: {sender} hat sich abgemeldet");
            GoodbyeReceived?.Invoke(sender);
        }

        /// <summary>null = Versionen passen, sonst Grund für die Ablehnung.</summary>
        private static string CheckVersions(int protocol, string modVersion)
        {
            if (modVersion != ModInfo.Version)
                return $"Unterschiedliche Mod-Version: Host {ModInfo.Version}, du {modVersion}";
            if (protocol != ModInfo.ProtocolVersion)
                return $"Unterschiedliche Protokoll-Version: Host {ModInfo.ProtocolVersion}, du {protocol}";
            return null;
        }

        private static void MarkConnected(ulong steamId, Peer peer, string detail)
        {
            if (peer.State == PeerState.Connected) return;
            peer.State = PeerState.Connected;
            peer.LastReceived = Time.unscaledTime;
            Log.Info($"P2P: verbunden mit {steamId} ({detail})");
            Connected?.Invoke(steamId);
        }
    }
}
