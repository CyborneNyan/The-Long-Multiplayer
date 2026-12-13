using HarmonyLib;
using TLDMultiplayer.Sync;
using PersistentDataPath = Il2Cpp.PersistentDataPath;
using SaveGameSlots = Il2Cpp.SaveGameSlots;
using SaveGameSystem = Il2Cpp.SaveGameSystem;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.10.1/3.10.2: Speichersystem. Die Logik liegt in Sync\SaveProbe.cs.
    /// </summary>
    [HarmonyPatch(typeof(PersistentDataPath), nameof(PersistentDataPath.Init))]
    internal static class PersistentDataPathInitPatch
    {
        private static void Postfix() => SaveProbe.AfterPathInit();
    }

    [HarmonyPatch(typeof(SaveGameSlots), nameof(SaveGameSlots.HandleOnSlotSaved))]
    internal static class SlotSavedPatch
    {
        private static void Postfix(string name, int compressedSizeBytes) => SaveProbe.OnSlotSaved("HandleOnSlotSaved", name, compressedSizeBytes);
    }

    // HandleOnSlotSaved wurde im Test vom 2026-12-13 nicht ausgelöst, darum zwei weitere Haken
    [HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.OnSaveCompleted))]
    internal static class SaveCompletedPatch
    {
        private static void Postfix(string name, int compressedSizeBytes)
        {
            SaveProbe.OnSlotSaved("OnSaveCompleted", name, compressedSizeBytes);
            MultiplayerSaves.OnSaveCompleted(name);
        }
    }

    [HarmonyPatch(typeof(SaveGameSlots), nameof(SaveGameSlots.WriteSlotToDisk), new[] { typeof(string) })]
    internal static class WriteSlotToDiskPatch
    {
        private static void Postfix(string slotName) => SaveProbe.OnSlotSaved("WriteSlotToDisk", slotName, -1);
    }

    // Abschnitte im Rohzustand abgreifen, bevor das Spiel sie verpackt
    [HarmonyPatch(typeof(SaveGameSlots), nameof(SaveGameSlots.SaveDataToSlot))]
    internal static class SaveDataToSlotPatch
    {
        private static void Prefix(string key, Il2CppSystem.Object data) => SaveProbe.OnSaveDataToSlot(key, data);
    }
}
