using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace STS2_MCP;

public static partial class McpMod
{
    private const string UnsupportedBlitzShop = "Blitz merchant choices require manual interaction.";

    private static readonly MethodInfo? LegacyGetLocalMerchantInventory =
        typeof(MerchantRoom).GetMethod("GetLocalInventory", Type.EmptyTypes);
    private static readonly MethodInfo? LegacyMerchantPurchase =
        typeof(MerchantEntry).GetMethod("OnTryPurchaseWrapper", new[] { typeof(MerchantInventory), typeof(bool) });
    private static readonly PropertyInfo? BlitzShopProperty =
        typeof(MerchantInventory).GetProperty("IsBlitzShop");
    private static readonly PropertyInfo? MerchantSynchronizerProperty =
        typeof(RunManager).GetProperty("MerchantSynchronizer");
    private static readonly MethodInfo? SynchronizedMerchantPurchase =
        MerchantSynchronizerProperty?.PropertyType.GetMethod("PurchaseLocalEntry", new[] { typeof(MerchantEntry) });

    private static MerchantInventory? GetMerchantInventory(MerchantRoom room)
    {
        // Both versions bind the same local inventory to the UI. The older
        // room also exposes it before the merchant scene has initialized.
        return NMerchantRoom.Instance?.Inventory?.Inventory
            ?? LegacyGetLocalMerchantInventory?.Invoke(room, null) as MerchantInventory;
    }

    private static bool IsBlitzShop(MerchantInventory? inventory)
    {
        return inventory != null && BlitzShopProperty?.GetValue(inventory) is true;
    }

    private static IEnumerable<MerchantEntry> GetShopEntries(MerchantInventory inventory)
    {
        // This sequence defines the public item indices. AllEntries in v0.113
        // also includes Blitz and test entries which have no regular shop item.
        foreach (var entry in inventory.CardEntries)
            yield return entry;
        foreach (var entry in inventory.RelicEntries)
            yield return entry;
        foreach (var entry in inventory.PotionEntries)
            yield return entry;
        if (inventory.CardRemovalEntry is { } removal)
            yield return removal;
    }

    private static Task<bool>? StartMerchantPurchase(MerchantInventory inventory, MerchantEntry entry)
    {
        if (MerchantSynchronizerProperty != null)
        {
            // v0.113 propagates the purchase to peers and serializes in-flight
            // purchases. The older game has neither this API nor this gate.
            var synchronizer = MerchantSynchronizerProperty.GetValue(RunManager.Instance);
            return synchronizer == null
                ? null
                : SynchronizedMerchantPurchase?.Invoke(synchronizer, new object[] { entry }) as Task<bool>;
        }

        return LegacyMerchantPurchase?.Invoke(entry, new object[] { inventory, false }) as Task<bool>;
    }

    private static Dictionary<string, object?>? TryProceedFromShop(
        NMerchantInventory? inventory, NProceedButton? proceedButton, string shopName)
    {
        if (inventory?.IsOpen == true)
        {
            var backButton = inventory.GetNodeOrNull<NBackButton>("%BackButton");
            if (!IsControlVisibleOrActionable(backButton))
                return Error($"Cannot close the {shopName} inventory right now");
            // Both versions enable Proceed via the synchronous InventoryClosed signal.
            backButton!.ForceClick();
            if (inventory.IsOpen)
                return Error($"Could not close the {shopName} inventory");
        }

        if (IsControlVisibleOrActionable(proceedButton))
        {
            proceedButton!.ForceClick();
            return new Dictionary<string, object?>
            {
                ["status"] = "ok",
                ["message"] = $"Proceeding from {shopName}"
            };
        }

        return null;
    }
}
