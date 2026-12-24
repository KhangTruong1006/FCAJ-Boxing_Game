using System;
using UnityEngine;
using AssignedMatch = ServerAgent.AssignedMatch;

// Tracks the active AWS assignment and guarantees only one result is started.
internal sealed class ServerMatchState
{
    public AssignedMatch Current { get; private set; }
    public bool ResultSent { get; private set; }
    private float assignedAt;

    public void Assign(AssignedMatch match)
    {
        Current = match;
        ResultSent = false;
        assignedAt = Time.realtimeSinceStartup;
    }

    public void Clear() => Assign(null);

    public int GetSlot(string playerId, string matchToken)
    {
        if (Current == null || ResultSent || string.IsNullOrEmpty(playerId) ||
            string.IsNullOrEmpty(matchToken) || Current.matchToken != matchToken ||
            Current.players == null)
            return -1;

        int slot = Array.IndexOf(Current.players, playerId);
        return slot >= 0 && slot < MatchmakingConfig.PlayerCount ? slot : -1;
    }

    public bool ShouldReportNoShow(int reservedSlotCount) =>
        Current != null && !ResultSent &&
        Time.realtimeSinceStartup - assignedAt >= MatchmakingConfig.NoShowTimeoutSec &&
        reservedSlotCount < MatchmakingConfig.PlayerCount;

    public bool TryStartResult()
    {
        if (Current == null || ResultSent) return false;
        ResultSent = true;
        return true;
    }

    public string GetWinner(int winnerSlot)
    {
        string[] players = Current?.players;
        return players != null && winnerSlot >= 0 && winnerSlot < players.Length
            ? players[winnerSlot] : null;
    }
}
