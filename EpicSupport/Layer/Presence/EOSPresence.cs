using Epic.OnlineServices;
using Epic.OnlineServices.Presence;
using Epic.OnlineServices.UI;
using LabFusion.Network;

namespace MarrowFusion.Epic;

internal class EOSPresence : EOSInterface
{
    internal EOSRuntime Runtime;
    internal PresenceInterface PresenceInterface;
    internal EpicAccountId LocalAccountId;

    private ulong joinAcceptedId = Common.INVALID_NOTIFICATIONID;

    internal EOSPresence(EOSRuntime eosRuntime, PresenceInterface presenceInterface, EpicAccountId localAccountId)
    {
        Runtime = eosRuntime;
        PresenceInterface = presenceInterface;
        LocalAccountId = localAccountId;
    }

    internal override Task<bool> InitializeAsync()
    {
        LobbyInfoManager.OnLobbyInfoChanged += UpdatePresence;
        
        var options = new AddNotifyJoinGameAcceptedOptions();
        
        joinAcceptedId = PresenceInterface.AddNotifyJoinGameAccepted(ref options, null, OnJoinGameAccepted);

        return Task.FromResult(true);
    }
    
    internal override void Shutdown()
    {
        LobbyInfoManager.OnLobbyInfoChanged -= UpdatePresence;

        if (joinAcceptedId != Common.INVALID_NOTIFICATIONID)
        {
            PresenceInterface.RemoveNotifyJoinGameAccepted(joinAcceptedId);
            joinAcceptedId = Common.INVALID_NOTIFICATIONID;
        }
    }
    
    private void UpdatePresence()
    {
        string text = string.Empty;
        string joinInfo = "00000000";

        if (NetworkManager.HasServer)
        {
            var info = LobbyInfoManager.LobbyInfo;

            text = $"{info.LevelTitle} ({info.PlayerCount}/{info.MaxPlayers})";
            if (text.Length > PresenceInterface.RICH_TEXT_MAX_VALUE_LENGTH)
                text = $"{info.PlayerCount}/{info.MaxPlayers}";
            
            if (info.Privacy == ServerPrivacy.PUBLIC)
                joinInfo = info.LobbyCode;
        }

        SetPresence(text, joinInfo);
    }
    
    private void SetPresence(string text, string joinInfo)
    {
        var createOptions = new CreatePresenceModificationOptions
        {
            LocalUserId = LocalAccountId
        };

        var result = PresenceInterface.CreatePresenceModification(ref createOptions, out var modification);
        if (result != Result.Success || modification == null)
        {
            EpicModule.Logger.Error($"Failed to create presence modification: {result}");
            return;
        }

        var statusOptions = new PresenceModificationSetStatusOptions
        {
            Status = Status.Online 
        };
        
        modification.SetStatus(ref statusOptions);

        var textOptions = new PresenceModificationSetRawRichTextOptions
        {
            RichText = text ?? string.Empty
        };

        modification.SetRawRichText(ref textOptions);

        if (!string.IsNullOrWhiteSpace(joinInfo))
        {
            var joinOptions = new PresenceModificationSetJoinInfoOptions
            {
                JoinInfo = joinInfo
            };
        
            modification.SetJoinInfo(ref joinOptions);
        }

        var setOptions = new SetPresenceOptions
        {
            LocalUserId = LocalAccountId,
            PresenceModificationHandle = modification
        };

        // if it fails, oh well
        PresenceInterface.SetPresence(ref setOptions, null, (ref SetPresenceCallbackInfo data) => { });
        
        modification.Release();
    }

    private void OnJoinGameAccepted(ref JoinGameAcceptedCallbackInfo data)
    {
        string code = data.JoinInfo;
        bool valid = !string.IsNullOrWhiteSpace(code);
        
        var ackOptions = new AcknowledgeEventIdOptions
        {
            UiEventId = data.UiEventId,
            Result = valid ? Result.Success : Result.NotFound
        };
        Runtime.Platform.PlatformInterface.GetUIInterface().AcknowledgeEventId(ref ackOptions);

        if (valid)
            ClientManager.ConnectToServerByCode(code);
    }
}