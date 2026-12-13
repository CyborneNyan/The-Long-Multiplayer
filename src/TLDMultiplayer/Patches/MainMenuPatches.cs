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
        private static void Prefix(Panel_MainMenu __instance) => MainMenuEntry.BeforeConfigure(__instance);
    }

    [HarmonyPatch(typeof(Panel_MainMenu), nameof(Panel_MainMenu.GetActionFromType))]
    internal static class MainMenuActionPatch
    {
        private static void Postfix(Panel_MainMenu.MainMenuItem.MainMenuItemType type, ref Il2CppSystem.Action __result)
            => MainMenuEntry.ActionFor(type, ref __result);
    }
}
