using System;
using Il2CppInterop.Runtime;
using TLDMultiplayer.Core;
using MainMenuItem = Il2Cpp.Panel_MainMenu.MainMenuItem;
using MainMenuItemType = Il2Cpp.Panel_MainMenu.MainMenuItem.MainMenuItemType;
using Panel_MainMenu = Il2Cpp.Panel_MainMenu;

namespace TLDMultiplayer.UI
{
    /// <summary>
    /// Roadmap 1.6: Eintrag „Multiplayer“ im Hauptmenü, öffnet das Multiplayer-Untermenü (1.8, UI\MultiplayerMenu.cs).
    /// Das Spiel baut das Hauptmenü in Panel_MainMenu.ConfigureMenu aus der Liste m_MenuItems; jeder Eintrag hat einen
    /// MainMenuItemType. Die Mod fügt vor „Beenden“ einen Eintrag mit eigenem Typ-Wert ein und setzt nach dem Aufbau
    /// im BasicMenu-Eintrag (BasicMenuItemModel) Klick-Aktion und Beschreibung. Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class MainMenuEntry
    {
        // Eigener Wert außerhalb der Spiel-Werte (Sandbox … Debug)
        private const MainMenuItemType MultiplayerType = (MainMenuItemType)100;
        private const string Label = "Multiplayer";
        private const string Description = "Zusammen mit Steam-Freunden spielen: hosten oder beitreten.";

        private static Il2CppSystem.Action _action;
        private static Panel_MainMenu _panel;
        private static bool _loggedAdded;

        internal static void BeforeConfigure(Panel_MainMenu panel)
        {
            try
            {
                var items = panel?.m_MenuItems;
                if (items == null) return;
                int quit = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] == null) continue;
                    if (items[i].m_Type == MultiplayerType) return; // schon drin
                    if (items[i].m_Type == MainMenuItemType.Quit) quit = i;
                }
                var entry = new MainMenuItem { m_Type = MultiplayerType, m_LabelLocalizationId = Label };
                if (quit >= 0) items.Insert(quit, entry);
                else items.Add(entry);
                if (!_loggedAdded)
                {
                    _loggedAdded = true;
                    Log.Info($"Hauptmenü: Eintrag „{Label}“ eingefügt (Position {(quit >= 0 ? quit : items.Count - 1)} von {items.Count})");
                }
            }
            catch (Exception ex)
            {
                Log.Error("Hauptmenü: Multiplayer-Eintrag konnte nicht eingefügt werden", ex);
            }
        }

        /// <summary>
        /// Nach dem Aufbau: Aktion und Beschreibung des Menüpunkts direkt setzen. Der Weg über GetActionFromType
        /// griff im Test 2026-12-13 nicht (Klick ohne Wirkung), die Beschreibung zeigte „GAMEPLAY_Description100“.
        /// </summary>
        internal static void AfterConfigure(Panel_MainMenu panel)
        {
            try
            {
                _panel = panel;
                var models = panel?.m_BasicMenu?.m_ItemModelList;
                if (models == null) return;
                foreach (var model in models)
                {
                    if (model == null || (model.m_Value != (int)MultiplayerType && model.m_LabelText != Label)) continue;
                    _action ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnClick));
                    model.m_Action = _action;
                    model.m_DescriptionText = Description;
                    Log.Debug($"Hauptmenü: Multiplayer-Eintrag verbunden (Id '{model.m_Id}', Index {model.m_ItemIndex}, Label '{model.m_LabelText}')");
                    return;
                }
                Log.Warning("Hauptmenü: Multiplayer-Eintrag nach dem Aufbau nicht gefunden");
                foreach (var model in models)
                    if (model != null) Log.Debug($"Hauptmenü: Eintrag Id '{model.m_Id}', Wert {model.m_Value}, Label '{model.m_LabelText}'");
            }
            catch (Exception ex)
            {
                Log.Error("Hauptmenü: Multiplayer-Eintrag konnte nicht verbunden werden", ex);
            }
        }

        private static void OnClick()
        {
            Log.Info("Hauptmenü: Multiplayer gewählt");
            MultiplayerMenu.Open(_panel);
        }
    }
}
