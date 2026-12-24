// Public compatibility aliases for existing scripts. Change string values in
// Common/MatchmakingStrings.cs; tune timeouts and numeric settings here.
public static class MatchmakingConfig
{
    public const string ApiBaseUrl = MatchmakingStrings.Config.ApiBaseUrl;
    public const string CognitoRegion = MatchmakingStrings.Config.CognitoRegion;
    public const string CognitoClientId = MatchmakingStrings.Config.CognitoClientId;
    public const string CloudFrontDomain = MatchmakingStrings.Config.CloudFrontDomain;
    public const string GameWebSocketPath = MatchmakingStrings.Config.GameWebSocketPath;

    public const float PollIntervalSec = 1.5f;
    public const float FindMatchTimeoutSec = 180f;
    public const float HeartbeatIntervalSec = 10f;
    public const float NoShowTimeoutSec = 30f;
    public const int RequestTimeoutSec = 10;
    public const int MaxConsecutiveNetworkErrors = 5;
    public const int MaxResultAttempts = 3;
    public const float RegisterRetrySec = 5f;
    public const float ResultRetrySec = 2f;
    public const float RefreshWaitSec = 5f;
    public const int MetadataTimeoutSec = 2;
    public const int PlayerCount = 2;
    public const ushort DefaultServerPort = 7777;
    public const ushort CloudFrontPort = 443;
    public const int MaxPacketQueueSize = 1024;
}
