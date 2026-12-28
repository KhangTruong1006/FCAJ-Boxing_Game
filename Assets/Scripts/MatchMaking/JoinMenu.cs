using Unity.Netcode;
using UnityEngine;

public class JoinMenu : MonoBehaviour
{
    // Nút Join: tìm trận qua matchmaking nếu đã đăng nhập, ngược lại join thẳng như cũ
    public void Join()
    {
        MatchmakingClient mm = MatchmakingClient.Instance;

        if (mm == null)
        {
            Debug.LogError("[JoinMenu] MatchmakingClient not found.");
            return;
        }

        if (mm.IsLocalTesting)
        {
            Debug.Log("[JoinMenu] Starting local match...");
            mm.JoinLocalMatch();
            return;
        }

        if (mm.CurrentState != MatchmakingClient.State.Idle)
        {
            Debug.LogWarning(
                MatchmakingStrings.Auth.SignInRequired
            );
            return;
        }

        mm.FindMatch();
    }
}
