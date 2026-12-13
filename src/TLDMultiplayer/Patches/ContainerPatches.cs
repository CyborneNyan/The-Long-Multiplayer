using HarmonyLib;
using TLDMultiplayer.Sync;
using Container = Il2Cpp.Container;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.2: Durchsuchen eines Containers abgreifen. Die Logik liegt in Sync\ContainerSync.cs.
    /// </summary>
    [HarmonyPatch(typeof(Container), nameof(Container.MarkAsInspected))]
    internal static class ContainerMarkAsInspectedPatch
    {
        private static void Postfix(Container __instance)
        {
            ContainerSync.OnLocalSearched(__instance);
        }
    }
}
