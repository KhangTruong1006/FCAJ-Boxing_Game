using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using Messages = MatchmakingStrings.Network;

// Coordinates Netcode lifecycle, scene transitions and component installation.
// All existing serialized field names and public methods are retained.
public class NetworkSession : MonoBehaviour
{
    [Header(Messages.SceneHeader)]
    [SerializeField] private string mainScene = Messages.MainScene;
    [SerializeField] private string matchScene = Messages.MatchScene;

    [Header(Messages.ServerHeader)]
    [Tooltip(Messages.DirectTooltip)]
    [SerializeField] private string serverAddress = MatchmakingStrings.Config.LocalAddress;
    [SerializeField] private ushort serverPort = MatchmakingConfig.DefaultServerPort;

    [Header(Messages.TestingHeader)]
    [SerializeField] private bool runAsServerInEditor = true;
    [Tooltip(Messages.CloudFrontTooltip)]
    [SerializeField] private bool forceCloudFront = false;

    private NetworkManager network;
    private UnityTransport transport;
    private MatchConnectionApproval approval;
    private bool serverMode;

    public bool IsServerMode => serverMode;
    public int ReservedSlotCount => approval?.ReservedSlotCount ?? 0;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        network = GetComponent<NetworkManager>();
        transport = GetComponent<UnityTransport>();
        approval = new MatchConnectionApproval(this);

        if (!TryGetComponent(out MatchmakingClient _)) gameObject.AddComponent<MatchmakingClient>();
        if (!TryGetComponent(out ServerAgent _)) gameObject.AddComponent<ServerAgent>();
    }

    private IEnumerator Start()
    {
#if UNITY_SERVER
        serverMode = true;
#elif UNITY_EDITOR
        serverMode = runAsServerInEditor && !IsVirtualPlayer();
#else
        serverMode = false;
#endif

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
                network.SceneManager.SetClientSynchronizationMode(LoadSceneMode.Single);
                Debug.Log(Messages.ServerStarted(port));
                GetComponent<ServerAgent>().Begin(port);
            }
        }
        else SceneManager.LoadScene(mainScene);
    }

    private void OnDestroy()
    {
        if (network == null) return;
        network.OnClientDisconnectCallback -= HandleDisconnect;
        network.OnClientStopped -= HandleClientStopped;
        if (approval != null) network.ConnectionApprovalCallback -= approval.Approve;
    }

    private static bool IsVirtualPlayer() =>
        Application.dataPath.Replace('\\', '/').Contains(MatchmakingStrings.Config.VirtualPlayerPath);

    // Original public method kept for scene events and existing callers.
    public void joinMatch(string ip, ushort port, string host, byte[] payload) =>
        TryJoinMatch(ip, port, host, payload);

    // The matchmaking controller can now react immediately if StartClient fails.
    internal bool TryJoinMatch(string ip, ushort port, string host, byte[] payload)
    {
        if (network == null || transport == null || network.IsListening || network.ShutdownInProgress)
        { 
            return false; 
        }

        MatchTransport.ConfigureClient(transport, ip, port, host, forceCloudFront);

        network.NetworkConfig.ConnectionData = payload ?? Array.Empty<byte>();
        bool started = network.StartClient();

        if (!started)
        { 
            Debug.LogError(Messages.StartFailed); 
        }

        return started;
    }

    public void joinMatch() => joinMatch(serverAddress, serverPort, null, null);

    public void leaveMatch()
    {
        if (!serverMode || network.IsListening) 
        {
            network.Shutdown(); 
        }
    }

    public void kickAll(string reason)
    {
        if (!serverMode || !network.IsListening) 
        { 
            return; 
        }

        foreach (ulong id in new List<ulong>(network.ConnectedClientsIds))
        { 
            network.DisconnectClient(id, reason); 
        }
    }

    public int getReservedSlot(ulong clientId) => approval?.GetSlot(clientId) ?? -1;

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
        {
            StartCoroutine(ReturnToMainSceneCoroutine());
        }
    }

    private IEnumerator ReturnToMainSceneCoroutine()
    {
        yield return null;

        while (network.ShutdownInProgress || network.IsListening) 
        { 
            yield return null; 
        }

        SceneManager.LoadScene(mainScene);
    }
}
