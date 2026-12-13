using HarmonyLib;
using TLDMultiplayer.Sync;
using Lock = Il2Cpp.Lock;
using LockState = Il2Cpp.LockState;
using OpenClose = Il2Cpp.OpenClose;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.5: Öffnen/Schließen und Schloss-Änderungen abgreifen. Die Logik liegt in Sync\DoorSync.cs.
    /// Gepatcht wird die Variante mit zwei Parametern (isImmediate, fromLink); die mit einem ruft vermutlich diese auf.
    /// </summary>
    [HarmonyPatch(typeof(OpenClose), nameof(OpenClose.Open), new[] { typeof(bool), typeof(bool) })]
    internal static class OpenCloseOpenPatch
    {
        private static void Postfix(OpenClose __instance)
        {
            DoorSync.OnLocalOpenClose(__instance, open: true);
        }
    }

    [HarmonyPatch(typeof(OpenClose), nameof(OpenClose.Close), new[] { typeof(bool), typeof(bool) })]
    internal static class OpenCloseClosePatch
    {
        private static void Postfix(OpenClose __instance)
        {
            DoorSync.OnLocalOpenClose(__instance, open: false);
        }
    }

    [HarmonyPatch(typeof(Lock), nameof(Lock.SetLockState))]
    internal static class LockSetLockStatePatch
    {
        private static void Prefix(Lock __instance, out LockState __state)
        {
            __state = __instance.m_LockState;
        }

        private static void Postfix(Lock __instance, LockState __state)
        {
            if (__instance.m_LockState == __state) return; // nichts geändert
            DoorSync.OnLocalLockState(__instance, __instance.m_LockState);
        }
    }
}
