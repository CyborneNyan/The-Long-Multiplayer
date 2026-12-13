using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Steam;
using TLDMultiplayer.Sync;
using UnityEngine;

namespace TLDMultiplayer.UI
{
    /// <summary>
    /// Einfaches Lobby-Fenster (Unity IMGUI), nur zur Fehlersuche (Roadmap 1.10): öffnen/schließen mit der Taste aus der
    /// Konfiguration (Standard F6), wenn DebugWindow an ist.
    /// Zeigt Status, Hosten, hostende Freunde mit Beitreten, Spielerliste und Verlassen.
    /// </summary>
    public static class LobbyWindow
    {
        // Layout des Fensters in Pixeln (reine Darstellung)
        private const float X = 20f, Y = 20f, Width = 400f;
        private const float Padding = 10f, LineHeight = 24f, ButtonWidth = 110f, Gap = 4f;

        private static bool _open;
        private static KeyCode _toggleKey = KeyCode.None;
        private static string _toggleKeyName;
        private static float _nextFriendRefresh;
        private static List<HostingFriend> _friends = new List<HostingFriend>();

        // Mauszustand vor dem Öffnen, wird beim Schließen wiederhergestellt
        private static bool _prevCursorVisible;
        private static CursorLockMode _prevCursorLock;

        /// <summary>Jeden Frame aufrufen (Tastenabfrage). Die Taste wirkt nur mit DebugWindow = true (Roadmap 1.10);
        /// Open() als Notlösung aus dem Multiplayer-Menü geht immer.</summary>
        public static void Update()
        {
            // Ohne DebugWindow nur schließen (falls die Notlösung das Fenster geöffnet hat), nie öffnen
            if (!Config.DebugWindow && !_open) return;
            KeyCode key = GetToggleKey();
            if (key != KeyCode.None && Input.GetKeyDown(key)) Toggle();
        }

        /// <summary>Aus OnGUI aufrufen.</summary>
        public static void Draw()
        {
            if (!_open) return;

            // Maus freigeben, solange das Fenster offen ist (das Spiel setzt sie sonst evtl. zurück)
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            try
            {
                DrawContent();
            }
            catch (Exception ex)
            {
                Log.Error("Fehler beim Zeichnen des Lobby-Fensters", ex);
                Close();
            }
        }

        private static void DrawContent()
        {
            var lines = new List<Action<float>>();
            NetworkSession.SessionState state = NetworkSession.State;
            bool steamReady = NetworkSession.IsSteamReady;

            // Inhalt Zeile für Zeile sammeln, damit die Fensterhöhe passt
            lines.Add(y => GUI.Label(Row(y), $"Status: {StateText(state, steamReady)}"));
            if (!string.IsNullOrEmpty(NetworkSession.LastMessage))
                lines.Add(y => GUI.Label(Row(y), NetworkSession.LastMessage));

            if (steamReady && state == NetworkSession.SessionState.Idle)
            {
                lines.Add(y => { if (GUI.Button(new Rect(X + Padding, y, ButtonWidth, LineHeight - Gap), "Hosten")) NetworkSession.Host(); });

                RefreshFriendsIfDue();
                lines.Add(y => GUI.Label(Row(y), "Freunde, die hosten:"));
                if (_friends.Count == 0)
                    lines.Add(y => GUI.Label(Row(y), "  (keine)"));
                foreach (HostingFriend friend in _friends)
                {
                    HostingFriend f = friend;
                    lines.Add(y =>
                    {
                        GUI.Label(new Rect(X + Padding, y, Width - 3 * Padding - ButtonWidth, LineHeight), $"  {f.Name}");
                        if (GUI.Button(new Rect(X + Width - Padding - ButtonWidth, y, ButtonWidth, LineHeight - Gap), "Beitreten"))
                            NetworkSession.Join(f.LobbyId);
                    });
                }
            }

            if (state == NetworkSession.SessionState.Hosting || state == NetworkSession.SessionState.Joined)
            {
                lines.Add(y => GUI.Label(Row(y), "Spieler:"));
                foreach (NetworkSession.PlayerInfo p in NetworkSession.GetPlayers())
                {
                    NetworkSession.PlayerInfo player = p;
                    string tags = (player.IsHost ? " [Host]" : "") + (player.IsLocal ? " (du)" : "");
                    string conn = player.IsLocal ? "" : (player.Connected ? " – verbunden" : " – verbinde …");
                    lines.Add(y => GUI.Label(Row(y), $"  {player.Name}{tags}{conn}"));
                    if (!player.IsLocal && player.Connected)
                    {
                        // Wo ist der Mitspieler? (2.4)
                        string where = RemotePlayers.DescribeLocation(player.SteamId);
                        lines.Add(y => GUI.Label(Row(y), $"      {where}"));
                    }
                }
            }

            if ((state == NetworkSession.SessionState.Hosting || state == NetworkSession.SessionState.Joined) && PlayerSync.LocalScene != null)
            {
                // Uhrzeit und Wetter (2.5 / 2.6)
                string world = WorldText(state == NetworkSession.SessionState.Hosting);
                lines.Add(y => GUI.Label(Row(y), world));
            }

            if (state != NetworkSession.SessionState.Idle)
                lines.Add(y => { if (GUI.Button(new Rect(X + Padding, y, ButtonWidth, LineHeight - Gap), "Verlassen")) NetworkSession.Leave(); });

            lines.Add(y => GUI.Label(Row(y), $"[{_toggleKeyName}] Fenster schließen"));

            float height = 2 * Padding + LineHeight * (lines.Count + 1);
            GUI.Box(new Rect(X, Y, Width, height), $"TLD Multiplayer {ModInfo.Version}");

            float rowY = Y + Padding + LineHeight;
            foreach (Action<float> line in lines)
            {
                line(rowY);
                rowY += LineHeight;
            }
        }

        private static Rect Row(float y) => new Rect(X + Padding, y, Width - 2 * Padding, LineHeight);

        private static string StateText(NetworkSession.SessionState state, bool steamReady)
        {
            if (!steamReady) return "Steam nicht bereit";
            switch (state)
            {
                case NetworkSession.SessionState.Idle: return "Nicht verbunden";
                case NetworkSession.SessionState.CreatingLobby: return "Lobby wird erstellt …";
                case NetworkSession.SessionState.Hosting: return "Du hostest";
                case NetworkSession.SessionState.JoiningLobby: return "Trete bei …";
                case NetworkSession.SessionState.Joined: return "In fremder Lobby";
                default: return state.ToString();
            }
        }

        private static void RefreshFriendsIfDue()
        {
            float now = Time.unscaledTime;
            if (now < _nextFriendRefresh) return;
            _nextFriendRefresh = now + Config.FriendListRefreshSeconds;
            _friends = NetworkSession.GetHostingFriends();
        }

        private static void Toggle()
        {
            if (_open) Close();
            else Open();
        }

        /// <summary>Fenster öffnen, z. B. über den Multiplayer-Eintrag im Hauptmenü (1.6).</summary>
        public static void Open()
        {
            if (_open) return;
            _prevCursorVisible = Cursor.visible;
            _prevCursorLock = Cursor.lockState;
            _nextFriendRefresh = 0f;
            _open = true;
            Log.Debug("Lobby-Fenster geöffnet");
        }

        private static void Close()
        {
            _open = false;
            Cursor.visible = _prevCursorVisible;
            Cursor.lockState = _prevCursorLock;
            Log.Debug("Lobby-Fenster geschlossen");
        }

        private static KeyCode GetToggleKey()
        {
            string name = Config.LobbyWindowKey;
            if (name == _toggleKeyName) return _toggleKey;
            _toggleKeyName = name;
            if (!Enum.TryParse(name, true, out _toggleKey))
            {
                Log.Warning($"Unbekannte Taste '{name}' in LobbyWindowKey, nutze F6");
                _toggleKey = KeyCode.F6;
            }
            return _toggleKey;
        }

        /// <summary>Eine Zeile mit eigener Uhrzeit/Wetter und beim Client zusätzlich der des Hosts.</summary>
        private static string WorldText(bool isHost)
        {
            string own = TimeSync.TryReadLocal(out int day, out float time) ? $"Tag {day}, {TimeSync.Format(time)}" : "?";
            string ownWeather = WeatherSync.TryReadLocal(out _, out var stage) ? stage.ToString() : "?";
            if (isHost) return $"Uhrzeit {own}, Wetter {ownWeather}";
            string host = TimeSync.HasHostTime ? $"Tag {TimeSync.HostDay}, {TimeSync.Format(TimeSync.HostNormalizedTime)}" : "?";
            string hostWeather = WeatherSync.HasHostWeather ? $"{WeatherSync.HostStage}" : "?";
            return $"Du: {own}, {ownWeather} | Host: {host}, {hostWeather}";
        }
    }
}
