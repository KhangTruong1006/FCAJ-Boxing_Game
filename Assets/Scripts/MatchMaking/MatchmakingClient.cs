using System;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Auth = MatchmakingStrings.Auth;
using Menu = MatchmakingStrings.Menu;

// Public controller and compatibility facade for the browser bridge and UI.
public class MatchmakingClient : MonoBehaviour
{
    public enum State { LoggedOut, LoggingIn, Idle, Searching, Connecting, InMatch }
    public State CurrentState { get; private set; } = State.LoggedOut;
    public string StatusText { get; private set; } = Menu.SignInToPlay;
    public static MatchmakingClient Instance { get; private set; }
    public string Username => auth.Username;

    private NetworkSession session;
    private NetworkManager network;

    private readonly MatchmakingAuthSession auth = new MatchmakingAuthSession();
    private readonly MatchmakingMenuBindings menu = new MatchmakingMenuBindings();

    private MatchmakingSearch search;
    private Coroutine searchRoutine;
    
    private bool isCancelling;

    internal string AccessToken => auth.AccessToken;
    internal float SearchStartedAt { get; private set; }

    public bool IsLocalTesting => session != null && session.IsLocalTesting;

    private void Awake()
    {
        Instance = this;
        search = new MatchmakingSearch(this);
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
            network.OnClientConnectedCallback += HandleConnected;
            network.OnClientStopped += HandleClientStopped;
        }

        SceneManager.sceneLoaded += BindMenuButtons;

        if (IsLocalTesting)
        {
            SetState(State.Idle, "Local test ready");
        }

        menu.Bind(this);
    }

    private void OnDisable()
    {
        if (network != null)
        {
            network.OnClientConnectedCallback -= HandleConnected;
            network.OnClientStopped -= HandleClientStopped;
        }
        SceneManager.sceneLoaded -= BindMenuButtons;
        menu.Unbind(this);
    }

    private void OnDestroy()
    {
        if (Instance == this) 
        { 
            Instance = null; 
        }
    }

    private void BindMenuButtons(Scene scene, LoadSceneMode mode) => menu.Bind(this);
    private void Update() => menu.Refresh(CurrentState, SearchStartedAt, isCancelling);

    // Must keep this exact name and signature: JavaScript calls it via SendMessage.
    public void ReceiveBrowserSession(string json)
    {
        if (!auth.TryReceive(json)) { 
            return;
        }

        if (CurrentState == State.LoggedOut || CurrentState == State.LoggingIn)
        { 
            SetState(State.Idle, Auth.SignedIn(Username)); 
        }
        // Refreshing a token never interrupts Searching/Connecting/InMatch.
    }

    public void Logout()
    {
        if (CurrentState != State.Idle) 
        { 
            return; 
        }

        auth.Clear();
        SetState(State.LoggedOut, Menu.SignInToPlay);

        MatchmakingAuthSession.LogoutBrowser();
    }

    public void FindMatch()
    {
        if (CurrentState != State.Idle) 
        {
            return; 
        }

        if (auth.IsExpired)
        {
            SessionExpired();
            return;
        }

        isCancelling = false;
        SearchStartedAt = Time.realtimeSinceStartup;

        SetState(State.Searching, Menu.FindingMatch);
        searchRoutine = StartCoroutine(search.Find());
    }

    public void CancelSearch()
    {
        if (CurrentState != State.Searching || isCancelling) 
        { 
            return; 
        }

        BeginCancellation();

        if (searchRoutine != null) 
        { 
            StopCoroutine(searchRoutine); 
        }

        searchRoutine = StartCoroutine(search.Cancel(Menu.Cancelled));
    }

    internal void BeginCancellation()
    {
        isCancelling = true;
        SetSearchStatus(Menu.Cancelling);
    }

    internal void SetSearchStatus(string message) => StatusText = message;

    internal void FinishSearch(string message)
    {
        searchRoutine = null;
        isCancelling = false;
        SetState(State.Idle, message);
    }

    internal void SessionExpired()
    {
        searchRoutine = null;
        isCancelling = false;

        auth.Clear();
        SetState(State.LoggedOut, Auth.Expired);
        MatchmakingAuthSession.LogoutBrowser();
    }

    internal void ConnectToMatch(MatchResponse match)
    {
        searchRoutine = null;
        isCancelling = false;

        if (match == null || string.IsNullOrEmpty(match.ip) || match.port <= 0 || match.port > ushort.MaxValue || string.IsNullOrEmpty(match.matchToken) || string.IsNullOrEmpty(auth.PlayerId))
        {
            SetState(State.Idle, Menu.InvalidMatch);
            return;
        }

        SetState(State.Connecting, Menu.Connecting(match.ip, match.port));

        var payload = new MatchJoinPayload { sub = auth.PlayerId, matchToken = match.matchToken };
        byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));

        if (session == null || !session.TryJoinMatch(match.ip, (ushort)match.port, match.host, data))
        { 
            SetState(State.Idle, Menu.CouldNotJoin()); 
        }
    }

    private void HandleConnected(ulong clientId)
    {
        if (!network.IsServer && CurrentState == State.Connecting)
        { 
            SetState(State.InMatch, Menu.InMatch); 
        }
    }

    private void HandleClientStopped(bool wasHost)
    {
        if (CurrentState == State.Connecting)
        { 
            SetState(State.Idle, Menu.CouldNotJoin(network.DisconnectReason)); 
        }

        else if (CurrentState == State.InMatch)
        { 
            SetState(State.Idle, Menu.MatchFinished); 
        }
    }

    private void SetState(State state, string message)
    {
        CurrentState = state;
        StatusText = message;
    }

    public void JoinLocalMatch()
    {
        if (!IsLocalTesting ||
            session.IsServerMode ||
            CurrentState != State.Idle)
        {
            return;
        }

        SetState(
            State.Connecting,
            "Connecting to local server..."
        );

        if (!session.TryJoinLocalMatch())
        {
            SetState(
                State.Idle,
                Menu.CouldNotJoin()
            );
        }
    }

    // Keep nested DTO name and JSON fields for compatibility.
    [Serializable]
    public class MatchResponse
    {
        public string status;
        public string matchId;
        public string ip;
        public int port;
        public string host;
        public string matchToken;
        public string reason;
        public string message;
    }
}
