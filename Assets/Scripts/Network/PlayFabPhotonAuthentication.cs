using System;
using System.Threading.Tasks;
using Fusion.Photon.Realtime;
using Photon.Realtime;
using PlayFab;
using PlayFab.ClientModels;

// Request a fresh token per connection; never persist the token on the device.
public static class PlayFabPhotonAuthentication
{
    public static async Task<AuthenticationValues> RequestAsync()
    {
        var completion = new TaskCompletionSource<AuthenticationValues>();
        string playerId = PlayFabSettings.staticPlayer.PlayFabId;
        string applicationId = PhotonAppSettings.Global != null ? PhotonAppSettings.Global.AppSettings.AppIdFusion : null;
        if (!PlayFabClientAPI.IsClientLoggedIn() || string.IsNullOrEmpty(playerId) || string.IsNullOrEmpty(applicationId))
        {
            completion.SetException(new InvalidOperationException("Sign in and configure the Photon application before connecting."));
            return await completion.Task;
        }

        PlayFabClientAPI.GetPhotonAuthenticationToken(new GetPhotonAuthenticationTokenRequest { PhotonApplicationId = applicationId }, result =>
        {
            if (string.IsNullOrEmpty(result.PhotonCustomAuthenticationToken) || !PlayFabClientAPI.IsClientLoggedIn() || PlayFabSettings.staticPlayer.PlayFabId != playerId)
            {
                completion.TrySetException(new InvalidOperationException("The Photon sign-in could not be verified. Please sign in again."));
                return;
            }
            var auth = new AuthenticationValues { AuthType = CustomAuthenticationType.Custom };
            auth.AddAuthParameter("username", playerId);
            auth.AddAuthParameter("token", result.PhotonCustomAuthenticationToken);
            completion.TrySetResult(auth);
        }, error => completion.TrySetException(new InvalidOperationException("Could not authenticate with the match service (" + error.Error + ").")));
        if (await Task.WhenAny(completion.Task, Task.Delay(15000)) != completion.Task)
        {
            // Complete the abandoned task so late callbacks cannot leave an unobserved fault.
            completion.TrySetResult(null);
            throw new TimeoutException("Multiplayer sign-in timed out. Check your internet connection and try again.");
        }
        return await completion.Task;
    }
}
