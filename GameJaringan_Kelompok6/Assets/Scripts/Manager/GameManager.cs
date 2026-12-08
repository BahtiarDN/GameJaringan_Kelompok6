using System;
using Unity.Netcode;
using UnityEngine;

public class GameManager : NetworkBehaviour
{
    public enum State { WaitingForPlayers, Countdown, Gameplay, GameOver, Cancelled }
    public enum SaveStatus { Waiting, Saving, Saved, Failed }

    public static GameManager Instance { get; private set; }
    public static bool Playing => Instance != null && Instance.IsSpawned && Instance.gameState.Value == State.Gameplay;

    public NetworkVariable<State> gameState = new(State.WaitingForPlayers);
    public NetworkVariable<int> Countdown = new();
    public NetworkVariable<bool> Solo = new();
    public NetworkVariable<int> FinalScore = new();
    public NetworkVariable<bool> Won = new();
    public NetworkVariable<SaveStatus> Saved = new();

    [SerializeField] private float countdownTimer = 3f;
    public event Action<State> OnGameStateChanged;
    public event Action<bool> OnGameOver;

    private bool soloRequested;
    private double countdownEnds;
    private bool clearArena;
    private ulong guestClientId;

    private void Awake() => Instance = this;

    public void Configure(bool solo) => soloRequested = solo;

    public override void OnNetworkSpawn()
    {
        gameState.OnValueChanged += StateChanged;
        if (!IsServer) return;
        Solo.Value = soloRequested;
        NetworkManager.OnClientConnectedCallback += Connected;
        NetworkManager.OnClientDisconnectCallback += Disconnected;
    }

    public override void OnNetworkDespawn()
    {
        gameState.OnValueChanged -= StateChanged;
        if (NetworkManager != null)
        {
            NetworkManager.OnClientConnectedCallback -= Connected;
            NetworkManager.OnClientDisconnectCallback -= Disconnected;
        }
    }

    private void StateChanged(State _, State value)
    {
        OnGameStateChanged?.Invoke(value);
        if (value == State.GameOver) OnGameOver?.Invoke(Won.Value);
    }

    private void Connected(ulong clientId)
    {
        if (!IsServer || gameState.Value != State.WaitingForPlayers) return;
        if (!Solo.Value)
        {
            if (clientId == NetworkManager.ServerClientId) return;
            guestClientId = clientId;
        }
        countdownEnds = NetworkManager.ServerTime.Time + countdownTimer;
        Countdown.Value = Mathf.CeilToInt(countdownTimer);
        gameState.Value = State.Countdown;
    }

    private void Disconnected(ulong clientId)
    {
        if (Solo.Value || clientId != guestClientId || gameState.Value == State.GameOver) return;
        Countdown.Value = 0;
        gameState.Value = State.Cancelled;
        clearArena = true;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer) return;
        if (Solo.Value && gameState.Value == State.WaitingForPlayers &&
            NetworkManager.ConnectedClients.ContainsKey(NetworkManager.ServerClientId))
            Connected(NetworkManager.ServerClientId);

        if (gameState.Value == State.Countdown)
        {
            Countdown.Value = Mathf.Max(0, Mathf.CeilToInt((float)(countdownEnds - NetworkManager.ServerTime.Time)));
            if (Countdown.Value == 0) gameState.Value = State.Gameplay;
        }
        if (Playing && EnemySpawner.Instance != null &&
            EnemySpawner.Instance.IsWaveCompleted && EnemySpawner.Instance.AliveCount == 0)
        {
            Finish(true);
        }
    }

    public void CheckTeamEliminated()
    {
        if (!IsServer || !Playing) return;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject != null && client.PlayerObject.TryGetComponent<PlayerController>(out var player) &&
                player.Lives.Value > 0) return;
        }
        Finish(false);
    }

    private void Finish(bool won)
    {
        FinalScore.Value = ScoreManager.Instance.currentScore.Value;
        Won.Value = won;
        gameState.Value = State.GameOver;
        clearArena = true;
    }

    private void LateUpdate()
    {
        if (!clearArena || !IsSpawned || !IsServer) return;
        clearArena = false;
        foreach (var bullet in FindObjectsByType<Bullet>(FindObjectsSortMode.None))
            if (bullet.NetworkObject.IsSpawned) bullet.NetworkObject.Despawn();
        foreach (var shot in FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None))
            if (shot.NetworkObject.IsSpawned) shot.NetworkObject.Despawn();
        foreach (var enemy in FindObjectsByType<EnemyController>(FindObjectsSortMode.None))
            if (enemy.NetworkObject.IsSpawned) enemy.DespawnSelf();
    }
}
