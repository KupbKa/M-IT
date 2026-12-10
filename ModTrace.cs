using System;
using System.IO;
using System.Linq;
using System.Text;
using EFT.InventoryLogic;
using UnityEngine;

namespace FastMenu
{
    /// <summary>
    /// Writes a detailed timestamped trace of mod actions, purchases, repairs, swaps, and runtime errors
    /// to BepInEx\M&IT_trace.log for post-mortem debugging.
    /// </summary>
    internal static class ModTrace
    {
#if !PUBLIC_RELEASE
        private static readonly object _lock = new();
        private static string? _logPath;
        private static bool _initialized;
#endif

        public static void Init()
        {
#if PUBLIC_RELEASE
            return;
#else
            if (_initialized) return;
            _initialized = true;
            try
            {
                _logPath = Path.Combine(BepInEx.Paths.BepInExRootPath, "M&IT_trace.log");
                File.WriteAllText(_logPath,
                    $"=== M&IT Trace Log started {DateTime.Now:yyyy-MM-dd HH:mm:ss} (v{FastMenuPlugin.PluginVersion}) ==={Environment.NewLine}",
                    Encoding.UTF8);
                Application.logMessageReceived += OnUnityLog;
            }
            catch { }
#endif
        }

        private static void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error) return;
            string stackTop = "";
            if (!string.IsNullOrEmpty(stackTrace))
            {
                var nl = stackTrace.IndexOf('\n');
                stackTop = " @ " + (nl >= 0 ? stackTrace.Substring(0, nl).Trim() : stackTrace.Trim());
            }
            Log($"UNITY_{type.ToString().ToUpperInvariant()}", $"{condition}{stackTop}");
        }

        public static void Log(string category, string message)
        {
#if PUBLIC_RELEASE
            return;
#else
            if (!_initialized) Init();
            if (string.IsNullOrEmpty(_logPath)) return;
            try
            {
                string line = $"[{DateTime.Now:HH:mm:ss.fff}] [{category}] {message}{Environment.NewLine}";
                lock (_lock)
                {
                    File.AppendAllText(_logPath, line, Encoding.UTF8);
                }
            }
            catch { }
#endif
        }

        public static void DumpSnapshot()
        {
            if (!_initialized) Init();
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"=== SNAPSHOT {DateTime.Now:HH:mm:ss.fff} ===");
                sb.AppendLine($"  InRaid={CustomDragState.IsActuallyInRaid}, SuppressCharRefresh={CustomDragState.SuppressCharRefresh}");
                sb.AppendLine($"  UseRepairKits={CustomDragState.UseRepairKits}, SelectedRepairerId='{CustomDragState.SelectedRepairerId ?? "null"}'");
                sb.AppendLine($"  ActiveSellTrader='{CustomDragState.ActiveSellTrader?.Id ?? "null"}', DraggedItem='{(CustomDragState.DraggedItem != null ? Loc.ItemShortName(CustomDragState.DraggedItem) : "null")}', SelectedCount={CustomDragState.SelectedItems.Count}");
                sb.AppendLine($"  DraggedTraderItem='{(CustomDragState.DraggedTraderItem != null ? Loc.ItemShortName(CustomDragState.DraggedTraderItem) : "null")}', DraggedRagfairOffer='{CustomDragState.DraggedRagfairOffer?.Id ?? "null"}'");

                var inv = CustomDragState.InvController;
                var stash = inv?.Inventory?.Stash;
                sb.AppendLine($"  EftSession={(CustomDragState.EftSession != null)}, InvController={(inv != null)}, Stash={(stash != null)}");

                if (stash != null)
                {
                    var all = stash.GetAllItems().Where(i => i != null && !ReferenceEquals(i, stash)).ToList();
                    long rub = 0, usd = 0, eur = 0, gp = 0;
                    int rubStacks = 0, deadMoney = 0;
                    var kits = new System.Collections.Generic.List<string>();

                    foreach (var it in all)
                    {
                        string tpl = it.StringTemplateId;
                        if (tpl == "5449016a4bdc2d6f028b456f")
                        {
                            rub += it.StackObjectsCount;
                            rubStacks++;
                            if (it.StackObjectsCount <= 0) deadMoney++;
                        }
                        else if (tpl == "5696686a4bdc2da3298b456a") usd += it.StackObjectsCount;
                        else if (tpl == "569668774bdc2da2298b4568") eur += it.StackObjectsCount;
                        else if (tpl == "5d235b4d86f7742e017bc88a") gp += it.StackObjectsCount;
                        else if (it is RepairKit rk)
                        {
                            float res = rk.GetItemComponent<RepairKitComponent>()?.Resource ?? 0f;
                            kits.Add($"{Loc.ItemShortName(rk)}({res:0}/{rk.MaxRepairResource}, lock={rk.PinLockState})");
                        }
                    }
                    sb.AppendLine($"  StashItems={all.Count}, RUB={rub:N0} (stacks={rubStacks}, dead={deadMoney}), USD={usd:N0}, EUR={eur:N0}, GP={gp:N0}");
                    sb.AppendLine($"  RepairKits=[{string.Join(", ", kits)}]");
                }

                var trader = CustomDragState.ActiveSellTrader;
                if (trader != null)
                {
                    var assort = trader.CurrentAssortment;
                    sb.AppendLine($"  ActiveTraderAssort={(assort != null)}, ReqCount={assort?.CurrentRequisites?.Count ?? -1}, SelectedItem='{(assort?.SelectedItem != null ? Loc.ItemShortName(assort.SelectedItem) : "null")}'");
                }

                sb.AppendLine("=== END SNAPSHOT ===");
                Log("SNAPSHOT", Environment.NewLine + sb.ToString());
                FastMenuUI.ShowBottomRightToast(Loc.T("Снимок состояния сохранён в M&IT_trace.log", "State snapshot saved to M&IT_trace.log"));
            }
            catch (Exception ex)
            {
                Log("SNAPSHOT_ERR", ex.Message);
            }
        }
    }
}
