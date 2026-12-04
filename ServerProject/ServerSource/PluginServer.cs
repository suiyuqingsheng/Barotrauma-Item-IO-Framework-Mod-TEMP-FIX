using Barotrauma;
using Barotrauma.Plugins;

namespace ItemIOFramework;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        // 注册批量与旧版单物品放入的服务端处理器。
        ConditionStorageNetworkServer.Register();

        // 客户端加入回合后补发存储组件的权威状态，中途加入才不会停在过期的数量上。
        HookService.RegisterHook<PluginClientJoinedRoundDelegate>(ConditionStorageMidRoundSync.OnClientJoinedRound);
    }
}
