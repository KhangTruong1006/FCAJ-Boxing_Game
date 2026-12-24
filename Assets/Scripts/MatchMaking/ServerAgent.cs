using System;
using System.Collections;
using UnityEngine;
using Api = MatchmakingStrings.Api;
using Server = MatchmakingStrings.Server;

// Public server lifecycle/controller. Only NetworkSession starts Begin().
public class ServerAgent : MonoBehaviour
{
    public static ServerAgent Instance { get; private set; }
    public bool IsActive { get; private set; }
    public string ServerId => identity?.Id;
    public string PublicIp => identity?.Ip;
    public string PublicHost => identity?.Host;
    public ushort Port => identity == null ? (ushort)0 : identity.Port;
    public AssignedMatch CurrentMatch => matchState.Current;

    private NetworkSession session;
    private ServerIdentity identity;
    private readonly ServerMatchState matchState = new ServerMatchState();
    private string serverKey;
    private bool registered;
    private bool heartbeatRunning;
    private Coroutine runRoutine;

    private void Awake()
    {
        Instance = this;
        session = GetComponent<NetworkSession>();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Begin(ushort port)
    {
        if (runRoutine != null) return;
        identity = new ServerIdentity(port);
        serverKey = ServerIdentity.ReadServerKey();
        if (string.IsNullOrEmpty(serverKey))
        {
            Debug.LogWarning(Server.MissingKey);
            return;
        }
        runRoutine = StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        yield return identity.Resolve();
        Debug.Log(Server.Identity(ServerId, PublicIp, PublicHost, Port));

        while (true)
        {
            if (!registered)
            {
                yield return Register();
                if (!registered)
                {
                    yield return new WaitForSecondsRealtime(MatchmakingConfig.RegisterRetrySec);
                    continue;
                }
            }
            yield return Heartbeat();
            CheckNoShow();
            yield return new WaitForSecondsRealtime(MatchmakingConfig.HeartbeatIntervalSec);
        }
    }

    public int GetSlot(string sub, string matchToken) =>
        IsActive ? matchState.GetSlot(sub, matchToken) : -1;

    public IEnumerator RefreshNow()
    {
        if (!registered || string.IsNullOrEmpty(serverKey)) yield break;

        // Never run overlapping heartbeats that could apply responses out of order.
        float waitStart = Time.realtimeSinceStartup;
        while (heartbeatRunning && Time.realtimeSinceStartup - waitStart < MatchmakingConfig.RefreshWaitSec)
            yield return null;

        if (!heartbeatRunning && registered) yield return Heartbeat();
    }

    private IEnumerator Register()
    {
        MmApiResponse response = null;
        yield return MatchmakingApi.Server(Api.Register, serverKey, ServerRequestBodies.Register(identity), r => response = r);
        registered = IsActive = response.Code == 200;

        if (registered)
        {
            matchState.Clear();
            Debug.Log(Server.Registered);
        }
        else Debug.LogError(Server.RegisterFailed(response.Code, response.Text, response.Error));
    }

    private IEnumerator Heartbeat()
    {
        if (heartbeatRunning || !registered) yield break;
        heartbeatRunning = true;
        try
        {
            MmApiResponse response = null;
            yield return MatchmakingApi.Server(Api.Heartbeat, serverKey, ServerRequestBodies.Heartbeat(ServerId), r => response = r);

            if (response.Code == 410)
            {
                registered = IsActive = false;
                Debug.LogWarning(Server.RegisterAgain);
                yield break;
            }
            if (response.Code != 200)
            {
                Debug.LogWarning(Server.HeartbeatFailed(response.Code, response.Error));
                yield break;
            }

            ApplyAssignment(response.Parse<HeartbeatResponse>());
        }
        finally { heartbeatRunning = false; }
    }

    private void ApplyAssignment(HeartbeatResponse response)
    {
        // A malformed response does not prove that AWS cancelled the match.
        if (response == null) return;
        AssignedMatch match = response.assignedMatch;
        bool hasMatch = match != null && !string.IsNullOrEmpty(match.matchId);
        if (hasMatch && (CurrentMatch == null || CurrentMatch.matchId != match.matchId))
        {
            matchState.Assign(match);
            Debug.Log(Server.NewMatch(match.matchId, match.players));
        }
        else if (!hasMatch && CurrentMatch != null && !matchState.ResultSent)
        {
            Debug.LogWarning(Server.MatchUnassigned(CurrentMatch.matchId));
            matchState.Clear();
            session.kickAll(Server.Cancelled);
        }
    }

    private void CheckNoShow()
    {
        if (!IsActive || !matchState.ShouldReportNoShow(session.ReservedSlotCount)) return;
        Debug.Log(Server.NoShowLog(CurrentMatch.matchId));
        ReportResult(-1, Server.NoShow);
        session.kickAll(Server.NoShowMessage);
    }

    // Signature unchanged for GameManager and other existing code.
    public void ReportResult(int winnerSlot, string reason, float durationSec = 0f,
        float health1 = -1f, float health2 = -1f)
    {
        if (!IsActive || !matchState.TryStartResult()) return;
        string matchId = CurrentMatch.matchId;
        string body = ServerRequestBodies.Result(ServerId, matchId, matchState.GetWinner(winnerSlot),
            reason, durationSec, health1, health2);
        StartCoroutine(SendResult(matchId, body));
    }

    private IEnumerator SendResult(string matchId, string body)
    {
        for (int attempt = 1; attempt <= MatchmakingConfig.MaxResultAttempts; attempt++)
        {
            MmApiResponse response = null;
            yield return MatchmakingApi.Server(Api.Result, serverKey, body, r => response = r);

            // Preserve the original result retry contract.
            if (response.Code == 200 || (response.Code >= 400 && response.Code < 500 && response.Code != 401))
            {
                Debug.Log(Server.ResultSent(matchId, response.Code, response.Text));
                if (CurrentMatch?.matchId == matchId) matchState.Clear();
                yield break;
            }
            Debug.LogWarning(Server.ResultRetry(attempt, response.Code, response.Error));
            yield return new WaitForSecondsRealtime(MatchmakingConfig.ResultRetrySec);
        }
        Debug.LogError(Server.ResultFailed(matchId));
    }

    // Compatibility wrapper for any existing scripts.
    public static string readArg(string name) => CommandLineArgs.ReadValue(name);

    [Serializable]
    private class HeartbeatResponse
    {
        public string status;
        public AssignedMatch assignedMatch;
    }

    [Serializable]
    public class AssignedMatch
    {
        public string matchId;
        public string[] players;
        public string matchToken;
    }
}
