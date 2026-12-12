using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace ItemIOFramework;

/// <summary>
/// 服务端存储网络协议的注册与消息分发入口。
/// </summary>
/// <remarks>
/// 这里只负责把请求转给目标存储组件；请求的校验与执行在 <see cref="ConditionStorage"/> 的服务端部分实现。
/// </remarks>
internal static class ConditionStorageNetworkServer
{
    internal static void Register()
    {
        Plugin.GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();
        Plugin.GameNetwork.RegisterHandler<ConditionStorageNetworkHeader, BatchRequest>(
            ConditionStorageNetworkHeader.StoreBatch, HandleStoreBatch);
        Plugin.GameNetwork.RegisterHandler<ConditionStorageNetworkHeader, BatchRequest>(
            ConditionStorageNetworkHeader.TakeBatch, HandleTakeBatch);
    }

    /// <summary>按容器物品 ID 找到仍然存活的存储组件。</summary>
    private static ConditionStorage? FindStorage(ushort containerId)
        => Entity.FindEntityByID(containerId) is Item { Removed: false } containerItem
            ? containerItem.GetComponent<ConditionStorage>()
            : null;

    internal static void HandleStoreBatch(BatchRequest request, Client client)
    {
        if (FindStorage(request.ContainerId) is not { } storage) { return; }
        storage.ServerStoreItems(client, request.ItemIds, request.OperationId);
    }

    internal static void HandleTakeBatch(BatchRequest request, Client client)
    {
        if (FindStorage(request.ContainerId) is not { } storage) { return; }
        storage.ServerTakeItems(client, request);
    }
}
