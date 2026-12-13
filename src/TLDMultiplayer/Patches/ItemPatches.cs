using HarmonyLib;
using TLDMultiplayer.Sync;
using GearItem = Il2Cpp.GearItem;
using Inventory = Il2Cpp.Inventory;
using PlayerManager = Il2Cpp.PlayerManager;

namespace TLDMultiplayer.Patches
{
    /// <summary>
    /// Roadmap 3.3: Aufheben und Ablegen abgreifen. Die Logik liegt in Sync\ItemSync.cs.
    /// </summary>
    [HarmonyPatch(typeof(PlayerManager), nameof(PlayerManager.ProcessPickupItemInteraction))]
    internal static class PickupInteractionPatch
    {
        private static bool Prefix(PlayerManager __instance, GearItem item, bool forceEquip, bool forceEquipImmediate, bool skipAudio)
            => ItemSync.BeforeInteraction(__instance, item, forceEquip, forceEquipImmediate, skipAudio);
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.AddGear))]
    internal static class InventoryAddGearPatch
    {
        private static bool Prefix(Inventory __instance, GearItem gi, bool enableNotificationFlag, out string __state)
        {
            if (ItemSync.BeforeAdd(__instance, gi, enableNotificationFlag, out __state)) return true;
            __state = null;
            return false;
        }

        private static void Postfix(string __state) => ItemSync.AfterAdd(__state);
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
