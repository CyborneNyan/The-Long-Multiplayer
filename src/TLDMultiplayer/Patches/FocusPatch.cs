using HarmonyLib;
using TLDMultiplayer.Network;

namespace TLDMultiplayer.Patches
{
    // Beim Minimieren kann schon der nächste Frame ausbleiben.
    [HarmonyPatch(typeof(Il2Cpp.GameManager), nameof(Il2Cpp.GameManager.OnApplicationFocus))]
    internal static class FocusPatch
    {
        private static void Prefix(bool focusStatus) => PeerConnections.ReportFocus(focusStatus);
    }
}
