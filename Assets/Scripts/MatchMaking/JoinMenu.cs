using Unity.Netcode;
using UnityEngine;

public class JoinMenu : MonoBehaviour
{
    // Nút Join: tìm trận qua matchmaking nếu đã đăng nhập, ngược lại join thẳng như cũ
    public void Join()
    {
        MatchmakingClient mm = MatchmakingClient.Instance;
        if (mm != null && mm.CurrentState == MatchmakingClient.State.Idle)
        {
            mm.FindMatch();
            return;
        }

        NetworkManager.Singleton.GetComponent<NetworkSession>().joinMatch();
    }
}
