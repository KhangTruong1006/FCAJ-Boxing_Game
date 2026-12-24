// All matchmaking-specific text, AWS addresses, protocol strings and UI labels.
// NEVER put the server key in this file (or any Unity asset).
public static class MatchmakingStrings
{
    public static class Config
    {
        public const string ApiBaseUrl = "https://0qqxa72gw0.execute-api.ap-southeast-1.amazonaws.com";
        public const string CognitoRegion = "ap-southeast-1";
        public const string CognitoClientId = "jfv9mhpatlq22t7irt7j78su6";
        public const string CloudFrontDomain = "d2t9n26dud37kh.cloudfront.net";
        public const string GameWebSocketPath = "/ws";
        public const string LocalAddress = "127.0.0.1";
        public const string ListenAddress = "0.0.0.0";
        public const string HttpsPrefix = "https://";
        public const string VirtualPlayerPath = "/Library/VP/";
    }

    public static class Api
    {
        public const string MatchRoute = "/match";
        public const string ServerRoute = "/server/";
        public const string Register = "register";
        public const string Heartbeat = "heartbeat";
        public const string Result = "result";

        public const string Get = "GET";
        public const string Post = "POST";
        public const string Delete = "DELETE";
        public const string Put = "PUT";
        public const string ContentType = "Content-Type";
        public const string JsonContentType = "application/json";
        public const string Authorization = "Authorization";
        public const string Bearer = "Bearer ";
        public const string ServerKeyHeader = "x-server-key";
        public const string EmptyObject = "{}";
        public const string Matched = "MATCHED";
        public const string Waiting = "WAITING";
        public const string NoResponse = "no response";

        public static string Http(long code, string detail = null) =>
            $"HTTP {code}" + (string.IsNullOrEmpty(detail) ? string.Empty : $" {detail}");
    }

    public static class Json
    {
        public const string ServerId = "serverId";
        public const string Ip = "ip";
        public const string Port = "port";
        public const string Host = "host";
        public const string BuildVersion = "buildVersion";
        public const string MatchId = "matchId";
        public const string Winner = "winner";
        public const string Reason = "reason";
        public const string DurationSec = "durationSec";
        public const string Health = "health";
        public const string P1 = "p1";
        public const string P2 = "p2";
        public const string Null = "null";
        public const string NumberFormat = "0.##";
        public const string UnicodeEscape = "\\u";
        public const string HexFormat = "x4";
    }

    public static class Auth
    {
        public const string BrowserLibrary = "__Internal";
        public const string InvalidSession = "Invalid authentication session.";
        public const string MissingIdentity = "Player identity not found.";
        public const string UnexpectedIdentity = "Unexpected player identity.";
        public const string SessionReceived = "Browser authentication session received.";
        public const string SignInRequired = "You must sign in before joining a match.";
        public const string Expired = "Session expired. Please sign in again.";
        public static string JwtError(string error) => $"[Matchmaking] Cannot read sub from token: {error}";
        public static string SignedIn(string username) => $"Signed in as {username}";
    }

    public static class Menu
    {
        public const string JoinButton = "Join_Btn";
        public const string LogoutButton = "Logout_Btn";
        public const string CancelButton = "Cancel_Btn";
        public const string SearchTimeText = "SearchTime_Text";
        public const string SignInToPlay = "Sign in to play";
        public const string FindingMatch = "Finding a match...";
        public const string Cancelling = "Cancelling...";
        public const string Cancelled = "Search cancelled";
        public const string Timeout = "No opponent found. Try again.";
        public const string InMatch = "In match";
        public const string MatchFinished = "Match finished";
        public const string InvalidMatch = "Invalid match connection information.";

        public static string SearchTime(int seconds) => $"{FindingMatch} {seconds}s";
        public static string CannotStart(string detail) => $"Cannot start search ({detail})";
        public static string NetworkProblem(string detail) => $"Network problem ({detail})";
        public static string SearchStopped(string detail) => $"Search stopped ({detail})";
        public static string CancelFailed(string detail) => $"Could not confirm cancellation ({detail}). Try again.";
        public static string Connecting(string ip, int port) => $"Match found! Connecting to {ip}:{port}...";
        public static string CouldNotJoin(string reason = null) =>
            "Could not join the match" + (string.IsNullOrEmpty(reason) ? string.Empty : $": {reason}");
        public static string OpponentLeftResult(int winnerSlot)
        {
            return $"Player {winnerSlot + 1} Won\nOpponent disconnected.";
        }
    }

    public static class Server
    {
        public const string ServerIdArg = "-serverId";
        public const string PublicIpArg = "-publicIp";
        public const string PublicHostArg = "-publicHost";
        public const string ServerKeyArg = "-serverKey";
        public const string PortArg = "-port";
        public const string CloudFrontArg = "-viaCloudFront";
        public const string KeyEnvironmentVariable = "MM_SERVER_KEY";
        public const string KeyFileName = ".mm-server-key";

        public const string MetadataTokenUrl = "http://169.254.169.254/latest/api/token";
        public const string MetadataBaseUrl = "http://169.254.169.254/latest/meta-data/";
        public const string MetadataTtlHeader = "X-aws-ec2-metadata-token-ttl-seconds";
        public const string MetadataTtl = "21600";
        public const string MetadataTokenHeader = "X-aws-ec2-metadata-token";
        public const string InstanceId = "instance-id";
        public const string PublicIpv4 = "public-ipv4";
        public const string PublicHostname = "public-hostname";

        public const string NoShow = "NO_SHOW";
        public const string NoShowMessage = "Match cancelled: opponent did not join.";
        public const string Cancelled = "Match was cancelled.";
        public const string MissingKey = "[ServerAgent] No server key (-serverKey / MM_SERVER_KEY / ~/.mm-server-key). Matchmaking is OFF.";
        public const string Registered = "[ServerAgent] Registered → FREE";
        public const string RegisterAgain = "[ServerAgent] Heartbeat 410 → register again";

        public const string OpponentLeft = "OPPONENT_LEFT";

        public static string Identity(string id, string ip, string host, ushort port) =>
            $"[ServerAgent] serverId={id} publicIp={ip} publicHost={host ?? "-"} port={port}";
        public static string DefaultId(string machineName, ushort port) => $"{machineName}-{port}";
        public static string RegisterFailed(long code, string text, string error) =>
            $"[ServerAgent] Register failed: HTTP {code} {text} {error}";
        public static string HeartbeatFailed(long code, string error) =>
            $"[ServerAgent] Heartbeat failed: HTTP {code} {error}";
        public static string NewMatch(string id, string[] players) =>
            $"[ServerAgent] New match {id}: players={string.Join(", ", players ?? System.Array.Empty<string>())}";
        public static string MatchUnassigned(string id) => $"[ServerAgent] Match {id} no longer assigned";
        public static string NoShowLog(string id) => $"[ServerAgent] NO_SHOW for {id}";
        public static string ResultSent(string id, long code, string text) =>
            $"[ServerAgent] Result for {id}: HTTP {code} {text}";
        public static string ResultRetry(int attempt, long code, string error) =>
            $"[ServerAgent] Result attempt {attempt} failed: HTTP {code} {error}";
        public static string ResultFailed(string id) =>
            $"[ServerAgent] Could not send result for {id}. The match stays ASSIGNED.";
    }

    public static class Network
    {
        public const string SceneHeader = "Scene Name";
        public const string MainScene = "Mainscreen";
        public const string MatchScene = "Matching";
        public const string ServerHeader = "Server Configuration";
        public const string DirectTooltip = "Used only for direct connection testing.";
        public const string TestingHeader = "Testing";
        public const string CloudFrontTooltip = "Force encrypted CloudFront WebSocket connections in the Editor.";
        public const string ServerNotReady = "Server is not ready for authenticated matches.";
        public const string InvalidTicket = "You are not in this match.";
        public const string MatchUnavailable = "Match is full or unavailable.";
        public const string StartFailed = "Failed to start client";

        public static string ServerStarted(ushort port) => $"Server started successfully on port {port}.";
        public static string CloudFrontPath(string host, ushort port) => $"{Config.GameWebSocketPath}/{host}/{port}";
        public static string JoiningCloudFront(string path) => $"Joining via CloudFront: wss://{Config.CloudFrontDomain}{path}";
        public static string JoiningDirectly(string ip, ushort port) => $"Joining directly: ws://{ip}:{port}{Config.GameWebSocketPath}";
        public static string Disconnected(ulong clientId) => $"Client {clientId} disconnected.";
        public static string Rejected(ulong clientId) => $"Client {clientId} rejected: wrong player or match token.";
        public static string SlotAssigned(ulong clientId, int slot) => $"Client {clientId} assigned slot {slot}";
    }
}
