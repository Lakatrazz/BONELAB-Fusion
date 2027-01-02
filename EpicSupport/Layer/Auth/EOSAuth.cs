using Epic.OnlineServices;
using Epic.OnlineServices.Auth;
using LabFusion.Data;
using LabFusion.UI.Popups;
using LabFusion.Utilities;

namespace MarrowFusion.Epic;

internal class EOSAuth : EOSInterface
{
    private const AuthScopeFlags ScopeFlags = AuthScopeFlags.BasicProfile | AuthScopeFlags.FriendsList | AuthScopeFlags.Presence;
    
    internal EOSRuntime Runtime;
    internal AuthInterface AuthInterface;
    internal EpicAccountId LocalAccountId;
    
    private Notification pinNotification;
    
    internal EOSAuth(EOSRuntime eosRuntime, AuthInterface authInterface)
    {
        Runtime = eosRuntime;
        AuthInterface = authInterface;
    }

    internal override Task<bool> InitializeAsync()
    {
        return LoginAsync();
    }
    
    private async Task<bool> LoginAsync()
    {
        await CheckForDeleteAuthFile();
        
        var result = await LoginAsync(LoginCredentialType.PersistentAuth);
        
        switch (result)
        {
            case Result.Success:
                return true;
            case Result.NoConnection:
            case Result.TimedOut:
                return false;
            case Result.NotFound:
                break;
            default:
                await DeleteSavedAuthAsync();
                break;
        }
        
        var loginType = PlatformHelper.IsAndroid ? LoginCredentialType.DeviceCode : LoginCredentialType.AccountPortal;
        
        result = await LoginAsync(loginType);

        if (result == Result.Success)
            return true;

        EpicModule.Logger.Log($"{loginType} login failed with result code {result}");
        return false;
    }
    
    private Task<Result> LoginAsync(LoginCredentialType type)
    {
        var tcs = new TaskCompletionSource<Result>();
 
        var options = new LoginOptions
        {
            Credentials = new Credentials
            {
                Type = type,
                Token = null,
            },
            ScopeFlags = ScopeFlags
        };
 
        AuthInterface.Login(ref options, null, (ref LoginCallbackInfo data) =>
        {
            if (data.ResultCode == Result.AuthPinGrantCode)
            {
                if (data.PinGrantInfo.HasValue)
                    OnDeviceCodeInfoReceived(data.PinGrantInfo.Value);

                return;
            }
            
            if (!Common.IsOperationComplete(data.ResultCode))
                return;
            
            CancelPinNotification();

            if (data.ResultCode == Result.Success)
                LocalAccountId = data.LocalUserId;

            tcs.TrySetResult(data.ResultCode);
        });
 
        return tcs.Task;
    }
    
    private Task DeleteSavedAuthAsync()
    {
        var tcs = new TaskCompletionSource<bool>();
        
        var options = new DeletePersistentAuthOptions();

        AuthInterface.DeletePersistentAuth(ref options, null, (ref DeletePersistentAuthCallbackInfo data) =>
        {
            if (!Common.IsOperationComplete(data.ResultCode))
                return;

            tcs.TrySetResult(data.ResultCode == Result.Success);
        });

        return tcs.Task;
    }

    private void OnDeviceCodeInfoReceived(PinGrantInfo info)
    {
        string code = info.UserCode?.ToString();
        string url = info.VerificationURI?.ToString();
        
        EpicModule.Logger.Log($"Go to {url} and enter code {code} (expires in {info.ExpiresIn / 60} min)");
        
        CancelPinNotification();
        
        pinNotification = new Notification
        {
            Title = "Epic Games Login",
            Message = $"Go to {url} and enter code: {code}",
            Type = NotificationType.INFORMATION,
            PopupLength = info.ExpiresIn,
            ShowPopup = true,
            SaveToMenu = false,
        };
        
        Notifier.Send(pinNotification);
    }
    
    private void CancelPinNotification()
    {
        if (pinNotification == null)
            return;

        Notifier.Cancel(pinNotification);
        pinNotification = null;
    }
    
    // Used during connect login.
    internal string CopyIdToken()
    {
        if (LocalAccountId == null)
            return null;

        var options = new CopyIdTokenOptions
        {
            AccountId = LocalAccountId
        };

        if (AuthInterface.CopyIdToken(ref options, out IdToken? token) == Result.Success && token.HasValue)
            return token.Value.JsonWebToken;

        return null;
    }

    // Really dumb but I dont have a better idea atm
    private Task CheckForDeleteAuthFile()
    {
        var filePath = PersistentData.GetAbsolutePath("EOS_AUTH_DELETE");
        if (!File.Exists(filePath))
            return Task.CompletedTask;
        else
        {
            EpicModule.Logger.Log("Deleting saved auth due to EOS_AUTH_DELETE file existing");
            return DeleteSavedAuthAsync();
        }
    }
}