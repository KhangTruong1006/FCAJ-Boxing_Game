using System;
using System.Collections;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Runtime.InteropServices;

// Phía CLIENT: đăng nhập Cognito → POST /match → poll GET /match → nối vào ip:port được giao.
// Tự được thêm vào GameObject NetworkManager bởi NetworkSession (không cần kéo vào scene).
// Có sẵn 1 khung đăng nhập đơn giản (OnGUI) để test; Khang có thể thay bằng UI thật và gọi
// Login / FindMatch / CancelSearch / Logout.
public class MatchmakingClient : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR

[DllImport("__Internal")]
private static extern string CognitoGetSessionJson();

[DllImport("__Internal")]
private static extern void CognitoRefreshSession();

[DllImport("__Internal")]
private static extern int CognitoGetRefreshStatus();

[DllImport("__Internal")]
private static extern void CognitoSignOut();

#endif


    public enum State { LoggedOut, LoggingIn, Idle, Searching, Connecting, InMatch }

    public static MatchmakingClient Instance { get; private set; }

    public State CurrentState { get; private set; } = State.LoggedOut;
    public string StatusText { get; private set; } = "Sign in to play";
    public string Username { get; private set; }

    [SerializeField] private bool showDebugGui = true;

    private NetworkSession session;
    private NetworkManager network;
    private string idToken;
    private string sub;
    private float tokenExpiresAt;
    private Coroutine searchRoutine;

    // ô nhập của khung test
    private string guiUser = "";
    private string guiPass = "";

    private void Awake()
    {
        Instance = this;
        session = GetComponent<NetworkSession>();
        network = GetComponent<NetworkManager>();
    }

    private void OnEnable()
    {
        if (network == null)
        {
            network = GetComponent<NetworkManager>();
        }

        if (network != null)
        {
            network.OnClientConnectedCallback += handleConnected;
            network.OnClientStopped += handleClientStopped;
        }

        SceneManager.sceneLoaded += bindMenuButtons; // gắn nút UI mới mỗi khi load scene
    }

    private void OnDisable()
    {
        if (network != null)
        {
            network.OnClientConnectedCallback -= handleConnected;
            network.OnClientStopped -= handleClientStopped;
        }
        
        SceneManager.sceneLoaded -= bindMenuButtons;

        
    }
    private void Start()
    {
#if UNITY_WEBGL && !UNITY_EDITOR

    if (!ImportBrowserSession(true))
    {
        CurrentState = State.LoggedOut;

        StatusText =
            "Authentication session is unavailable.";

        CognitoSignOut();

        return;
    }

    Debug.Log("[Authentication] Signed in successfully.");

#endif
    }
    // Nút Logout_Btn (UI của Khang) gọi cùng hàm với nút "Sign out" tạm. Gắn bằng code để không sửa file scene.
    private void bindMenuButtons(Scene scene, LoadSceneMode mode)
    {
        bindButton("Logout_Btn", Logout);
    }

    private static void bindButton(string objectName, UnityAction action)
    {
        GameObject go = GameObject.Find(objectName); // chỉ tìm object đang active
        Button button = go != null ? go.GetComponent<Button>() : null;
        if (button == null)
        {
            return;
        }

        button.onClick.RemoveListener(action); // tránh gắn 2 lần
        button.onClick.AddListener(action);
    }

    // ===== Đăng nhập =====
    public void Login(string user, string pass)
    {
        if (CurrentState != State.LoggedOut)
        {
            return;
        }

        StartCoroutine(loginRoutine(user, pass));
    }

    public void Logout()
    {
        if (CurrentState != State.Idle &&
            CurrentState != State.LoggedOut)
        {
            return;
        }

        ClearLocalSession();

#if UNITY_WEBGL && !UNITY_EDITOR

    CognitoSignOut();

#endif
    }

    private void ClearLocalSession()
    {
        idToken = null;

        sub = null;

        Username = null;

        tokenExpiresAt = 0f;

        CurrentState = State.LoggedOut;

        StatusText = "Sign in to play";
    }

    private IEnumerator loginRoutine(string user, string pass)
    {
        CurrentState = State.LoggingIn;
        StatusText = "Signing in...";

        string url = $"https://cognito-idp.{MatchmakingConfig.CognitoRegion}.amazonaws.com/";
        string body =
            "{\"AuthFlow\":\"USER_PASSWORD_AUTH\"," +
            "\"ClientId\":" + MmJson.Str(MatchmakingConfig.CognitoClientId) + "," +
            "\"AuthParameters\":{\"USERNAME\":" + MmJson.Str(user) + ",\"PASSWORD\":" + MmJson.Str(pass) + "}}";

        using (var req = MmJson.Request("POST", url, body, "application/x-amz-json-1.1"))
        {
            req.SetRequestHeader("X-Amz-Target", "AWSCognitoIdentityProviderService.InitiateAuth");
            yield return req.SendWebRequest();

            var resp = MmJson.Parse<CognitoAuthResponse>(req.downloadHandler.text);
            string token = resp?.AuthenticationResult?.IdToken;

            if (!string.IsNullOrEmpty(token))
            {
                idToken = token;
                sub = readSubFromJwt(token);
                tokenExpiresAt = Time.realtimeSinceStartup + Mathf.Max(60, resp.AuthenticationResult.ExpiresIn) - 60f;
                Username = user;
                CurrentState = State.Idle;
                StatusText = $"Signed in as {user}";
                yield break;
            }

            CurrentState = State.LoggedOut;
            if (resp != null && resp.ChallengeName == "NEW_PASSWORD_REQUIRED")
                StatusText = "This account must set a new password first.";
            else if (req.responseCode == 0)
                StatusText = "Cannot reach the login server: " + req.error;
            else
                StatusText = "Sign in failed: " + (resp?.message ?? req.error);
        }
    }

    // ===== Tìm trận =====
    public void FindMatch()
    {
        if (CurrentState != State.Idle)
        {
            return;
        }

#if !UNITY_WEBGL || UNITY_EDITOR

        if (Time.realtimeSinceStartup > tokenExpiresAt)
        {
            Logout();

            StatusText =
                "Session expired. Please sign in again.";

            return;
        }

#endif

        searchRoutine = StartCoroutine(findMatchRoutine());
    }

    public void CancelSearch()
    {
        if (CurrentState != State.Searching)
        {
            return;
        }

        if (searchRoutine != null)
        {
            StopCoroutine(searchRoutine);
        }

        searchRoutine = null;
        StartCoroutine(cancelRoutine());
    }

    private IEnumerator findMatchRoutine()
    {
        CurrentState = State.Searching;
        StatusText = "Finding a match...";

        ApiResult r = null;
        yield return callApi("POST", (x) => r = x);

        // 200: WAITING hoặc MATCHED ngay · 409: đã có vé đang chờ → cứ poll tiếp
        if (r.code == 401) 
        { 
            sessionExpired(); 
            yield break; 
        }

        if (r.code != 200 && r.code != 409)
        {
            searchFailed($"Cannot start search ({describe(r)})");
            yield break;
        }

        if (r.data != null && r.data.status == "MATCHED") 
        { 
            connectToMatch(r.data); 
            yield break; 
        }

        float start = Time.realtimeSinceStartup;
        int networkErrors = 0;

        while (Time.realtimeSinceStartup - start < MatchmakingConfig.FindMatchTimeoutSec)
        {
            yield return new WaitForSecondsRealtime(MatchmakingConfig.PollIntervalSec);

            int seconds = Mathf.FloorToInt(Time.realtimeSinceStartup - start);
            StatusText = $"Finding a match... {seconds}s";

            yield return callApi("GET", (x) => r = x);

            if (r.code == 401) 
            { 
                sessionExpired(); 
                yield break; 
            }

            if (r.code == 0 || r.code >= 500)
            {
                if (++networkErrors >= 5) 
                { 
                    searchFailed($"Network problem ({describe(r)})"); 
                    yield break; 
                }

                continue; // lỗi mạng thoáng qua: thử lại lần poll sau
            }

            networkErrors = 0;

            string status = r.data?.status;
            if (status == "MATCHED") 
            { 
                connectToMatch(r.data); 
                yield break; 
            }

            if (status == "WAITING")
            {
                continue;
            }

            searchFailed($"Search stopped ({status ?? describe(r)})"); // EXPIRED, CANCELLED, ENDED, NONE
            yield break;
        }

        // quá 3 phút: huỷ vé rồi về trạng thái rảnh
        yield return callApi("DELETE", (x) => r = x);
        CurrentState = State.Idle;
        StatusText = "No opponent found. Try again.";
        searchRoutine = null;
    }

    private IEnumerator cancelRoutine()
    {
        StatusText = "Cancelling...";
        ApiResult r = null;

        yield return callApi("DELETE", (x) => r = x);

        // Unauthorized: token hết hạn → về trạng thái đăng nhập lại
        if (r.code == 401)
        {
            sessionExpired();
            yield break;
        }

        // 409 + MATCHED: vừa được ghép đúng lúc bấm huỷ → vào trận luôn
        if (r.code == 409 && r.data?.status == "MATCHED")
        {
            yield return callApi("GET", (x) => r = x);
            if (r.data?.status == "MATCHED") 
            { 
                connectToMatch(r.data); yield break; 
            }
        }

        CurrentState = State.Idle;
        StatusText = "Search cancelled";
    }

    private void connectToMatch(MatchResponse m)
    {
        searchRoutine = null;
        CurrentState = State.Connecting;
        StatusText = $"Match found! Connecting to {m.ip}:{m.port}...";

        var payload = new MatchJoinPayload { sub = sub, matchToken = m.matchToken };
        byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
        session.joinMatch(m.ip, (ushort)m.port, m.host, data);
    }

    private void handleConnected(ulong clientId)
    {
        if (network.IsServer)
        {
            return;
        }

        if (CurrentState == State.Connecting)
        {
            CurrentState = State.InMatch;
            StatusText = "In match";
        }
    }

    private void handleClientStopped(bool wasHost)
    {
        if (CurrentState != State.Connecting && CurrentState != State.InMatch)
        {
            return;
        }

        string reason = network.DisconnectReason;
        bool wasConnecting = CurrentState == State.Connecting;
        CurrentState = State.Idle;
        
        StatusText = wasConnecting
            ? "Could not join the match" + (string.IsNullOrEmpty(reason) ? "" : $": {reason}")
            : "Match finished";
    }

    private void sessionExpired()
    {
        searchRoutine = null;

        ClearLocalSession();

        StatusText = "Session expired. Please sign in again.";

#if UNITY_WEBGL && !UNITY_EDITOR

    CognitoSignOut();

#endif
    }

    private void searchFailed(string message)
    {
        CurrentState = State.Idle;
        StatusText = message;
        searchRoutine = null;
    }

    // ===== Gọi API /match =====
    private class ApiResult { public long code; public MatchResponse data; public string error; }

    private IEnumerator callApi(
        string method,
        Action<ApiResult> done)
    {
#if UNITY_WEBGL && !UNITY_EDITOR

    if (Time.realtimeSinceStartup >= tokenExpiresAt)
    {
        CognitoRefreshSession();

        float refreshStarted =
            Time.realtimeSinceStartup;

        while (
            CognitoGetRefreshStatus() == 0 &&
            Time.realtimeSinceStartup - refreshStarted < 15f)
        {
            yield return null;
        }

        if (CognitoGetRefreshStatus() != 1 ||
            !ImportBrowserSession(false))
        {
            done(new ApiResult
            {
                code = 401,
                error = "Authentication session could not be renewed."
            });

            yield break;
        }
    }

#endif

        string body = method == "POST" ? "{}" : null;

        using (var req = MmJson.Request(
            method,
            MatchmakingConfig.ApiBaseUrl + "/match",
            body))
        {
            req.SetRequestHeader(
                "Authorization",
                "Bearer " + idToken
            );

            yield return req.SendWebRequest();

            done(new ApiResult
            {
                code = req.responseCode,

                data = MmJson.Parse<MatchResponse>(
                    req.downloadHandler.text
                ),

                error = req.error
            });
        }
    }

    private static string describe(ApiResult r) =>
        r.code == 0 ? (r.error ?? "no response") : $"HTTP {r.code}" + (string.IsNullOrEmpty(r.data?.message) ? "" : $" {r.data.message}");

    // Lấy "sub" (ID người chơi) từ phần payload của JWT. Chỉ để gửi kèm khi vào trận;
    // việc kiểm tra thật nằm ở API Gateway (chữ ký token) và matchToken (game server).
    private static string readSubFromJwt(string jwt)
    {
        try
        {
            string part = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
            part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
            string json = Encoding.UTF8.GetString(Convert.FromBase64String(part));
            
            return JsonUtility.FromJson<JwtPayload>(json).sub;
        }
        catch (Exception e)
        {
            Debug.LogError("[Matchmaking] Cannot read sub from token: " + e.Message);
            
            return null;
        }
    }

#if UNITY_WEBGL && !UNITY_EDITOR

private bool ImportBrowserSession(bool initialLogin)
{
    string json = CognitoGetSessionJson();

    BrowserSession browser =
        MmJson.Parse<BrowserSession>(json);

    if (browser == null ||
        string.IsNullOrEmpty(browser.idToken))
    {
        return false;
    }

    string userId = readSubFromJwt(browser.idToken);

    if (string.IsNullOrEmpty(userId) ||
        userId != browser.sub)
    {
        return false;
    }

    if (!initialLogin && sub != userId)
    {
        return false;
    }

    long remainingSeconds =
        browser.expiresAt -
        DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    if (remainingSeconds <= 0)
    {
        return false;
    }

    idToken = browser.idToken;

    sub = userId;

    Username = browser.username;

    tokenExpiresAt =
        Time.realtimeSinceStartup +
        remainingSeconds - 60f;

    if (initialLogin)
    {
        CurrentState = State.Idle;

        StatusText = $"Signed in as {Username}";
    }

    return true;
}

#endif

    // ===== Khung test (OnGUI) =====
    private void OnGUI()
    {
        if (Application.platform == RuntimePlatform.WebGLPlayer)
        {
            return;
        }

        if (!showDebugGui || session == null || session.IsServerMode)
        {
            return;
        }
        if (CurrentState == State.InMatch)
        {
            return;
        }

        GUILayout.BeginArea(new Rect(10, 10, 300, 200), GUI.skin.box);
        GUILayout.Label("Matchmaking (test)");
        GUILayout.Label(StatusText);

        switch (CurrentState)
        {
            case State.LoggedOut:
                GUILayout.Label("Username");
                guiUser = GUILayout.TextField(guiUser);
               
                GUILayout.Label("Password");
                guiPass = GUILayout.PasswordField(guiPass, '*');
                
                if (GUILayout.Button("Sign in"))
                {
                    Login(guiUser.Trim(), guiPass);
                }
                break;

            case State.Idle:
                if (GUILayout.Button("Find match"))
                {
                    FindMatch();
                }

                if (GUILayout.Button("Sign out"))
                {
                    Logout();
                }

                break;

            case State.Searching:
                if (GUILayout.Button("Cancel"))
                {
                    CancelSearch();
                }

                break;
        }

        GUILayout.EndArea();
    }

    // ===== Token =====
    [Serializable]
    private class BrowserSession
    {
        public string idToken;
        public string username;
        public string sub;
        public long expiresAt;
    }

    // ===== JSON =====
    [Serializable] private class CognitoAuthResponse
    {
        public CognitoAuthResult AuthenticationResult;
        public string ChallengeName;
        public string message;
    }
    [Serializable] private class CognitoAuthResult { public string IdToken; public int ExpiresIn; }
    [Serializable] private class JwtPayload { public string sub; }

    [Serializable] public class MatchResponse
    {
        public string status;
        public string matchId;
        public string ip;
        public int port;
        public string host; // public DNS của server (dùng khi đi qua CloudFront)
        public string matchToken;
        public string reason;
        public string message;
    }
}
