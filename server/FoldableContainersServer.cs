using System.Text.Json.Serialization;
using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.DI.Routing;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Request;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Inventory;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace MITMergeServer;

public record FoldContainerRequestData : BaseInteractionRequestData
{
    [JsonPropertyName("item")]
    public string Item { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public bool Value { get; set; }
}

internal static class FoldableContainerServerState
{
    internal static ItemHelper? ItemHelper;
    internal static TemplateTable? TemplateTable;
    private static bool _patched;

    internal static void EnsurePatched()
    {
        if (_patched) return;
        _patched = true;

        var harmony = new Harmony("com.spt.fastmenu.foldablecontainers.server");

        var itemHelperMethod = AccessTools.Method(
            typeof(ItemHelper),
            nameof(ItemHelper.GetItemSize),
            [typeof(ICollection<Item>), typeof(MongoId)]);
        if (itemHelperMethod != null)
        {
            harmony.Patch(itemHelperMethod, postfix: new HarmonyMethod(typeof(FoldableContainerServerState), nameof(ItemHelperGetItemSizePostfix)));
        }

        var invHelperMethod = AccessTools.Method(
            typeof(InventoryHelper),
            nameof(InventoryHelper.GetItemSize),
            [typeof(MongoId), typeof(MongoId), typeof(IEnumerable<Item>)]);
        if (invHelperMethod != null)
        {
            harmony.Patch(invHelperMethod, postfix: new HarmonyMethod(typeof(FoldableContainerServerState), nameof(InventoryHelperGetItemSizePostfix)));
        }
    }

    internal static bool IsCollapsible(MongoId tplId)
    {
        var ih = ItemHelper;
        if (ih == null) return false;
        return ih.IsOfBaseclass(tplId, BaseClasses.BACKPACK) || ih.IsOfBaseclass(tplId, BaseClasses.VEST);
    }

    private static bool TryGetFoldedSize(Item? item, out int width)
    {
        width = 0;
        if (item?.Upd?.Foldable?.Folded != true) return false;
        if (!IsCollapsible(item.Template)) return false;
        var tt = TemplateTable;
        if (tt == null || !tt.Items.TryGetValue(item.Template, out var tpl) || tpl.Properties == null) return false;
        int w = tpl.Properties.Width ?? 0;
        int h = tpl.Properties.Height ?? 0;
        if (w <= 0 || h <= 1) return false;
        width = w;
        return true;
    }

    private static void ItemHelperGetItemSizePostfix(ICollection<Item> items, MongoId rootItemId, ref ItemSize __result)
    {
        try
        {
            var item = items?.FirstOrDefault(i => i.Id == rootItemId);
            if (TryGetFoldedSize(item, out int width))
            {
                __result = new ItemSize { Width = width, Height = 1 };
            }
        }
        catch { }
    }

    private static void InventoryHelperGetItemSizePostfix(MongoId itemTpl, MongoId itemId, IEnumerable<Item> inventoryItems, ref (int, int) __result)
    {
        try
        {
            var item = inventoryItems?.FirstOrDefault(i => i.Id == itemId);
            if (TryGetFoldedSize(item, out int width))
            {
                __result = (width, 1);
            }
        }
        catch { }
    }
}

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad)]
public sealed class FoldableServerPatchLoader(ItemHelper itemHelper, TemplateTable templateTable) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        FoldableContainerServerState.ItemHelper = itemHelper;
        FoldableContainerServerState.TemplateTable = templateTable;
        FoldableContainerServerState.EnsurePatched();
        return Task.CompletedTask;
    }
}

[Injectable(InjectionType.Transient, TypePriority = 400002)]
public sealed class FoldContainerItemEventRouter(
    TemplateTable templateTable,
    ItemHelper itemHelper,
    HttpResponseUtil httpResponseUtil) : ItemEventRouter(
    [
        new ItemRouteAction<FoldContainerRequestData>(
            "FoldContainer",
            (_, pmcData, body, sessionId, output, _) =>
                HandleFold(pmcData, body, sessionId, output, templateTable, itemHelper, httpResponseUtil))
    ])
{
    private static ValueTask<ItemEventRouterResponse> HandleFold(
        PmcData pmcData,
        FoldContainerRequestData body,
        MongoId sessionId,
        ItemEventRouterResponse output,
        TemplateTable templateTable,
        ItemHelper itemHelper,
        HttpResponseUtil httpResponseUtil)
    {
        if (pmcData.Inventory?.Items == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Inventory is missing."));

        if (string.IsNullOrWhiteSpace(body.Item))
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Invalid item ID."));

        var item = pmcData.Inventory.Items.FirstOrDefault(i =>
            string.Equals(i.Id.ToString(), body.Item, StringComparison.OrdinalIgnoreCase));
        if (item == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Item not found in profile."));

        bool isCollapsible = itemHelper.IsOfBaseclass(item.Template, BaseClasses.BACKPACK) ||
                             itemHelper.IsOfBaseclass(item.Template, BaseClasses.VEST);
        if (!isCollapsible)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Item is not a backpack or vest."));

        if (!templateTable.Items.TryGetValue(item.Template, out var tpl) || tpl.Properties == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Template not found."));

        int width = tpl.Properties.Width ?? 0;
        int height = tpl.Properties.Height ?? 0;
        if (width <= 0 || height <= 1)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Item cannot be folded."));

        if (body.Value)
        {
            // Strict check: NO child items in any grid or slot (plates, soft inserts, loot)
            bool hasChildren = pmcData.Inventory.Items.Any(i =>
                string.Equals(i.ParentId, item.Id.ToString(), StringComparison.OrdinalIgnoreCase));
            if (hasChildren)
                return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Невозможно сложить: внутри есть предметы или бронеплиты"));
        }

        item.Upd ??= new Upd();
        item.Upd.Foldable = new UpdFoldable { Folded = body.Value };

        var profileChange = output.ProfileChanges?[sessionId];
        if (profileChange?.Items?.ChangedItems == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Profile changes container is missing."));

        profileChange.Items.ChangedItems.Add(item);
        return ValueTask.FromResult(output);
    }
}
