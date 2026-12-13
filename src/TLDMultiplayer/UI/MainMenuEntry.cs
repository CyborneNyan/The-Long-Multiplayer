using System;
using Il2CppInterop.Runtime;
using TLDMultiplayer.Core;
using MainMenuItem = Il2Cpp.Panel_MainMenu.MainMenuItem;
using MainMenuItemType = Il2Cpp.Panel_MainMenu.MainMenuItem.MainMenuItemType;
using Panel_MainMenu = Il2Cpp.Panel_MainMenu;

namespace TLDMultiplayer.UI
{
    /// <summary>
    /// Roadmap 1.6: Eintrag „Multiplayer“ im Hauptmenü, öffnet das Lobby-Fenster (F6 bleibt).
    /// Das Spiel baut das Hauptmenü in Panel_MainMenu.ConfigureMenu aus der Liste m_MenuItems; jeder Eintrag hat einen
    /// MainMenuItemType, GetActionFromType liefert die Klick-Aktion. Die Mod fügt vor „Beenden“ einen Eintrag mit eigenem
    /// Typ-Wert ein und liefert für diesen Wert die Aktion. Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class MainMenuEntry
    {
        // Eigener Wert außerhalb der Spiel-Werte (Sandbox … Debug)
        private const MainMenuItemType MultiplayerType = (MainMenuItemType)100;
        private const string Label = "Multiplayer";

        private static Il2CppSystem.Action _action;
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

        internal static void ActionFor(MainMenuItemType type, ref Il2CppSystem.Action result)
        {
            if (type != MultiplayerType) return;
            _action ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnClick));
            result = _action;
        }

        private static void OnClick()
        {
            Log.Info("Hauptmenü: Multiplayer gewählt");
            LobbyWindow.Open();
        }
    }
}
