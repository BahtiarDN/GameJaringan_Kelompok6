using Unity.Netcode;
using UnityEngine;

public class ScoreManager : NetworkBehaviour
{
    public static ScoreManager Instance { get; private set; }
    public NetworkVariable<int> currentScore = new();
    public NetworkVariable<int> HostScore = new();
    public NetworkVariable<int> ClientScore = new();

    private void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        if (IsServer) EnemyController.OnEnemyDeath += AddScore;
    }

    public override void OnNetworkDespawn()
    {
        EnemyController.OnEnemyDeath -= AddScore;
    }

    private void AddScore(int amount, ulong attackerClientId)
    {
        if (!IsServer || !GameManager.Playing || amount <= 0) return;

        currentScore.Value += amount;
        if (attackerClientId == NetworkManager.ServerClientId) HostScore.Value += amount;
        else ClientScore.Value += amount;
    }
}
