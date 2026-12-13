using HarmonyLib;
using TLDMultiplayer.UI;
using Panel_MainMenu = Il2Cpp.Panel_MainMenu;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 1.6: Eintrag „Multiplayer“ im Hauptmenü. Die Logik liegt in UI\MainMenuEntry.cs.
    /// </summary>
    [HarmonyPatch(typeof(Panel_MainMenu), nameof(Panel_MainMenu.ConfigureMenu))]
    internal static class MainMenuConfigurePatch
    {
        // Solange das Multiplayer-Untermenü offen ist, das Hauptmenü nicht neu aufbauen (würde es überschreiben)
        private static bool Prefix(Panel_MainMenu __instance)
        {
            if (MultiplayerMenu.IsOpen) return false;
            MainMenuEntry.BeforeConfigure(__instance);
            return true;
        }

        private static void Postfix(Panel_MainMenu __instance)
        {
            if (!MultiplayerMenu.IsOpen) MainMenuEntry.AfterConfigure(__instance);
        }
    }
}
