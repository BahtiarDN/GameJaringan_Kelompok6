using Unity.Netcode;
using UnityEngine;

public class ScoreManager : NetworkBehaviour
{
    public static ScoreManager Instance { get; private set; }
    public NetworkVariable<int> currentScore = new();

    private void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        if (IsServer) EnemyController.OnEnemyDeath += AddScore;
    }

    public override void OnNetworkDespawn()
    {
        EnemyController.OnEnemyDeath -= AddScore;
    }

    public void AddScore(int amount)
    {
        if (IsServer && GameManager.Playing && amount > 0)
            currentScore.Value += amount;
    }
}
