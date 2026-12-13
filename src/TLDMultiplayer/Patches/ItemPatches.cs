using HarmonyLib;
using TLDMultiplayer.Sync;
using GearItem = Il2Cpp.GearItem;
using Inventory = Il2Cpp.Inventory;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.3: Aufheben und Ablegen abgreifen. Die Logik liegt in Sync\ItemSync.cs.
    /// </summary>
    [HarmonyPatch(typeof(Inventory), nameof(Inventory.AddGear))]
    internal static class InventoryAddGearPatch
    {
        // Vorher prüfen: lag der Gegenstand noch in der Welt (nicht schon im Inventar)?
        private static void Prefix(GearItem gi)
        {
            if (gi == null || gi.m_InPlayerInventory) return;
            ItemSync.OnLocalPickedUp(gi);
        }
    }

    [HarmonyPatch(typeof(GearItem), nameof(GearItem.Drop))]
    internal static class GearItemDropPatch
    {
        private static void Postfix(GearItem __result)
        {
            ItemSync.OnLocalDropped(__result);
        }
    }
}
