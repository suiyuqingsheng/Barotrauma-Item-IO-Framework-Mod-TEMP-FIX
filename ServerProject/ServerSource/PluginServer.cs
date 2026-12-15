using Barotrauma;
using Barotrauma.Plugins;

namespace ItemIOFramework;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        // 注册批量放入与批量取出的服务端处理器。
        ConditionStorageNetworkServer.Register();

        // 组件停用放到整帧逻辑更新结束后，避免移除自身时跳过同一物品的后续组件
        HookService.RegisterHook<PluginOnPostUpdateDelegate>(ConditionStorage.FlushPendingDeactivations);
    }
}
