using Barotrauma;
using Barotrauma.Plugins;

namespace ItemIOFramework;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        // 注册批量放入与取出消息头，并启用槽位绘制与提示框钩子。
        GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();

        // 游戏会在绘制背包槽位和创建提示框时调用这两个钩子
        HookService.RegisterHook<PluginDrawSlotForegroundDelegate>(InventorySlotHooks.OnDrawSlotForeground);
        HookService.RegisterHook<PluginItemSlotGetTooltipDelegate>(InventorySlotHooks.OnItemSlotGetTooltip);

        // 组件停用放到整帧逻辑更新结束后，避免移除自身时跳过同一物品的后续组件
        HookService.RegisterHook<PluginOnPostUpdateDelegate>(ConditionStorage.FlushPendingDeactivations);
    }

    partial void DisposeProjectSpecific()
    {
        // 钩子本身由服务自动移除，这里清掉绘制缓存，避免静态字段继续持有游戏对象
        InventorySlotHooks.ResetCaches();
    }
}