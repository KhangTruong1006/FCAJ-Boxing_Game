
using Unity.Netcode;
using UnityEngine;

public class LocalPlayerIndicator : NetworkBehaviour
{
    [SerializeField] private GameObject localPlayerArrow;

    public override void OnNetworkSpawn()
    {
        if (localPlayerArrow == null)
        {
            Debug.LogWarning(
                "Local player arrow has not been assigned."
            );
            return;
        }

        localPlayerArrow.SetActive(IsOwner);
    }

    public override void OnNetworkDespawn()
    {
        if (localPlayerArrow != null)
        {
            localPlayerArrow.SetActive(false);
        }
    }
}
