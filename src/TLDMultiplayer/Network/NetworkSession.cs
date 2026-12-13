using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using UnityEngine;
using TLDMultiplayer.Network.Steam;

namespace TLDMultiplayer.Network
{
    /// <summary>
    /// Mehrspieler-Sitzung: verbindet Steam-Lobby und P2P. Einstieg für die Bedienung (Hosten, Beitreten, Verlassen).
    /// Update() jeden Frame aufrufen.
    /// </summary>
    public static class NetworkSession
    {
        public enum SessionState { Idle, CreatingLobby, Hosting, JoiningLobby, Joined }

        /// <summary>Ein Mitspieler für die Anzeige.</summary>
        public readonly struct PlayerInfo
        {
            public readonly ulong SteamId;
            public readonly string Name;
            public readonly bool IsHost;
            public readonly bool IsLocal;
            public readonly bool Connected;

            public PlayerInfo(ulong steamId, string name, bool isHost, bool isLocal, bool connected)
            {
                SteamId = steamId;
                Name = name;
                IsHost = isHost;
                IsLocal = isLocal;
                Connected = connected;
            }
        }

        public static SessionState State { get; private set; } = SessionState.Idle;

        /// <summary>Letzte Meldung für die Anzeige (z. B. Fehlergrund).</summary>
        public static string LastMessage { get; private set; } = string.Empty;

        public static ulong LobbyId => _lobby.LobbyId;
        public static event Action Ended;

        private static readonly SteamLobby _lobby = new SteamLobby();
        private static float _nextLobbyPoll;
        private static bool _initialized;

        /// <summary>true, sobald das Spiel Steam initialisiert hat.</summary>
        public static bool IsSteamReady
        {
            get
            {
                try { return SteamNative.SteamAPI_IsSteamRunning() && SteamNative.SteamAPI_SteamUser_v021() != IntPtr.Zero; }
                catch (Exception) { return false; }
            }
        }

        public static ulong LocalSteamId => SteamNative.SteamAPI_ISteamUser_GetSteamID(SteamNative.SteamAPI_SteamUser_v021());

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _lobby.Entered += OnLobbyEntered;
            _lobby.Failed += reason => { State = SessionState.Idle; LastMessage = reason; };
            _lobby.MemberJoined += OnMemberJoined;
            _lobby.MemberLeft += OnMemberLeft;
            _lobby.Lost += OnLobbyLost;
            PeerConnections.Init();
            PeerConnections.Connected += id => LastMessage = $"Verbunden mit {GetName(id)}";
            PeerConnections.GoodbyeReceived += OnPeerGoodbye;
            PeerConnections.Rejected += OnRejected;
            PeerConnections.ConnectionLost += OnConnectionLost;
            PeerConnections.ConnectTimedOut += OnConnectTimedOut;
        }

        /// <summary>Neue Lobby erstellen und als Host warten.</summary>
        public static void Host()
        {
            if (State != SessionState.Idle || !IsSteamReady) return;
            EnsureInitialized();
            if (!OpenPipe()) return;
            InitRelay();
            State = SessionState.CreatingLobby;
            LastMessage = "Lobby wird erstellt …";
            _lobby.Create(Math.Max(2, Config.MaxPlayers));
        }

        /// <summary>Der Lobby eines Freundes beitreten.</summary>
        public static void Join(ulong lobbyId)
        {
            if (State != SessionState.Idle || !IsSteamReady || lobbyId == 0) return;
            EnsureInitialized();
            if (!OpenPipe()) return;
            InitRelay();
            State = SessionState.JoiningLobby;
            LastMessage = "Trete bei …";
            _lobby.Join(lobbyId);
        }

        /// <summary>Sitzung verlassen: Goodbye senden, P2P schließen, Lobby verlassen.</summary>
        private static float _lastFrame = float.NaN;
        private static bool _backgroundActive;
        private static bool _previousRunInBackground;

        /// <summary>
        /// Solange eine Sitzung offen ist, läuft das Spiel auch minimiert/im Hintergrund weiter,
        /// damit Herzschlag und Positionen nicht ausbleiben (Roadmap 2.8). Danach alter Wert.
        /// </summary>
        private static int _backgroundResets;

        /// <summary>Während einer Sitzung läuft das Spiel ohne Fokus weiter (Fokus-Pause wird übersprungen, Patches\FocusPatch.cs).</summary>
        public static bool KeepRunningWhenUnfocused => State != SessionState.Idle;

        private static void UpdateBackgroundMode()
        {
            bool wanted = State != SessionState.Idle;
            if (wanted && _backgroundActive && !Application.runInBackground)
            {
                // Das Spiel hat den Wert zurückgesetzt (Test 2026-12-13: minimiert stand das Spiel trotz 2.8 still)
                Application.runInBackground = true;
                _backgroundResets++;
                if (_backgroundResets == 1 || _backgroundResets % 100 == 0)
                    Log.Warning($"Hintergrundbetrieb war vom Spiel ausgeschaltet worden, wieder an ({_backgroundResets}×)");
            }
            if (wanted == _backgroundActive) return;
            _backgroundActive = wanted;
            if (wanted)
            {
                _previousRunInBackground = Application.runInBackground;
                Application.runInBackground = true;
                Log.Info($"Hintergrundbetrieb an (Spiel läuft minimiert weiter, vorher {(_previousRunInBackground ? "an" : "aus")})");
            }
            else
            {
                Application.runInBackground = _previousRunInBackground;
                Log.Info($"Hintergrundbetrieb wieder {(_previousRunInBackground ? "an" : "aus")} (wie vor der Sitzung)");
            }
        }

        /// <summary>Lange Lücke zwischen zwei Frames = eigenes Spiel stand still: Zeitlimits neu starten.</summary>
        private static void DetectStall(float now)
        {
            float gap = float.IsNaN(_lastFrame) ? 0f : now - _lastFrame;
            _lastFrame = now;
            if (gap <= Config.StallSeconds) return;
            if (State != SessionState.Hosting && State != SessionState.Joined) return;
            PeerConnections.RestartTimers(now);
            Log.Info($"Spiel stand {gap:F1} s still, Verbindungs-Zeitlimits neu gestartet");
        }

        public static void Leave()
        {
            if (State == SessionState.Idle) return;
            PeerConnections.RemoveAll(sendGoodbye: true);
            _lobby.Leave();
            State = SessionState.Idle;
            PeerConnections.IsHost = false;
            Ended?.Invoke();
            LastMessage = "Sitzung verlassen";
            Log.Info("Sitzung verlassen");
        }

        /// <summary>Jeden Frame aufrufen.</summary>
        public static void Update(float now)
        {
            if (!_initialized) return;

            try
            {
                UpdateBackgroundMode();
                DetectStall(now);

                // Eigene Steam-Pipe jeden Frame abarbeiten, damit keine Ergebnisse liegen bleiben
                SteamPipe.RunFrame();
                if (State == SessionState.Idle) return;

                if (now >= _nextLobbyPoll)
                {
                    _nextLobbyPoll = now + Config.LobbyPollSeconds;
                    _lobby.Poll(LocalSteamId);
                }
                if (State == SessionState.Hosting || State == SessionState.Joined)
                    PeerConnections.Update(now);
            }
            catch (Exception ex)
            {
                Log.Error("Fehler im Netzwerk-Update", ex);
            }
        }

        /// <summary>Spieler der aktuellen Lobby für die Anzeige.</summary>
        public static List<PlayerInfo> GetPlayers()
        {
            var list = new List<PlayerInfo>();
            if (_lobby.State != SteamLobby.LobbyState.InLobby) return list;
            ulong local = LocalSteamId;
            foreach (ulong id in _lobby.Members)
            {
                bool isLocal = id == local;
                list.Add(new PlayerInfo(id, GetName(id), id == _lobby.OwnerId, isLocal, isLocal || PeerConnections.IsConnected(id)));
            }
            return list;
        }

        /// <summary>Freunde, die gerade TLD mit einer Lobby spielen.</summary>
        public static List<HostingFriend> GetHostingFriends()
        {
            return IsSteamReady ? SteamLobby.GetHostingFriends() : new List<HostingFriend>();
        }

        public static string GetName(ulong steamId)
        {
            return SteamNative.ReadUtf8(SteamNative.SteamAPI_ISteamFriends_GetFriendPersonaName(SteamNative.SteamAPI_SteamFriends_v017(), steamId));
        }

        private static void OnLobbyEntered()
        {
            if (_lobby.IsOwner)
            {
                State = SessionState.Hosting;
                PeerConnections.IsHost = true;
                LastMessage = "Warte auf Mitspieler …";
                // Mitglieder, die schon da sind, kommen über MemberJoined
            }
            else
            {
                State = SessionState.Joined;
                PeerConnections.IsHost = false;
                LastMessage = $"Verbinde mit Host {GetName(_lobby.OwnerId)} …";
                PeerConnections.Add(_lobby.OwnerId);
            }
        }

        private static void OnMemberJoined(ulong steamId)
        {
            Log.Info($"Lobby: {GetName(steamId)} ({steamId}) ist beigetreten");
            // Host-autoritativ: Der Host verbindet sich mit jedem Client, ein Client nur mit dem Host
            if (_lobby.IsOwner) PeerConnections.Add(steamId);
        }

        private static void OnMemberLeft(ulong steamId)
        {
            Log.Info($"Lobby: {GetName(steamId)} ({steamId}) hat die Lobby verlassen");
            PeerConnections.Remove(steamId, sendGoodbye: false);

            if (!_lobby.IsOwner && steamId == _lobby.OwnerId)
            {
                Log.Warning("Der Host hat die Lobby verlassen");
                Leave();
                LastMessage = "Host hat die Sitzung beendet";
            }
        }

        private static void OnPeerGoodbye(ulong steamId)
        {
            if (!_lobby.IsOwner && steamId == _lobby.OwnerId)
            {
                Leave();
                LastMessage = "Host hat die Sitzung beendet";
            }
            else
            {
                PeerConnections.Remove(steamId, sendGoodbye: false);
                LastMessage = $"{GetName(steamId)} hat die Sitzung verlassen";
            }
        }

        private static void OnConnectionLost(ulong steamId)
        {
            if (_lobby.IsOwner)
            {
                // Host: nur diesen Spieler entfernen, die Lobby bleibt offen
                PeerConnections.Remove(steamId, sendGoodbye: false);
                LastMessage = $"Verbindung zu {GetName(steamId)} verloren";
            }
            else
            {
                PeerConnections.RemoveAll(sendGoodbye: false);
                Leave();
                LastMessage = "Verbindung zum Host verloren";
            }
        }

        private static void OnConnectTimedOut(ulong steamId)
        {
            if (_lobby.IsOwner)
            {
                PeerConnections.Remove(steamId, sendGoodbye: false);
                LastMessage = $"Verbindung zu {GetName(steamId)} kam nicht zustande";
            }
            else
            {
                PeerConnections.RemoveAll(sendGoodbye: false);
                Leave();
                LastMessage = "Verbindung zum Host kam nicht zustande";
            }
        }

        private static void OnLobbyLost()
        {
            PeerConnections.RemoveAll(sendGoodbye: true);
            Leave();
            LastMessage = "Lobby nicht mehr vorhanden, Sitzung beendet";
        }

        private static void OnRejected(ulong hostId, string reason)
        {
            // Abgelehnt: kein Goodbye nötig, einfach gehen und den Grund anzeigen
            PeerConnections.RemoveAll(sendGoodbye: false);
            Leave();
            LastMessage = $"Abgelehnt: {reason}";
        }

        /// <summary>Beim Beenden des Spiels: Sitzung verlassen und eigene Steam-Pipe schließen.</summary>
        public static void Shutdown()
        {
            Leave();
            SteamPipe.Close();
        }

        private static bool OpenPipe()
        {
            if (SteamPipe.EnsureOpen()) return true;
            LastMessage = "Eigene Steam-Verbindung konnte nicht geöffnet werden (siehe Log)";
            return false;
        }

        private static void InitRelay()
        {
            // Verbindung zum Steam-Relay-Netz schon vorab aufbauen, damit der P2P-Aufbau schneller geht
            SteamNative.SteamAPI_ISteamNetworkingUtils_InitRelayNetworkAccess(SteamNative.SteamAPI_SteamNetworkingUtils_SteamAPI_v004());
        }
    }
}
