using HarmonyLib;
using TLDMultiplayer.Sync;
using PersistentDataPath = Il2Cpp.PersistentDataPath;
using SaveGameSlots = Il2Cpp.SaveGameSlots;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.10.1: Erkundung des Speichersystems. Die Logik liegt in Sync\SaveProbe.cs.
    /// </summary>
    [HarmonyPatch(typeof(PersistentDataPath), nameof(PersistentDataPath.Init))]
    internal static class PersistentDataPathInitPatch
    {
        private static void Postfix() => SaveProbe.AfterPathInit();
    }

    [HarmonyPatch(typeof(SaveGameSlots), nameof(SaveGameSlots.HandleOnSlotSaved))]
    internal static class SlotSavedPatch
    {
        private static void Postfix(string name, int compressedSizeBytes) => SaveProbe.OnSlotSaved(name, compressedSizeBytes);
    }
}
