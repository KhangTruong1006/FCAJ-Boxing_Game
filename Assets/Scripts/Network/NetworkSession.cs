
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using Unity.Multiplayer.PlayMode;
#endif
using Messages = MatchmakingStrings.Network;

public class NetworkSession : MonoBehaviour
{
    [Header(Messages.SceneHeader)]
    [SerializeField] private string mainScene = Messages.MainScene;
    [SerializeField] private string matchScene = Messages.MatchScene;

    [Header(Messages.ServerHeader)]
    [SerializeField] private string serverAddress = MatchmakingStrings.Config.LocalAddress;
    [SerializeField] private ushort serverPort = MatchmakingConfig.DefaultServerPort;

    [Header(Messages.TestingHeader)]
    [SerializeField] private bool runAsServerInEditor = true;
    [SerializeField] private bool enableLocalTesting = false;

    [SerializeField] private bool forceCloudFront = false;

    private NetworkManager network;
    private UnityTransport transport;
    private MatchConnectionApproval approval;

    private bool serverMode;
    private bool localTestModeActive;

    public bool IsServerMode => serverMode;
    public bool IsLocalTesting => localTestModeActive;

    public int ReservedSlotCount =>
        approval?.ReservedSlotCount ?? 0;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);

        network = GetComponent<NetworkManager>();
        transport = GetComponent<UnityTransport>();

#if UNITY_EDITOR
        localTestModeActive = enableLocalTesting;
#endif

        approval = new MatchConnectionApproval(this);

        if (!TryGetComponent(out MatchmakingClient _))
            gameObject.AddComponent<MatchmakingClient>();

        if (!TryGetComponent(out ServerAgent _))
            gameObject.AddComponent<ServerAgent>();
    }

    private IEnumerator Start()
    {
#if UNITY_SERVER
        localTestModeActive = false;
        serverMode = true;

#elif UNITY_EDITOR
        localTestModeActive = enableLocalTesting;

        serverMode = localTestModeActive
            ? CurrentPlayer.IsMainEditor
            : runAsServerInEditor && CurrentPlayer.IsMainEditor;

#else
        localTestModeActive = false;
        serverMode = false;
#endif

        Debug.Log(
            $"[NetworkSession] Server={serverMode}, LocalTest={localTestModeActive}"
        );

        network.OnClientDisconnectCallback += HandleDisconnect;
        network.OnClientStopped += HandleClientStopped;

        MatchTransport.ConfigureBase(transport);

        if (serverMode)
        {
            ushort port = MatchTransport.ResolveServerPort(serverPort);

            MatchTransport.ConfigureServer(transport, port);

            Application.runInBackground = true;

            yield return SceneManager.LoadSceneAsync(matchScene);

            network.NetworkConfig.ConnectionApproval = true;
            network.ConnectionApprovalCallback += approval.Approve;

            if (network.StartServer())
            {
                network.SceneManager.SetClientSynchronizationMode(
                    LoadSceneMode.Single
                );

                Debug.Log(Messages.ServerStarted(port));

                // Local testing does not require AWS registration.
                if (!localTestModeActive)
                {
                    GetComponent<ServerAgent>().Begin(port);
                }
                else
                {
                    Debug.Log("[LocalTest] Local server ready.");
                }
            }
        }
        else
        {
            SceneManager.LoadScene(mainScene);
        }
    }

    private void OnDestroy()
    {
        if (network == null)
            return;

        network.OnClientDisconnectCallback -= HandleDisconnect;
        network.OnClientStopped -= HandleClientStopped;

        if (approval != null)
            network.ConnectionApprovalCallback -= approval.Approve;
    }

    public void joinMatch(string ip, ushort port, string host, byte[] payload)
    {
        TryJoinMatch(ip, port, host, payload);
    }

    internal bool TryJoinMatch(
        string ip,
        ushort port,
        string host,
        byte[] payload)
    {
        if (network == null ||
            transport == null ||
            network.IsListening ||
            network.ShutdownInProgress)
        {
            return false;
        }

        MatchTransport.ConfigureClient(
            transport,
            ip,
            port,
            host,
            forceCloudFront
        );

        network.NetworkConfig.ConnectionData =
            payload ?? Array.Empty<byte>();

        bool started = network.StartClient();

        if (!started)
            Debug.LogError(Messages.StartFailed);

        return started;
    }

    // Local clients connect directly without an AWS match ticket.
    public bool TryJoinLocalMatch()
    {
        if (!localTestModeActive || serverMode)
            return false;

        Debug.Log("[LocalTest] Connecting to localhost...");

        return TryJoinMatch(
            serverAddress,
            serverPort,
            null,
            null
        );
    }

    public void joinMatch()
    {
        joinMatch(serverAddress, serverPort, null, null);
    }

    public void leaveMatch()
    {
        if (!serverMode || network.IsListening)
            network.Shutdown();
    }

    public void kickAll(string reason)
    {
        if (!serverMode || !network.IsListening)
            return;

        foreach (ulong id in new List<ulong>(
            network.ConnectedClientsIds))
        {
            network.DisconnectClient(id, reason);
        }
    }

    public int getReservedSlot(ulong clientId)
    {
        return approval?.GetSlot(clientId) ?? -1;
    }

    private void HandleDisconnect(ulong clientId)
    {
        if (serverMode)
        {
            approval.Release(clientId);
            Debug.Log(Messages.Disconnected(clientId));
        }
        else
        {
            Debug.Log(network.DisconnectReason);
        }
    }

    private void HandleClientStopped(bool wasHost)
    {
        if (!serverMode)
            StartCoroutine(ReturnToMainSceneCoroutine());
    }

    private IEnumerator ReturnToMainSceneCoroutine()
    {
        yield return null;

        while (network.ShutdownInProgress || network.IsListening)
            yield return null;

        SceneManager.LoadScene(mainScene);
    }
}
