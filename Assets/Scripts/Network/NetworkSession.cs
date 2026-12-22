using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

public class NetworkSession : MonoBehaviour
{
    [Header("Scene Name")]
    [SerializeField] private string mainScene = "Mainscreen";
    [SerializeField] private string matchScene = "Matching";

    [Header("Server Configuration")]
    [Tooltip("Chỉ dùng khi join thẳng (không qua matchmaking)")]
    [SerializeField] private string serverAddress = "127.0.0.1";
    [SerializeField] private ushort serverPort = 7777;

    [Header("Testing")]
    [SerializeField] private bool runAsServerInEditor = true;
    [Tooltip("Client: luôn nối wss qua CloudFront (để test trong Editor). Bản WebGL chạy https thì tự bật.")]
    [SerializeField] private bool forceCloudFront = false;

    private NetworkManager network;
    private bool serverMode;

    private readonly Dictionary<ulong, int> reservedSlots = new();

    public bool IsServerMode => serverMode;
    public int ReservedSlotCount => reservedSlots.Count;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        network = GetComponent<NetworkManager>();

        // Matchmaking: tự gắn 2 component, không cần sửa scene
        if (!TryGetComponent(out MatchmakingClient _))
        {
            gameObject.AddComponent<MatchmakingClient>();
        }

        if (!TryGetComponent(out ServerAgent _)) 
        {
            gameObject.AddComponent<ServerAgent>();
        }
    }

    private IEnumerator Start()
    {
    #if UNITY_SERVER
        serverMode = true;
    #elif UNITY_EDITOR
        // Multiplayer Play Mode: Editor chính làm server, các Virtual Player làm client
        serverMode = runAsServerInEditor && !isVirtualPlayer();
    #else
        serverMode = false;
    #endif

        network.OnClientDisconnectCallback += handleDisconnect;
        network.OnClientStopped += handleClientStopped;

        UnityTransport transport = GetComponent<UnityTransport>();

        transport.UseWebSockets = true;
        transport.UseEncryption = false;

        // Mặc định hàng đợi gói tin chỉ 128: lúc vào trận (đồng bộ scene qua WebSocket) dễ tràn →
        // "Receive queue is full" → client bị ngắt (ProtocolError). Tăng lên để đủ chỗ.
        transport.MaxPacketQueueSize = 1024;

        if (serverMode)
        {
            // Nghe trên mọi địa chỉ (0.0.0.0) để máy khác nối vào được; port đổi được bằng -port
            ushort port = serverPort;
            string portArg = ServerAgent.readArg("-port");

            if (portArg != null && ushort.TryParse(portArg, out ushort p))
            {
                port = p;
            }   

            transport.SetConnectionData("0.0.0.0", port, "0.0.0.0");
            transport.ConnectionData.WebSocketPath = MatchmakingConfig.GameWebSocketPath; // khớp CloudFront Function

            Application.runInBackground = true;

            yield return SceneManager.LoadSceneAsync(matchScene);

            network.NetworkConfig.ConnectionApproval = true;
            network.ConnectionApprovalCallback += approveConnection;

            if (network.StartServer())
            {
                network.SceneManager.SetClientSynchronizationMode(LoadSceneMode.Single);

                Debug.Log($"Server started successfully on port {port}.");
                GetComponent<ServerAgent>().Begin(port);
            }
        }
        else
        {
            SceneManager.LoadScene(mainScene);
        }
    }

    private static bool isVirtualPlayer()
    {
        // Virtual Player của Multiplayer Play Mode chạy từ thư mục Library/VP/...
        return Application.dataPath.Replace('\\', '/').Contains("/Library/VP/");
    }

    // ===== Match =====
    /// Join qua matchmaking: ip/port/host + payload (sub, matchToken) lấy từ GET /match.
    /// Trang https (hoặc forceCloudFront) → wss://CloudFront/ws/<host>; còn lại → ws://ip:port/ws thẳng tới server.
    public void joinMatch(string ip, ushort port, string host, byte[] payload)
    {
        if (network.IsListening || network.ShutdownInProgress)
        {
            return;
        }

        UnityTransport transport = GetComponent<UnityTransport>();
        bool viaCloudFront = !string.IsNullOrEmpty(host) && shouldUseCloudFront();

        if (viaCloudFront)
        {
            transport.SetConnectionData(true, MatchmakingConfig.CloudFrontDomain, 443);
            transport.ConnectionData.WebSocketPath = MatchmakingConfig.GameWebSocketPath + "/" + host + "/" + port; // nhiều trận/máy: /ws/<host>/<port>            
            transport.UseEncryption = true;
            transport.SetClientSecrets(MatchmakingConfig.CloudFrontDomain);
        }

        else
        {
            transport.SetConnectionData(true, ip, port);
            transport.ConnectionData.WebSocketPath = MatchmakingConfig.GameWebSocketPath;
            transport.UseEncryption = false;
        }

        Debug.Log(viaCloudFront
            ? $"Joining via CloudFront: wss://{MatchmakingConfig.CloudFrontDomain}{transport.ConnectionData.WebSocketPath}"
            : $"Joining directly: ws://{ip}:{port}{MatchmakingConfig.GameWebSocketPath}");
        network.NetworkConfig.ConnectionData = payload ?? Array.Empty<byte>();

        if (!network.StartClient())
        {
            Debug.LogError("Failed to start client");
        }
    }

    /// Join thẳng vào serverAddress:serverPort (cách cũ, dùng khi test không có matchmaking)
    public void joinMatch()
    {
        joinMatch(serverAddress, serverPort, null, null);
    }

    private bool shouldUseCloudFront()
    {
        if (forceCloudFront || ServerAgent.readArg("-viaCloudFront") != null)
        {
            return true;
        }
        string url = Application.absoluteURL; // WebGL: địa chỉ trang đang mở

        return !string.IsNullOrEmpty(url) && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    public void leaveMatch()
    {
        if(!serverMode || network.IsListening)
        {
            network.Shutdown();
        }
    }

    /// Server: mời tất cả client ra (trận bị huỷ / NO_SHOW)
    public void kickAll(string reason)
    {
        if (!serverMode || !network.IsListening) {
            return;
        }

        foreach (ulong id in new List<ulong>(network.ConnectedClientsIds))
        {
            network.DisconnectClient(id, reason);
        }
    }

    // ===== Handle Connection =====
    private void handleDisconnect(ulong clientId)
    {
        if (serverMode)
        {
            reservedSlots.Remove(clientId);
            Debug.Log($"Client {clientId} disconnected.");
        }

        else
        {
            Debug.Log(network.DisconnectReason);
        }
    }

    private void handleClientStopped(bool wasHost)
    {
        if (!serverMode)
        {
            StartCoroutine(ReturnToMainSceneCoroutine());
        }
    }

    private System.Collections.IEnumerator ReturnToMainSceneCoroutine()
    {
        yield return null;

        while (network.ShutdownInProgress || network.IsListening)
        {
            yield return null;
        }

        SceneManager.LoadScene(mainScene);
    }

    private void approveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        ServerAgent agent = ServerAgent.Instance;

        // Không có matchmaking (chưa có server key): giữ cách cũ, 2 người vào trước được chơi
        if (agent == null || !agent.IsActive)
        {
            //int freeSlot = reservedSlots.ContainsValue(0) ? 1 : 0;
            //finishApproval(request.ClientNetworkId, freeSlot, response);

            reject(response, "Matchmaking server unavailable.");
            return;
        }

        MatchJoinPayload payload = readPayload(request.Payload);
        int slot = agent.GetSlot(payload?.sub, payload?.matchToken);

        if (slot >= 0)
        {
            finishApproval(request.ClientNetworkId, slot, response);
            return;
        }

        // Có thể server chưa kịp nhận trận qua heartbeat → hỏi AWS ngay rồi mới quyết định
        response.Pending = true;
        StartCoroutine(approveAfterRefresh(agent, request.ClientNetworkId, payload, response));
    }

    private IEnumerator approveAfterRefresh(ServerAgent agent, ulong clientId, MatchJoinPayload payload, NetworkManager.ConnectionApprovalResponse response)
    {
        yield return agent.RefreshNow();
        int slot = agent.GetSlot(payload?.sub, payload?.matchToken);

        if (slot < 0)
        {
            reject(response, "You are not in this match.");
            Debug.Log($"Client {clientId} rejected: wrong player or match token.");
            yield break;
        }

        finishApproval(clientId, slot, response);
    }

    private void finishApproval(ulong clientId, int slot, NetworkManager.ConnectionApprovalResponse response)
    {
        GameManager gm = FindAnyObjectByType<GameManager>();

        if (!canPlayerJoin(gm) || reservedSlots.ContainsValue(slot))
        {
            reject(response, "Match is full or unavailable.");
            return;
        }

        reservedSlots[clientId] = slot;

        Transform spawnPoint = gm.getSpawnPoint(slot);

        response.Approved = true;
        response.CreatePlayerObject = true;
        response.Position = spawnPoint.position;
        response.Rotation = spawnPoint.rotation;
        response.Pending = false;

        Debug.Log($"Client {clientId} assigned slot {slot}");
    }

    private static void reject(NetworkManager.ConnectionApprovalResponse response, string reason)
    {
        response.Approved = false;
        response.CreatePlayerObject = false;
        response.Reason = reason;
        response.Pending = false;
    }

    private static MatchJoinPayload readPayload(byte[] data)
    {
        if (data == null || data.Length == 0)
        {
            return null;
        }   

        try 
        { 
            return JsonUtility.FromJson<MatchJoinPayload>(Encoding.UTF8.GetString(data)); 
        }
        
        catch (Exception) 
        { 
            return null; 
        }
    }

    public int getReservedSlot(ulong clientId)
    {
        return reservedSlots.TryGetValue(clientId, out int slot) ? slot : -1;
    }

    private bool canPlayerJoin(GameManager gm)
    {
        return gm != null && gm.IsSpawned && gm.isGracePeriod.Value && !gm.isGameEnded.Value && reservedSlots.Count < 2;
    }
}
