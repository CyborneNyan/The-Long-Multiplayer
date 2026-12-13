using HarmonyLib;
using TLDMultiplayer.Network;

namespace TLDMultiplayer.Patches
{
    // Beim Minimieren kann schon der nächste Frame ausbleiben, deshalb den Fokusstatus sofort melden.
    // Während einer Sitzung darf das Spiel beim Fokusverlust nicht anhalten (Ansatz wie SkyCoop):
    // GameManager.OnApplicationFocus und PauseWhenFocusLost werden dann übersprungen.
    [HarmonyPatch(typeof(Il2Cpp.GameManager), nameof(Il2Cpp.GameManager.OnApplicationFocus))]
    internal static class FocusPatch
    {
        private static bool Prefix(bool focusStatus)
        {
            PeerConnections.ReportFocus(focusStatus);
            return !NetworkSession.KeepRunningWhenUnfocused;
        }
    }

    [HarmonyPatch(typeof(Il2Cpp.GameManager), nameof(Il2Cpp.GameManager.PauseWhenFocusLost))]
    internal static class PauseWhenFocusLostPatch
    {
        private static bool Prefix(bool focusLost) => !(focusLost && NetworkSession.KeepRunningWhenUnfocused);
    }
}
