using System;
using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using UnityEngine;
using BasicMenu = Il2Cpp.BasicMenu;
using Panel_PauseMenu = Il2Cpp.Panel_PauseMenu;
using PauseMenuItemType = Il2Cpp.Panel_PauseMenu.PauseMenuItemType;

namespace TLDMultiplayer.UI
{
    /// <summary>
    /// Roadmap 1.9: Eintrag „Multiplayer“ im Pausenmenü (Esc), nur während einer Sitzung. Das Spiel baut das Menü in
    /// Panel_PauseMenu.ConfigureMenu aus m_MenuItems (List&lt;PauseMenuItemType&gt;) in m_BasicMenu auf. Wie im Hauptmenü
    /// (1.6) fügt die Mod vor „Beenden“ einen eigenen Typ-Wert ein und setzt danach Label, Beschreibung und Aktion.
    /// Fehlt der Eintrag nach dem Aufbau (das Spiel könnte m_MenuItems selbst neu füllen), wird er direkt ins BasicMenu
    /// eingefügt. Der Klick öffnet ein Untermenü im selben BasicMenu: Status und Spieler in der Beschreibung,
    /// „Verlassen“ und „Zurück“. Zurück/Esc baut das Pausenmenü über ConfigureMenu wieder auf.
    /// </summary>
    public static class PauseMenuEntry
    {
        // Eigener Wert außerhalb der Spiel-Werte (BackToGame … Debug)
        private const PauseMenuItemType MultiplayerType = (PauseMenuItemType)100;
        private const string Label = "Multiplayer";
        private const string EntryId = "tldmp_pause";

        private static Panel_PauseMenu _panel;
        private static Il2CppSystem.Action _entryAction;
        private static Il2CppSystem.Action _back;
        private static Il2CppSystem.Action _gameBack;
        private static readonly List<Il2CppSystem.Action> _actions = new List<Il2CppSystem.Action>();
        private static bool _open;
        private static Action _pending;
        private static float _ignoreClicksUntil;
        private static float _nextCheck;
        private static string _signature;

        // Abstand der Statusprüfung (nur Anzeige, keine Spiel-Logik)
        private const float CheckSeconds = 0.5f;

        public static bool IsOpen => _open;

        private static bool InSession => NetworkSession.State != NetworkSession.SessionState.Idle;

        // ---- Eintrag im Pausenmenü ----

        /// <summary>Vor ConfigureMenu: eigenen Typ entfernen und während einer Sitzung vor „Beenden“ einfügen.</summary>
        internal static void BeforeConfigure(Panel_PauseMenu panel)
        {
            try
            {
                var items = panel?.m_MenuItems;
                if (items == null) return;
                for (int i = items.Count - 1; i >= 0; i--)
                    if (items[i] == MultiplayerType) items.RemoveAt(i);
                if (!InSession) return;
                int quit = -1;
                for (int i = 0; i < items.Count; i++)
                    if (items[i] == PauseMenuItemType.Quit) quit = i;
                if (quit >= 0) items.Insert(quit, MultiplayerType);
                else items.Add(MultiplayerType);
            }
            catch (Exception ex)
            {
                Log.Error("Pausenmenü: Multiplayer-Eintrag konnte nicht eingefügt werden", ex);
            }
        }

        /// <summary>Nach ConfigureMenu: Label, Beschreibung und Aktion setzen, notfalls den Eintrag direkt einfügen.</summary>
        internal static void AfterConfigure(Panel_PauseMenu panel)
        {
            try
            {
                _panel = panel;
                BasicMenu menu = panel?.m_BasicMenu;
                var models = menu?.m_ItemModelList;
                if (models == null || !InSession) return;
                _entryAction ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnEntryClick));
                string description = "Mehrspieler-Sitzung: Status, Spieler und Verlassen.\n\n" + MultiplayerMenu.StatusText();

                foreach (var model in models)
                {
                    if (model == null || (model.m_Value != (int)MultiplayerType && model.m_Id != EntryId)) continue;
                    model.m_LabelText = Label;
                    model.m_DescriptionText = description;
                    model.m_Action = _entryAction;
                    menu.Refresh();
                    Log.Debug($"Pausenmenü: Multiplayer-Eintrag verbunden (Id '{model.m_Id}', Index {model.m_ItemIndex})");
                    return;
                }

                // Nicht vom Spiel angelegt: direkt ins BasicMenu vor „Beenden“ einfügen
                int quit = -1;
                for (int i = 0; i < models.Count; i++)
                    if (models[i] != null && models[i].m_Value == (int)PauseMenuItemType.Quit) quit = i;
                var added = menu.AddItem(EntryId, (int)MultiplayerType, models.Count, Label, description, string.Empty,
                    _entryAction, menu.m_ButtonTextColor_Normal, menu.m_ButtonTextColor_Hover);
                if (quit >= 0 && added != null)
                {
                    models.Remove(added);
                    models.Insert(quit, added);
                    for (int i = 0; i < models.Count; i++)
                        if (models[i] != null) models[i].m_ItemIndex = i;
                }
                menu.Refresh();
                Log.Debug($"Pausenmenü: Multiplayer-Eintrag direkt eingefügt (Position {(quit >= 0 ? quit : models.Count - 1)} von {models.Count})");
            }
            catch (Exception ex)
            {
                Log.Error("Pausenmenü: Multiplayer-Eintrag konnte nicht verbunden werden", ex);
            }
        }

        private static void OnEntryClick()
        {
            if (Time.unscaledTime < _ignoreClicksUntil) return;
            Log.Info("Pausenmenü: Multiplayer gewählt");
            _pending = Open;
        }

        // ---- Untermenü ----

        private static void Open()
        {
            if (_panel == null || _panel.m_BasicMenu == null) return;
            _gameBack = _panel.m_BasicMenu.m_OnClickBackAction;
            _open = true;
            Build(0);
            Log.Info("Pausenmenü: Multiplayer-Untermenü geöffnet");
        }

        /// <summary>Jeden Frame aus OnUpdate: verzögerte Klicks ausführen, Status aktualisieren.</summary>
        public static void Update(float now)
        {
            try
            {
                if (_pending != null)
                {
                    Action run = _pending;
                    _pending = null;
                    run();
                }
                if (!_open) return;
                if (_panel == null || _panel.m_BasicMenu == null || !_panel.gameObject.activeInHierarchy)
                {
                    // Pausenmenü wurde anders geschlossen (z. B. vom Spiel): beim nächsten Öffnen normal aufbauen
                    Panel_PauseMenu panel = _panel;
                    _open = false;
                    if (panel != null && panel.m_BasicMenu != null) Restore(panel);
                    return;
                }
                if (now < _nextCheck) return;
                _nextCheck = now + CheckSeconds;
                if (Signature() != _signature) Build(_panel.m_BasicMenu.GetSelectedItemIndex());
            }
            catch (Exception ex)
            {
                Log.Error("Pausenmenü: Aktualisieren fehlgeschlagen", ex);
                Close();
            }
        }

        private static void Build(int selected)
        {
            BasicMenu menu = _panel.m_BasicMenu;
            _signature = Signature();
            string status = MultiplayerMenu.StatusText();

            var entries = new List<(string Label, string Description, Action Click)>();
            if (InSession)
                entries.Add(("Verlassen", "Die Mehrspieler-Sitzung verlassen. Du spielst danach allein weiter.\n\n" + status, LeaveSession));
            entries.Add(("Zurück", status, Close));

            menu.Reset();
            _actions.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var action = DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(() => SafeClick(e.Label, e.Click)));
                _actions.Add(action);
                menu.AddItem("tldmp_pause_" + i, 1100 + i, i, e.Label, e.Description, string.Empty, action,
                    menu.m_ButtonTextColor_Normal, menu.m_ButtonTextColor_Hover);
            }
            _back ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(() => SafeClick("Zurück (Esc)", Close)));
            menu.SetBackAction(_back);
            menu.Refresh();
            menu.SetItemSelected(Math.Max(0, Math.Min(selected, entries.Count - 1)));
            _ignoreClicksUntil = Time.unscaledTime + Config.MenuClickGuardSeconds;
            Log.Debug($"Pausenmenü: Multiplayer-Untermenü aufgebaut ({entries.Count} Einträge, Status: {NetworkSession.State})");
        }

        private static string Signature()
        {
            var sb = new StringBuilder();
            sb.Append(NetworkSession.State).Append('|').Append(NetworkSession.LastMessage);
            foreach (NetworkSession.PlayerInfo p in NetworkSession.GetPlayers())
                sb.Append('|').Append(p.SteamId).Append(p.Connected);
            return sb.ToString();
        }

        private static void SafeClick(string label, Action action)
        {
            if (Time.unscaledTime < _ignoreClicksUntil)
            {
                Log.Debug($"Pausenmenü: „{label}“ ignoriert (Menü wurde gerade umgebaut)");
                return;
            }
            Log.Debug($"Pausenmenü: „{label}“ gewählt");
            _pending = action;
        }

        private static void LeaveSession()
        {
            Log.Info("Pausenmenü: Sitzung verlassen");
            NetworkSession.Leave();
            Close();
        }

        private static void Close()
        {
            Panel_PauseMenu panel = _panel;
            _open = false;
            _pending = null;
            if (panel == null || panel.m_BasicMenu == null) return;
            Restore(panel);
        }

        /// <summary>Normales Pausenmenü wieder aufbauen (der Patch fügt den Eintrag dabei erneut ein).</summary>
        private static void Restore(Panel_PauseMenu panel)
        {
            try
            {
                BasicMenu menu = panel.m_BasicMenu;
                menu.Reset();
                panel.ConfigureMenu();
                if (_gameBack != null) menu.SetBackAction(_gameBack);
                menu.Refresh();
                _actions.Clear();
                _ignoreClicksUntil = Time.unscaledTime + Config.MenuClickGuardSeconds;
                Log.Debug($"Pausenmenü wiederhergestellt ({menu.GetItemCount()} Einträge, sichtbar {menu.IsEnabled()})");
            }
            catch (Exception ex)
            {
                Log.Error("Pausenmenü: Wiederherstellen fehlgeschlagen", ex);
            }
        }
    }
}
