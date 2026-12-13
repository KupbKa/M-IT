using System.Text.Json.Serialization;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI.Routing;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Request;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace MITMergeServer;

public record MergeConsumableRequestData : BaseInteractionRequestData
{
    [JsonPropertyName("sourceItem")]
    public string SourceItem { get; set; } = string.Empty;

    [JsonPropertyName("targetItem")]
    public string TargetItem { get; set; } = string.Empty;
}

internal enum MergeKind
{
    None,
    MedKit,
    FoodDrink,
    Key,
    RepairKit
}

[Injectable(InjectionType.Transient, TypePriority = 400001)]
public sealed class ConsumableMergeItemEventRouter(
    TemplateTable templateTable,
    ItemHelper itemHelper,
    InventoryHelper inventoryHelper,
    HttpResponseUtil httpResponseUtil) : ItemEventRouter(
    [
        new ItemRouteAction<MergeConsumableRequestData>(
            "MergeConsumable",
            (_, pmcData, body, sessionId, output, _) =>
                HandleMerge(pmcData, body, sessionId, output, templateTable, itemHelper, inventoryHelper, httpResponseUtil))
    ])
{
    private const double Epsilon = 0.0001;

    private static ValueTask<ItemEventRouterResponse> HandleMerge(
        PmcData pmcData,
        MergeConsumableRequestData body,
        MongoId sessionId,
        ItemEventRouterResponse output,
        TemplateTable templateTable,
        ItemHelper itemHelper,
        InventoryHelper inventoryHelper,
        HttpResponseUtil httpResponseUtil)
    {
        if (pmcData.Inventory?.Items == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Inventory is missing."));

        if (string.IsNullOrWhiteSpace(body.SourceItem) ||
            string.IsNullOrWhiteSpace(body.TargetItem) ||
            string.Equals(body.SourceItem, body.TargetItem, StringComparison.OrdinalIgnoreCase))
        {
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Invalid merge item IDs."));
        }

        var source = pmcData.Inventory.Items.FirstOrDefault(i =>
            string.Equals(i.Id.ToString(), body.SourceItem, StringComparison.OrdinalIgnoreCase));
        var target = pmcData.Inventory.Items.FirstOrDefault(i =>
            string.Equals(i.Id.ToString(), body.TargetItem, StringComparison.OrdinalIgnoreCase));
        if (source == null || target == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Merge item not found in profile."));

        if (source.Template != target.Template)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Items have different TemplateId."));

        if (!templateTable.Items.TryGetValue(target.Template, out var tpl) || tpl.Properties == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Item template not found."));

        var kind = GetMergeKind(target.Template, itemHelper, tpl.Properties, out double maxResource);
        if (kind == MergeKind.None || maxResource <= Epsilon)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Item type is not mergeable."));

        double sourceCurrent = GetRemainingResource(source, kind, maxResource);
        double targetCurrent = GetRemainingResource(target, kind, maxResource);
        if (sourceCurrent <= Epsilon || targetCurrent >= maxResource - Epsilon)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Nothing to merge."));

        double space = maxResource - targetCurrent;
        double transfer = Math.Min(sourceCurrent, space);
        double newTarget = Math.Min(maxResource, targetCurrent + transfer);
        double newSource = Math.Max(0.0, sourceCurrent - transfer);

        // Anti-abuse: mixing FIR and non-FIR clears SpawnedInSession on target and remainder
        bool resultFir = (source.Upd?.SpawnedInSession ?? false) && (target.Upd?.SpawnedInSession ?? false);

        target.Upd ??= new Upd();
        target.Upd.SpawnedInSession = resultFir;
        SetRemainingResource(target, kind, maxResource, newTarget);

        var profileChange = output.ProfileChanges?[sessionId];
        if (profileChange?.Items?.ChangedItems == null)
            return ValueTask.FromResult(httpResponseUtil.AppendErrorToOutput(output, "Profile changes container is missing."));

        profileChange.Items.ChangedItems.Add(target);

        if (newSource <= Epsilon)
        {
            inventoryHelper.RemoveItem(pmcData, source.Id, sessionId, output);
        }
        else
        {
            source.Upd ??= new Upd();
            source.Upd.SpawnedInSession = resultFir;
            SetRemainingResource(source, kind, maxResource, newSource);
            profileChange.Items.ChangedItems.Add(source);
        }

        return ValueTask.FromResult(output);
    }

    private static MergeKind GetMergeKind(MongoId tplId, ItemHelper itemHelper, TemplateItemProperties props, out double max)
    {
        max = 0;
        if (itemHelper.IsOfBaseclass(tplId, BaseClasses.MED_KIT) ||
            itemHelper.IsOfBaseclass(tplId, BaseClasses.DRUGS) ||
            itemHelper.IsOfBaseclass(tplId, BaseClasses.STIMULATOR))
        {
            max = props.MaxHpResource ?? 0;
            return max > Epsilon ? MergeKind.MedKit : MergeKind.None;
        }
        if (itemHelper.IsOfBaseclass(tplId, BaseClasses.FOOD_DRINK) ||
            itemHelper.IsOfBaseclass(tplId, BaseClasses.FOOD) ||
            itemHelper.IsOfBaseclass(tplId, BaseClasses.DRINK))
        {
            max = props.MaxResource ?? 0;
            return max > Epsilon ? MergeKind.FoodDrink : MergeKind.None;
        }
        if (itemHelper.IsOfBaseclass(tplId, BaseClasses.KEY_MECHANICAL) ||
            itemHelper.IsOfBaseclass(tplId, BaseClasses.KEYCARD))
        {
            max = props.MaximumNumberOfUsage ?? 0;
            return max > Epsilon ? MergeKind.Key : MergeKind.None;
        }
        if (itemHelper.IsOfBaseclass(tplId, BaseClasses.REPAIR_KITS))
        {
            max = props.MaxRepairResource ?? 0;
            return max > Epsilon ? MergeKind.RepairKit : MergeKind.None;
        }
        return MergeKind.None;
    }

    private static double GetRemainingResource(Item item, MergeKind kind, double max) => kind switch
    {
        MergeKind.MedKit => item.Upd?.MedKit?.HpResource ?? max,
        MergeKind.FoodDrink => item.Upd?.FoodDrink?.HpPercent ?? max,
        MergeKind.Key => Math.Max(0, max - (item.Upd?.Key?.NumberOfUsages ?? 0)),
        MergeKind.RepairKit => item.Upd?.RepairKit?.Resource ?? max,
        _ => 0
    };

    private static void SetRemainingResource(Item item, MergeKind kind, double max, double remaining)
    {
        item.Upd ??= new Upd();
        switch (kind)
        {
            case MergeKind.MedKit:
                item.Upd.MedKit ??= new UpdMedKit();
                item.Upd.MedKit.HpResource = remaining;
                break;
            case MergeKind.FoodDrink:
                item.Upd.FoodDrink ??= new UpdFoodDrink();
                item.Upd.FoodDrink.HpPercent = remaining;
                break;
            case MergeKind.Key:
                item.Upd.Key ??= new UpdKey();
                item.Upd.Key.NumberOfUsages = (int)Math.Round(Math.Max(0, max - remaining));
                break;
            case MergeKind.RepairKit:
                item.Upd.RepairKit ??= new UpdRepairKit();
                item.Upd.RepairKit.Resource = remaining;
                break;
        }
    }
}
