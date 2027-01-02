using Epic.OnlineServices;
using Epic.OnlineServices.Metrics;
using LabFusion.Network;

namespace MarrowFusion.Epic;

internal class EOSMetrics : EOSInterface
{
    internal EOSRuntime Runtime;
    internal MetricsInterface MetricsInterface;
    internal EpicAccountId LocalAccountId;
    
    private string displayName;
    private bool isSessionActive;
    
    internal EOSMetrics(EOSRuntime eosRuntime, MetricsInterface metricsInterface, EpicAccountId localAccountId)
    {
        Runtime = eosRuntime;
        MetricsInterface = metricsInterface;
        LocalAccountId = localAccountId;
    }
    
    internal override async Task<bool> InitializeAsync()
    {
        displayName = await Runtime.UserInfo.GetDisplayNameAsync(LocalAccountId);

        NetworkManager.ServerEstablished += BeginSession;
        NetworkManager.ServerLost += EndSession;

        return true;
    }
    
    internal override void Shutdown()
    {
        NetworkManager.ServerEstablished -= BeginSession;
        NetworkManager.ServerLost -= EndSession;

        EndSession();
    }
    
    private void BeginSession()
    {
        if (isSessionActive)
            return;

        var options = new BeginPlayerSessionOptions
        {
            AccountId = LocalAccountId,
            DisplayName = displayName,
            ControllerType = UserControllerType.Unknown,
            ServerIp = null,
            GameSessionId = NetworkManager.ServerID.ToString()
        };

        var result = MetricsInterface.BeginPlayerSession(ref options);
        if (result != Result.Success)
        {
            EpicModule.Logger.Warn($"Failed to begin metrics session: {result}");
            return;
        }

        isSessionActive = true;
    }

    private void EndSession()
    {
        if (!isSessionActive)
            return;

        isSessionActive = false;

        var options = new EndPlayerSessionOptions
        {
            AccountId = LocalAccountId
        };

        var result = MetricsInterface.EndPlayerSession(ref options);
        if (result != Result.Success)
            EpicModule.Logger.Warn($"Failed to end metrics session: {result}");
    }
}