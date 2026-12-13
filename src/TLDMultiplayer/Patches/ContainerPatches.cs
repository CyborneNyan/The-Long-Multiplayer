using HarmonyLib;
using TLDMultiplayer.Sync;
using Container = Il2Cpp.Container;
using Panel_Container = Il2Cpp.Panel_Container;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.2: Container beim Öffnen abfangen, damit vom Mitspieler durchsuchte Container dann leer sind.
    /// Drei Stellen, damit mindestens eine greift (ein Patch auf MarkAsInspected griff im Test nicht).
    /// Die Logik liegt in Sync\ContainerSync.cs.
    /// </summary>
    [HarmonyPatch(typeof(Container), nameof(Container.BeginContainerOpen))]
    internal static class ContainerBeginOpenPatch
    {
        private static void Prefix(Container __instance) => ContainerSync.BeforeOpen(__instance, "BeginContainerOpen");
    }

    [HarmonyPatch(typeof(Container), nameof(Container.ShowContainerContents))]
    internal static class ContainerShowContentsPatch
    {
        private static void Prefix(Container __instance) => ContainerSync.BeforeOpen(__instance, "ShowContainerContents");
    }

    [HarmonyPatch(typeof(Panel_Container), nameof(Panel_Container.SetContainer))]
    internal static class PanelContainerSetContainerPatch
    {
        private static void Prefix(Container c) => ContainerSync.BeforeOpen(c, "Panel_Container.SetContainer");
    }
}
