using Barotrauma;
using Barotrauma.Plugins;

namespace ItemIOFramework;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        ConditionStorageNetworkServer.Register();
    }
}