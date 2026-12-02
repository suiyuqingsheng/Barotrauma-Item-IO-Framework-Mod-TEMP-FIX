using Barotrauma;
using Barotrauma.Plugins;

namespace ItemIOFramework;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        // 注册批量与旧版单物品放入的服务端处理器。
        ConditionStorageNetworkServer.Register();
    }
}