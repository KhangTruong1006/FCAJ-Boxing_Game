using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

// Phía GAME SERVER: register lúc bật → heartbeat mỗi 10 giây (nhận trận được giao) → gửi result khi hết trận.
// Gọi API /server/* (Lambda mm-server-api) với header x-server-key.
//
// Server key là BÍ MẬT, không ghi vào code hay scene. Thứ tự đọc:
//   1. tham số dòng lệnh  -serverKey <key>
//   2. biến môi trường    MM_SERVER_KEY
//   3. file               ~/.mm-server-key   (Windows: C:\Users\<tên>\.mm-server-key)
// Không có key → matchmaking tắt, server chạy như cũ (2 người vào trước được chơi).
//
// Tham số tuỳ chọn: -serverId <id>  -publicIp <ip>  -publicHost <dns>  (trên EC2 tự lấy từ instance metadata)
public class ServerAgent : MonoBehaviour
{
    public static ServerAgent Instance { get; private set; }

    /// Có server key và đã register ít nhất 1 lần → bật kiểm tra matchToken
    public bool IsActive { get; private set; }
    public string ServerId { get; private set; }
    public string PublicIp { get; private set; }
    /// Public DNS (vd ec2-1-2-3-4.ap-southeast-1.compute.amazonaws.com): CloudFront Function cần tên, không nhận IP
    public string PublicHost { get; private set; }
    public ushort Port { get; private set; }
    public AssignedMatch CurrentMatch { get; private set; }

    private NetworkSession session;
    private string serverKey;
    private bool registered;
    private bool heartbeatRunning;
    private float matchAssignedAt;
    private bool resultSent;

    private void Awake()
    {
        Instance = this;
        session = GetComponent<NetworkSession>();
    }

    /// NetworkSession gọi sau khi StartServer() thành công
    public void Begin(ushort port)
    {
        Port = port;
        StartCoroutine(run());
    }

    private IEnumerator run()
    {
        serverKey = readServerKey();

        if (string.IsNullOrEmpty(serverKey))
        {
            Debug.LogWarning("[ServerAgent] No server key (-serverKey / MM_SERVER_KEY / ~/.mm-server-key). Matchmaking is OFF.");
            yield break;
        }

        yield return resolveIdentity();
        Debug.Log($"[ServerAgent] serverId={ServerId} publicIp={PublicIp} publicHost={PublicHost ?? "-"} port={Port}");

        while (true)
        {
            if (!registered)
            {
                yield return register();
                if (!registered) { yield return new WaitForSecondsRealtime(5f); continue; }
            }

            yield return heartbeat();
            checkNoShow();
            yield return new WaitForSecondsRealtime(MatchmakingConfig.HeartbeatIntervalSec);
        }
    }

    // ===== Kiểm tra người vào trận =====
    /// Trả về slot (0 = P1, 1 = P2) nếu sub + matchToken khớp trận hiện tại, ngược lại -1
    public int GetSlot(string sub, string matchToken)
    {
        if (CurrentMatch == null || resultSent || string.IsNullOrEmpty(sub)) 
        { 
            return -1; 
        }

        if (CurrentMatch.matchToken != matchToken || CurrentMatch.players == null)
        {
            return -1;
        }

        return Array.IndexOf(CurrentMatch.players, sub);
    }

    /// Người chơi có thể nối vào trước khi heartbeat kịp nhận trận → hỏi lại ngay rồi mới quyết định
    public IEnumerator RefreshNow()
    {
        if (!registered || string.IsNullOrEmpty(serverKey)) 
        { 
            yield break; 
        }

        float waitStart = Time.realtimeSinceStartup;

        while (heartbeatRunning && Time.realtimeSinceStartup - waitStart < 5f)
        {
            yield return null;
        }

        yield return heartbeat();
    }

    // ===== Kết quả trận =====
    /// winnerSlot: 0, 1 hoặc -1 (hoà / không có người thắng). reason: KO, TIMEOUT, OPPONENT_LEFT, NO_SHOW
    public void ReportResult(int winnerSlot, string reason, float durationSec = 0f, float health1 = -1f, float health2 = -1f)
    {
        if (!IsActive || CurrentMatch == null || resultSent)
        {
            return;
        }

        resultSent = true;

        string winner = winnerSlot >= 0 && CurrentMatch.players != null && winnerSlot < CurrentMatch.players.Length
            ? CurrentMatch.players[winnerSlot] : null;

        string body =
            "{\"serverId\":" + MmJson.Str(ServerId) +
            ",\"matchId\":" + MmJson.Str(CurrentMatch.matchId) +
            ",\"winner\":" + MmJson.Str(winner) +
            ",\"reason\":" + MmJson.Str(reason) +
            ",\"durationSec\":" + Mathf.RoundToInt(durationSec) +
            (health1 >= 0f ? ",\"health\":{\"p1\":" + MmJson.Num(health1) + ",\"p2\":" + MmJson.Num(health2) + "}" : "") +
            "}";
        StartCoroutine(sendResult(CurrentMatch.matchId, body));
    }

    private IEnumerator sendResult(string matchId, string body)
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            ApiResult r = null;
            yield return callApi("result", body, (x) => r = x);

            // 200 = ghi xong (hoặc đã ghi trước đó) · 4xx khác 401 = gửi lại cũng vô ích
            if (r.code == 200 || (r.code >= 400 && r.code < 500 && r.code != 401))
            {
                Debug.Log($"[ServerAgent] Result for {matchId}: HTTP {r.code} {r.text}");

                if (CurrentMatch != null && CurrentMatch.matchId == matchId)
                {
                    CurrentMatch = null;
                }

                yield break;
            }

            Debug.LogWarning($"[ServerAgent] Result attempt {attempt} failed: HTTP {r.code} {r.error}");
            yield return new WaitForSecondsRealtime(2f);
        }

        Debug.LogError($"[ServerAgent] Could not send result for {matchId}. The match stays ASSIGNED.");
    }

    private void checkNoShow()
    {
        if (CurrentMatch == null || resultSent) 
        {
            return;
        }

        if (Time.realtimeSinceStartup - matchAssignedAt < MatchmakingConfig.NoShowTimeoutSec)
        {
            return;
        }

        if (session.ReservedSlotCount >= 2)
        {
            return; // cả 2 người đã vào → không phải NO_SHOW
        }   

        Debug.Log($"[ServerAgent] NO_SHOW for {CurrentMatch.matchId}");

        ReportResult(-1, "NO_SHOW");
        session.kickAll("Match cancelled: opponent did not join.");
    }

    // ===== register / heartbeat =====
    private IEnumerator register()
    {
        string body =
            "{\"serverId\":" + MmJson.Str(ServerId) +
            ",\"ip\":" + MmJson.Str(PublicIp) +
            ",\"port\":" + Port +
            ",\"host\":" + MmJson.Str(PublicHost) +
            ",\"buildVersion\":" + MmJson.Str(Application.version) + "}";

        ApiResult r = null;
        yield return callApi("register", body, (x) => r = x);

        if (r.code == 200)
        {
            registered = true;
            IsActive = true;
            CurrentMatch = null;
            resultSent = false;
            Debug.Log("[ServerAgent] Registered → FREE");
        }

        else
        {
            Debug.LogError($"[ServerAgent] Register failed: HTTP {r.code} {r.text} {r.error}");
        }
    }

    private IEnumerator heartbeat()
    {
        heartbeatRunning = true;
        ApiResult r = null;

        yield return callApi("heartbeat", "{\"serverId\":" + MmJson.Str(ServerId) + "}", (x) => r = x);
        
        heartbeatRunning = false;

        if (r.code == 410) 
        { 
            registered = false; Debug.LogWarning("[ServerAgent] Heartbeat 410 → register again");
            yield break; 
        }

        if (r.code != 200) 
        { 
            Debug.LogWarning($"[ServerAgent] Heartbeat failed: HTTP {r.code} {r.error}"); 
            yield break; 
        }

        var hb = MmJson.Parse<HeartbeatResponse>(r.text);
        AssignedMatch m = hb?.assignedMatch;
        bool hasMatch = m != null && !string.IsNullOrEmpty(m.matchId);

        if (hasMatch && (CurrentMatch == null || CurrentMatch.matchId != m.matchId))
        {
            CurrentMatch = m;
            matchAssignedAt = Time.realtimeSinceStartup;
            resultSent = false;
            Debug.Log($"[ServerAgent] New match {m.matchId}: players={string.Join(", ", m.players ?? new string[0])}");
        }

        else if (!hasMatch && CurrentMatch != null && !resultSent)
        {
            // Trận bị huỷ phía AWS (vd: ABORTED) → bỏ trận, mời người chơi ra
            Debug.LogWarning($"[ServerAgent] Match {CurrentMatch.matchId} no longer assigned");
            CurrentMatch = null;
            session.kickAll("Match was cancelled.");
        }
    }

    private class ApiResult { public long code; public string text; public string error; }

    private IEnumerator callApi(string action, string body, Action<ApiResult> done)
    {
        using (var req = MmJson.Request("POST", $"{MatchmakingConfig.ApiBaseUrl}/server/{action}", body))
        {
            req.SetRequestHeader("x-server-key", serverKey);
            yield return req.SendWebRequest();
            done(new ApiResult { code = req.responseCode, text = req.downloadHandler.text, error = req.error });
        }
    }

    // ===== Danh tính server =====
    private IEnumerator resolveIdentity()
    {
        ServerId = readArg("-serverId");
        PublicIp = readArg("-publicIp");
        PublicHost = readArg("-publicHost");

        bool onCloud = !Application.isEditor && Application.platform == RuntimePlatform.LinuxServer;
        if (onCloud && (ServerId == null || PublicIp == null || PublicHost == null))
        {
            // EC2 instance metadata (IMDSv2): lấy instance-id và IP public
            string token = null;
            using (var req = MmJson.Request("PUT", "http://169.254.169.254/latest/api/token", null))
            {
                req.timeout = 2;
                req.SetRequestHeader("X-aws-ec2-metadata-token-ttl-seconds", "21600");
                
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    token = req.downloadHandler.text;
                }
            }

            if (token != null)
            {
                if (ServerId == null)
                {
                    yield return readMetadata("instance-id", token, (v) => ServerId = v);
                }

                if (PublicIp == null)
                {
                    yield return readMetadata("public-ipv4", token, (v) => PublicIp = v);
                }

                if (PublicHost == null) { 
                    yield return readMetadata("public-hostname", token, (v) => PublicHost = v);
                }
            }
        }

        if (string.IsNullOrEmpty(ServerId))
        {
            ServerId = $"{Environment.MachineName}-{Port}";
        }

        if (string.IsNullOrEmpty(PublicIp))
        {
            PublicIp = "127.0.0.1"; // chạy thử trên 1 máy
        }
    }

    private static IEnumerator readMetadata(string path, string token, Action<string> done)
    {
        using (var req = MmJson.Request("GET", "http://169.254.169.254/latest/meta-data/" + path, null))
        {
            req.timeout = 2;
            req.SetRequestHeader("X-aws-ec2-metadata-token", token);

            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                done(req.downloadHandler.text.Trim());
            }
        }
    }

    private static string readServerKey()
    {
        string key = readArg("-serverKey");
        if (string.IsNullOrEmpty(key))
        {
            key = Environment.GetEnvironmentVariable("MM_SERVER_KEY");
        }

        if (string.IsNullOrEmpty(key))
        {
            try
            {
                string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mm-server-key");
                if (File.Exists(file))
                {
                    key = File.ReadAllText(file);    
                }
            }

            catch (Exception) 
            { 
                /* không đọc được file: coi như không có key */ 
            }
        }

        return key?.Trim();
    }

    public static string readArg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
            
        return null;
    }

    // ===== JSON =====
    [Serializable] private class HeartbeatResponse { public string status; public AssignedMatch assignedMatch; }

    [Serializable] public class AssignedMatch
    {
        public string matchId;
        public string[] players; // players[0] = P1, players[1] = P2
        public string matchToken;
    }
}
