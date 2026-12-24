using System.Collections;
using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using Messages = MatchmakingStrings.Network;

// Server-only player admission and slot reservation.
internal sealed class MatchConnectionApproval
{
    private readonly NetworkSession owner;
    private readonly Dictionary<ulong, int> reservedSlots = new Dictionary<ulong, int>();

    public MatchConnectionApproval(NetworkSession owner) => this.owner = owner;
    public int ReservedSlotCount => reservedSlots.Count;
    public int GetSlot(ulong clientId) => reservedSlots.TryGetValue(clientId, out int slot) ? slot : -1;
    public void Release(ulong clientId) => reservedSlots.Remove(clientId);

    public void Approve(NetworkManager.ConnectionApprovalRequest request,
        NetworkManager.ConnectionApprovalResponse response)
    {
        ServerAgent agent = ServerAgent.Instance;
        // Never bypass the authenticated match requirement when server registration fails.
        if (agent == null || !agent.IsActive)
        {
            Reject(response, Messages.ServerNotReady);
            return;
        }

        MatchJoinPayload payload = ReadPayload(request.Payload);
        if (payload == null || string.IsNullOrEmpty(payload.sub) || string.IsNullOrEmpty(payload.matchToken))
        {
            Reject(response, Messages.InvalidTicket);
            return;
        }

        int slot = agent.GetSlot(payload.sub, payload.matchToken);
        if (slot >= 0)
        {
            FinishApproval(request.ClientNetworkId, slot, response);
            return;
        }

        // AWS could have assigned a match between heartbeat intervals.
        response.Pending = true;
        owner.StartCoroutine(ApproveAfterRefresh(agent, request.ClientNetworkId, payload, response));
    }

    private IEnumerator ApproveAfterRefresh(ServerAgent agent, ulong clientId, MatchJoinPayload payload,
        NetworkManager.ConnectionApprovalResponse response)
    {
        yield return agent.RefreshNow();
        int slot = agent.GetSlot(payload.sub, payload.matchToken);
        if (slot < 0)
        {
            Reject(response, Messages.InvalidTicket);
            Debug.Log(Messages.Rejected(clientId));
            yield break;
        }
        FinishApproval(clientId, slot, response);
    }

    private void FinishApproval(ulong clientId, int slot, NetworkManager.ConnectionApprovalResponse response)
    {
        GameManager gm = Object.FindAnyObjectByType<GameManager>();
        if (!CanPlayerJoin(gm) || reservedSlots.ContainsValue(slot))
        {
            Reject(response, Messages.MatchUnavailable);
            return;
        }

        Transform spawnPoint = gm.getSpawnPoint(slot);
        if (spawnPoint == null)
        {
            Reject(response, Messages.MatchUnavailable);
            return;
        }

        reservedSlots[clientId] = slot;
        response.Approved = true;
        response.CreatePlayerObject = true;
        response.Position = spawnPoint.position;
        response.Rotation = spawnPoint.rotation;
        response.Pending = false;
        Debug.Log(Messages.SlotAssigned(clientId, slot));
    }

    private bool CanPlayerJoin(GameManager gm) =>
        gm != null && gm.IsSpawned && gm.isGracePeriod.Value && !gm.isGameEnded.Value &&
        reservedSlots.Count < MatchmakingConfig.PlayerCount;

    private static MatchJoinPayload ReadPayload(byte[] data) =>
        data == null || data.Length == 0 ? null : MmJson.Parse<MatchJoinPayload>(Encoding.UTF8.GetString(data));

    private static void Reject(NetworkManager.ConnectionApprovalResponse response, string reason)
    {
        response.Approved = false;
        response.CreatePlayerObject = false;
        response.Reason = reason;
        response.Pending = false;
    }
}
