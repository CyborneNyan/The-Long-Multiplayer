using System;
using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Steam;
using UnityEngine;
using BasicMenu = Il2Cpp.BasicMenu;
using Panel_MainMenu = Il2Cpp.Panel_MainMenu;

namespace TLDMultiplayer.UI
{
    /// <summary>
    /// Roadmap 1.8: Multiplayer-Untermenü im Stil des Spiels. Der Hauptmenü-Eintrag „Multiplayer“ (1.6) baut das
    /// BasicMenu des Hauptmenüs (Panel_MainMenu.m_BasicMenu) mit eigenen Einträgen neu auf; „Zurück“/Esc stellt das
    /// Hauptmenü über ConfigureMenu wieder her. Solange das Untermenü offen ist, wird ConfigureMenu übersprungen,
    /// damit das Spiel es nicht überschreibt (Patches\MainMenuPatches.cs).
    /// Ablauf: Hosten → Lobby erstellen → automatisch weiter zur Spielstand-Auswahl (Panel_MainMenu.OnSandbox).
    /// Beitreten → Liste der Freunde, die hosten → verbinden → weiter zur Spielstand-Auswahl (bis 3.10 der eigene).
    /// </summary>
    public static class MultiplayerMenu
    {
        private enum Page { Main, Join }

        private sealed class Entry
        {
            public string Label;
            public string Description;
            public Action OnClick;
            public bool Selectable = true;
        }

        private static Panel_MainMenu _panel;
        private static Page _page;
        private static bool _open;
        private static bool _continueWhenReady;
        private static string _signature;
        private static float _nextCheck;
        private static float _nextFriendRefresh;
        private static List<HostingFriend> _friends = new List<HostingFriend>();
        private static Il2CppSystem.Action _back;
        // Klick-Aktion erst im nächsten Update ausführen: das Menü nicht umbauen, während es den Klick noch verarbeitet
        private static Action _pending;
        // Klicks bis zu diesem Zeitpunkt ignorieren: nach einem Umbau verschieben sich die Einträge, ein zweiter Klick
        // an dieselbe Stelle träfe sonst einen anderen Eintrag (Test 17:22: Doppelklick auf „Hosten“ traf „Zurück“)
        private static float _ignoreClicksUntil;
        // Umgewandelte Delegates festhalten, solange das Menü sie benutzt
        private static readonly List<Il2CppSystem.Action> _actions = new List<Il2CppSystem.Action>();

        // Abstand der Statusprüfung (nur Anzeige, keine Spiel-Logik)
        private const float CheckSeconds = 0.5f;

        public static bool IsOpen => _open;

        /// <summary>Vom Hauptmenü-Eintrag „Multiplayer“ aufgerufen.</summary>
        public static void Open(Panel_MainMenu panel)
        {
            if (panel == null || panel.m_BasicMenu == null)
            {
                Log.Warning("Multiplayer-Menü: Hauptmenü nicht verfügbar, öffne stattdessen das Lobby-Fenster");
                LobbyWindow.Open();
                return;
            }
            _panel = panel;
            _open = true;
            _page = Page.Main;
            _nextFriendRefresh = 0f;
            Build(0);
            Log.Info("Multiplayer-Menü geöffnet");
        }

        /// <summary>Jeden Frame: Status prüfen, bei Änderungen neu aufbauen, nach Hosten/Beitreten weiter.</summary>
        public static void Update(float now)
        {
            if (!_open) return;
            if (_panel == null || _panel.m_BasicMenu == null || !_panel.gameObject.activeInHierarchy)
            {
                _open = false;
                _panel = null;
                return;
            }
            try
            {
                if (_pending != null)
                {
                    Action run = _pending;
                    _pending = null;
                    run();
                    if (!_open) return;
                }
                // Jeden Frame prüfen, damit die Spielstand-Auswahl sofort aufgeht, sobald die Lobby steht
                if (_continueWhenReady && IsReadyToContinue())
                {
                    _continueWhenReady = false;
                    ContinueToSaves();
                    return;
                }
                if (now < _nextCheck) return;
                _nextCheck = now + CheckSeconds;
                if (_page == Page.Join && now >= _nextFriendRefresh) RefreshFriends(now);
                if (Signature() != _signature) Build(_panel.m_BasicMenu.GetSelectedItemIndex());
            }
            catch (Exception ex)
            {
                Log.Error("Multiplayer-Menü: Aktualisieren fehlgeschlagen", ex);
                Close();
            }
        }

        // ---- Aufbau ----

        private static List<Entry> Entries()
        {
            var list = new List<Entry>();
            string status = StatusText();
            NetworkSession.SessionState state = NetworkSession.State;

            if (!NetworkSession.IsSteamReady)
            {
                list.Add(new Entry { Label = "Steam nicht bereit", Description = "Steam läuft nicht oder ist noch nicht bereit.", Selectable = false });
            }
            else if (_page == Page.Join)
            {
                if (_friends.Count == 0)
                    list.Add(new Entry { Label = "Niemand hostet gerade", Description = "Keiner deiner Steam-Freunde hostet gerade ein Spiel.\nDie Liste aktualisiert sich von selbst.", Selectable = false });
                foreach (HostingFriend friend in _friends)
                {
                    HostingFriend f = friend;
                    list.Add(new Entry
                    {
                        Label = f.Name,
                        Description = $"Dem Spiel von {f.Name} beitreten.\nDanach wählst du deinen Spielstand.",
                        OnClick = () => JoinFriend(f),
                    });
                }
                list.Add(new Entry { Label = "Aktualisieren", Description = "Liste der Freunde, die hosten, neu laden.", OnClick = () => RefreshFriends(Time.unscaledTime) });
            }
            else if (state == NetworkSession.SessionState.Idle)
            {
                list.Add(new Entry { Label = "Hosten", Description = "Ein Spiel für Steam-Freunde öffnen.\nDanach wählst du den Spielstand.\n\n" + status, OnClick = HostGame });
                list.Add(new Entry { Label = "Beitreten", Description = "Einem Steam-Freund beitreten, der gerade hostet.\n\n" + status, OnClick = ShowJoin });
            }
            else if (state == NetworkSession.SessionState.CreatingLobby || state == NetworkSession.SessionState.JoiningLobby)
            {
                list.Add(new Entry { Label = "Abbrechen", Description = status, OnClick = LeaveSession });
            }
            else
            {
                list.Add(new Entry { Label = "Weiter zum Spielstand", Description = "Spielstand wählen und losspielen.\n\n" + status, OnClick = ContinueToSaves });
                list.Add(new Entry { Label = "Verlassen", Description = "Die Sitzung verlassen.\n\n" + status, OnClick = LeaveSession });
            }

            list.Add(new Entry { Label = "Zurück", Description = status, OnClick = Back });
            return list;
        }

        private static void Build(int selected)
        {
            BasicMenu menu = _panel.m_BasicMenu;
            List<Entry> entries = Entries();
            _signature = Signature();

            menu.Reset();
            _actions.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                Action click = e.OnClick ?? (() => { });
                var action = DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(() => SafeClick(e.Label, click)));
                _actions.Add(action);
                menu.AddItem("tldmp_" + i, 1000 + i, i, e.Label, e.Description, string.Empty, action,
                    menu.m_ButtonTextColor_Normal, menu.m_ButtonTextColor_Hover);
            }
            _back ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(() => SafeClick("Zurück (Esc)", Back)));
            menu.SetBackAction(_back);
            menu.Refresh();
            for (int i = 0; i < entries.Count; i++)
                if (!entries[i].Selectable) menu.SetItemSelectable(i, false);

            int index = Math.Max(0, Math.Min(selected, entries.Count - 1));
            if (!entries[index].Selectable) index = entries.FindIndex(x => x.Selectable);
            if (index >= 0) menu.SetItemSelected(index);
            _ignoreClicksUntil = Time.unscaledTime + Config.MenuClickGuardSeconds;
            Log.Debug($"Multiplayer-Menü aufgebaut ({_page}, {entries.Count} Einträge, Status: {NetworkSession.State})");
        }

        /// <summary>Was die Anzeige bestimmt; ändert es sich, wird das Menü neu aufgebaut.</summary>
        private static string Signature()
        {
            var sb = new StringBuilder();
            sb.Append(_page).Append('|').Append(NetworkSession.IsSteamReady).Append('|').Append(NetworkSession.State).Append('|').Append(NetworkSession.LastMessage);
            if (_page == Page.Join)
                foreach (HostingFriend f in _friends) sb.Append('|').Append(f.LobbyId).Append(f.Name);
            foreach (NetworkSession.PlayerInfo p in NetworkSession.GetPlayers())
                sb.Append('|').Append(p.SteamId).Append(p.Connected);
            return sb.ToString();
        }

        internal static string StatusText()
        {
            var sb = new StringBuilder();
            switch (NetworkSession.State)
            {
                case NetworkSession.SessionState.Idle: sb.Append("Status: nicht verbunden"); break;
                case NetworkSession.SessionState.CreatingLobby: sb.Append("Status: Lobby wird erstellt …"); break;
                case NetworkSession.SessionState.JoiningLobby: sb.Append("Status: trete bei …"); break;
                case NetworkSession.SessionState.Hosting: sb.Append("Status: du hostest"); break;
                case NetworkSession.SessionState.Joined: sb.Append("Status: in einer Lobby"); break;
                default: sb.Append("Status: ").Append(NetworkSession.State); break;
            }
            List<NetworkSession.PlayerInfo> players = NetworkSession.GetPlayers();
            if (players.Count > 0)
            {
                sb.Append($" ({players.Count}/{Math.Max(2, Config.MaxPlayers)} Spieler)");
                foreach (NetworkSession.PlayerInfo p in players)
                {
                    if (p.IsLocal) continue;
                    sb.Append('\n').Append(p.Name).Append(p.IsHost ? " (Host)" : "").Append(p.Connected ? ": verbunden" : ": verbinde …");
                }
            }
            if (!string.IsNullOrEmpty(NetworkSession.LastMessage) && NetworkSession.State == NetworkSession.SessionState.Idle)
                sb.Append('\n').Append(NetworkSession.LastMessage);
            return sb.ToString();
        }

        // ---- Aktionen ----

        private static void SafeClick(string label, Action action)
        {
            try
            {
                if (Time.unscaledTime < _ignoreClicksUntil)
                {
                    Log.Debug($"Multiplayer-Menü: „{label}“ ignoriert (Menü wurde gerade umgebaut)");
                    return;
                }
                Log.Debug($"Multiplayer-Menü: „{label}“ gewählt");
                _pending = action;
            }
            catch (Exception ex)
            {
                Log.Error($"Multiplayer-Menü: Aktion „{label}“ fehlgeschlagen", ex);
            }
        }

        private static void HostGame()
        {
            Log.Info("Multiplayer-Menü: Hosten");
            _continueWhenReady = true;
            NetworkSession.Host();
            Build(0);
        }

        private static void ShowJoin()
        {
            _page = Page.Join;
            RefreshFriends(Time.unscaledTime);
            Build(0);
        }

        private static void JoinFriend(HostingFriend friend)
        {
            Log.Info($"Multiplayer-Menü: Beitreten bei {friend.Name}");
            _continueWhenReady = true;
            _page = Page.Main;
            NetworkSession.Join(friend.LobbyId);
            Build(0);
        }

        private static void LeaveSession()
        {
            _continueWhenReady = false;
            NetworkSession.Leave();
            Build(0);
        }

        private static void RefreshFriends(float now)
        {
            _nextFriendRefresh = now + Config.FriendListRefreshSeconds;
            _friends = NetworkSession.GetHostingFriends();
        }

        /// <summary>Host: Lobby steht. Partner: mit dem Host verbunden.</summary>
        private static bool IsReadyToContinue()
        {
            switch (NetworkSession.State)
            {
                case NetworkSession.SessionState.Hosting: return true;
                case NetworkSession.SessionState.Joined: return NetworkSession.GetPlayers().Exists(p => !p.IsLocal && p.Connected);
                default: return false;
            }
        }

        /// <summary>Weiter zur Spielstand-Auswahl des Spiels (Survival-Untermenü).</summary>
        private static void ContinueToSaves()
        {
            Panel_MainMenu panel = _panel;
            Log.Info("Multiplayer-Menü: weiter zur Spielstand-Auswahl");
            Close();
            panel?.OnSandbox();
        }

        private static void Back()
        {
            if (_page == Page.Join)
            {
                _page = Page.Main;
                Build(1);
                return;
            }
            Close();
        }

        /// <summary>Untermenü schließen und das normale Hauptmenü wiederherstellen.</summary>
        private static void Close()
        {
            Panel_MainMenu panel = _panel;
            _open = false;
            _page = Page.Main;
            _panel = null;
            _pending = null;
            if (panel == null || panel.m_BasicMenu == null) return;
            // Wie das Spiel bei der Rückkehr aus einem Untermenü: OnMainMenuTop baut und zeigt das Hauptmenü.
            // (Test 16:14: nur Reset + ConfigureMenu ließ das Menü unsichtbar zurück.)
            panel.m_BasicMenu.Reset();
            panel.OnMainMenuTop();
            if (panel.m_BasicMenu.GetItemCount() == 0)
            {
                Log.Warning("Multiplayer-Menü: Hauptmenü nach OnMainMenuTop leer, baue es direkt auf");
                panel.ConfigureMenu();
                panel.m_BasicMenu.Refresh();
            }
            _actions.Clear();
            Log.Debug($"Multiplayer-Menü geschlossen, Hauptmenü wiederhergestellt ({panel.m_BasicMenu.GetItemCount()} Einträge, sichtbar {panel.m_BasicMenu.IsEnabled()})");
        }
    }
}
