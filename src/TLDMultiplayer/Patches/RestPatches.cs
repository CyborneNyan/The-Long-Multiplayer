using HarmonyLib;
using TLDMultiplayer.Core;
using TLDMultiplayer.Sync;
using Panel_Rest = Il2Cpp.Panel_Rest;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.1: Schlafen und Warten aus dem Rast-Menü abfangen. Nur abgreifen bzw. blockieren,
    /// die Abstimmung mit dem Mitspieler liegt in Sync\RestSync.cs.
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    [HarmonyPatch(typeof(Panel_Rest), nameof(Panel_Rest.DoRest))]
    internal static class PanelRestDoRestPatch
    {
        // __0 = Stunden, __1 = bis ausgeschlafen
        private static bool Prefix(int __0, bool __1)
        {
            if (RestSync.Bypass || !RestSync.ShouldCoordinate()) return true;
            if (!RestSync.GameAllowsSleep(__0))
            {
                // Spiel würde ablehnen (z. B. nicht müde genug): normal weiter, das Spiel zeigt seine Meldung
                Log.Info($"RestPatches: Schlafen {__0} h würde das Spiel ablehnen, kein Wunsch an den Mitspieler");
                return true;
            }
            Log.Debug($"RestPatches: DoRest({__0}, {__1}) angehalten");
            RestSync.RequestLocal(__0, passTimeOnly: false, wakeAtFullRest: __1);
            return false;
        }
    }

    [HarmonyPatch(typeof(Panel_Rest), nameof(Panel_Rest.DoPassTime))]
    internal static class PanelRestDoPassTimePatch
    {
        // __0 = Stunden
        private static bool Prefix(float __0)
        {
            if (RestSync.Bypass || !RestSync.ShouldCoordinate()) return true;
            Log.Debug($"RestPatches: DoPassTime({__0}) angehalten");
            RestSync.RequestLocal(__0, passTimeOnly: true, wakeAtFullRest: false);
            return false;
        }
    }

    [HarmonyPatch(typeof(Panel_Rest), nameof(Panel_Rest.OnCancel))]
    internal static class PanelRestOnCancelPatch
    {
        private static void Postfix()
        {
            if (RestSync.Bypass) return;
            RestSync.CancelLocal("Rast-Menü geschlossen");
        }
    }
}
