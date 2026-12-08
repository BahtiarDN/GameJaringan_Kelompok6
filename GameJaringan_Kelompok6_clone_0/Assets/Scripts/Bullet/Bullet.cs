using Unity.Netcode;
using UnityEngine;

public class Bullet : NetworkBehaviour
{
    [SerializeField] private float speed = 15f;
    [SerializeField] private int damageAmount = 10;
    [SerializeField] private float destroyTime = 3f;
    [HideInInspector] public ulong shooterClientId;
    private bool spent;

    public override void OnNetworkSpawn()
    {
        if (IsServer) Invoke(nameof(DestroyBullet), destroyTime);
    }

    public override void OnNetworkDespawn() => CancelInvoke(nameof(DestroyBullet));

    private void Update()
    {
        if (IsServer && GameManager.Playing) transform.Translate(Vector2.up * speed * Time.deltaTime);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsServer || spent || !IsSpawned || !GameManager.Playing) return;
        if (other.TryGetComponent<EnemyController>(out var enemy) && !enemy.IsDead)
        {
            spent = true;
            enemy.TakeDamage(damageAmount, shooterClientId);
        }
        else if (other.TryGetComponent<PlayerController>(out var target) &&
            target.OwnerClientId != shooterClientId && target.health.Value > 0)
        {
            spent = true;
            target.TakeDamage(1);
        }

        if (spent) DestroyBullet();
    }

    private void DestroyBullet()
    {
        if (IsServer && IsSpawned) NetworkObject.Despawn();
    }
}
