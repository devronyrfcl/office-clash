using Fusion;
using Fusion.Sockets;

public static class NetworkFailureMessages
{
    public const string LostTitle = "Connection lost";
    public const string LostConnection = "The connection to the match was lost. Check your internet connection and try again.";
    public const string HostLeft = "The host left or closed the room. You have been returned to the lobby.";

    public static string ForShutdown(ShutdownReason reason, bool wasConnected)
    {
        switch (reason)
        {
            case ShutdownReason.HostMigration: return HostLeft;
            case ShutdownReason.GameClosed:
            case ShutdownReason.GameNotFound: return "This room has closed or is no longer available. Please join another match.";
            case ShutdownReason.GameIsFull: return "This room is full. Please join another match.";
            case ShutdownReason.InvalidAuthentication:
            case ShutdownReason.CustomAuthenticationFailed:
            case ShutdownReason.AuthenticationTicketExpired: return "Your multiplayer sign-in could not be verified. Please try again, or sign out and sign in again.";
            case ShutdownReason.MaxCcuReached: return "The multiplayer service is full right now. Please try again later.";
            case ShutdownReason.IncompatibleConfiguration: return "This room uses a different game version. Update the game and try again.";
            case ShutdownReason.ConnectionTimeout:
            case ShutdownReason.PhotonCloudTimeout:
            case ShutdownReason.OperationTimeout: return wasConnected ? LostConnection : "Connecting to the match timed out. Check your internet connection and try again.";
            case ShutdownReason.ConnectionRefused: return "The room could not accept your connection. Please join another match.";
            default: return wasConnected ? LostConnection : "Could not connect to the match. Check your internet connection and try again.";
        }
    }

    public static string ForDisconnect(NetDisconnectReason reason) =>
        reason == NetDisconnectReason.ByRemote || reason == NetDisconnectReason.Requested ? HostLeft : LostConnection;

    public static string ForConnectFailure(NetConnectFailedReason reason) => reason == NetConnectFailedReason.ServerFull
        ? "This room is full. Please join another match."
        : reason == NetConnectFailedReason.Timeout
            ? "Connecting to the match timed out. Check your internet connection and try again."
            : "Could not connect to the room. It may have closed. Please try again.";
}
