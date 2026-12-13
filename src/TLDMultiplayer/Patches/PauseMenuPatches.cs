using HarmonyLib;
using TLDMultiplayer.UI;
using Panel_PauseMenu = Il2Cpp.Panel_PauseMenu;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 1.9: Eintrag „Multiplayer“ im Pausenmenü (nur während einer Sitzung). Die Logik liegt in UI\PauseMenuEntry.cs.
    /// </summary>
    [HarmonyPatch(typeof(Panel_PauseMenu), nameof(Panel_PauseMenu.ConfigureMenu))]
    internal static class PauseMenuConfigurePatch
    {
        // Solange das Multiplayer-Untermenü offen ist, das Pausenmenü nicht neu aufbauen (würde es überschreiben)
        private static bool Prefix(Panel_PauseMenu __instance)
        {
            if (PauseMenuEntry.IsOpen) return false;
            PauseMenuEntry.BeforeConfigure(__instance);
            return true;
        }

        private static void Postfix(Panel_PauseMenu __instance)
        {
            if (!PauseMenuEntry.IsOpen) PauseMenuEntry.AfterConfigure(__instance);
        }
    }
}
