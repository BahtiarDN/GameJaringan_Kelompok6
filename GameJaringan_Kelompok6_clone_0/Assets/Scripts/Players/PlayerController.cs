using UnityEngine;
using Unity.Netcode;
using UnityEngine.UI;
using TMPro;

public class PlayerController : NetworkBehaviour
{
    private const int MaxHealth = 100;
    private const float ShotInterval = .2f;
    private const float SpecialCooldown = 5f;

    public NetworkVariable<int> health = new(MaxHealth);
    public NetworkVariable<int> Lives = new(3);
    public NetworkVariable<double> SpecialReadyAt = new();

    [SerializeField] private Slider healthSlider;
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private Transform firePoint;
    [SerializeField] private ParticleSystem muzzleFlashVFX;
    [SerializeField] private AudioClip shootSfx;
    [SerializeField] private AudioClip deathSfx;

    private SpriteRenderer aircraft;
    private Collider2D hull;
    private double nextServerShot;
    private double immuneUntil;
    private bool localHeld;
    private bool serverHeld;
    private float nextLocalSpecial;
    private bool Guest => OwnerClientId != NetworkManager.ServerClientId;

    private void Update()
    {
        if (!IsSpawned || !GameManager.Playing || health.Value <= 0) return;
        if (IsServer && serverHeld) TryShoot(false);
        if (!IsOwner) return;

        Vector2 direction = new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")).normalized;
        var position = transform.position + (Vector3)direction * (moveSpeed * Time.deltaTime);
        position.x = Mathf.Clamp(position.x, -PaperArena.FlightHalfWidth, PaperArena.FlightHalfWidth);
        position.y = Mathf.Clamp(position.y, -4.2f, 4.2f);
        transform.position = position;

        bool held = UnityEngine.EventSystems.EventSystem.current?.IsPointerOverGameObject() != true;
        held = held && (Input.GetButton("Fire1") || Input.GetKey(KeyCode.Space));
        if (held != localHeld)
        {
            localHeld = held;
            SetPrimaryHeldServerRpc(held);
        }
        if (Input.GetMouseButtonDown(1) && Time.unscaledTime >= nextLocalSpecial &&
            NetworkManager.ServerTime.Time >= SpecialReadyAt.Value)
        {
            nextLocalSpecial = Time.unscaledTime + .2f;
            ShootServerRpc(true);
        }
    }

    public override void OnNetworkSpawn()
    {
        aircraft = ArcadeAircraft.Apply(gameObject, Guest ? ArcadeAircraft.Amber : ArcadeAircraft.Cyan, false);
        if (healthSlider != null)
        {
            if (healthSlider.fillRect.TryGetComponent<Image>(out var fill)) fill.color = aircraft.color;
            var background = healthSlider.transform.Find("Background");
            if (background != null && background.TryGetComponent<Image>(out var track))
                track.color = new Color32(53, 40, 31, 255);
        }
        hull = GetComponent<Collider2D>();
        if (!TryGetComponent<Rigidbody2D>(out var body)) body = gameObject.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.useFullKinematicContacts = true;
        if (scoreText != null) scoreText.gameObject.SetActive(false);
        health.OnValueChanged += OnHealthChanged;
        OnHealthChanged(health.Value, health.Value);
        if (IsOwner) ReturnToFormation();
    }

    public override void OnNetworkDespawn()
    {
        health.OnValueChanged -= OnHealthChanged;
        CancelInvoke(nameof(Respawn));
    }

    private void ReturnToFormation()
    {
        transform.position = new Vector3(GameManager.Instance.Solo.Value ? 0 : Guest ? 1.2f : -1.2f, -2.7f, 0);
    }

    private void OnHealthChanged(int previous, int current)
    {
        if (healthSlider != null)
        {
            healthSlider.value = current;
            healthSlider.transform.parent.gameObject.SetActive(current > 0);
        }
        if (aircraft != null) aircraft.enabled = current > 0;
        if (hull != null) hull.enabled = current > 0;
        if (current == 0)
        {
            localHeld = false;
            serverHeld = false;
        }
        if (IsOwner && previous == 0 && current > 0) ReturnToFormation();
    }

    public void TakeDamage(int amount)
    {
        if (!IsServer || !GameManager.Playing || health.Value <= 0 || amount <= 0 ||
            NetworkManager.ServerTime.Time < immuneUntil) return;

        health.Value = Mathf.Max(0, health.Value - amount);
        if (health.Value > 0)
        {
            PlayHitEffectsClientRpc();
            return;
        }

        Lives.Value--;
        PlayDeathSfxClientRpc();
        if (Lives.Value > 0) Invoke(nameof(Respawn), 3f);
        else GameManager.Instance.CheckTeamEliminated();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.TryGetComponent<EnemyController>(out var enemy) && !enemy.IsDead) TakeDamage(1);
    }

    private void Respawn()
    {
        if (!IsServer || !GameManager.Playing || Lives.Value <= 0) return;
        immuneUntil = NetworkManager.ServerTime.Time + 1;
        health.Value = MaxHealth;
    }

    [ServerRpc]
    private void SetPrimaryHeldServerRpc(bool held)
    {
        serverHeld = held && GameManager.Playing && health.Value > 0;
        if (serverHeld) TryShoot(false);
    }

    [ServerRpc]
    private void ShootServerRpc(bool special) => TryShoot(special);

    private void TryShoot(bool special)
    {
        if (!GameManager.Playing || health.Value <= 0 || bulletPrefab == null || firePoint == null) return;
        double now = NetworkManager.ServerTime.Time;
        if (special)
        {
            if (now < SpecialReadyAt.Value) return;
            SpecialReadyAt.Value = now + SpecialCooldown;
            SpawnShot(-12);
            SpawnShot(0);
            SpawnShot(12);
        }
        else
        {
            if (now < nextServerShot) return;
            nextServerShot = now + ShotInterval;
            SpawnShot(0);
        }
        PlayShootEffectsClientRpc();
    }

    private void SpawnShot(float angle)
    {
        var rotation = firePoint.rotation * Quaternion.Euler(0, 0, angle);
        var bullet = Instantiate(bulletPrefab, firePoint.position, rotation).GetComponent<Bullet>();
        bullet.shooterClientId = OwnerClientId;
        bullet.NetworkObject.Spawn();
    }

    [ClientRpc]
    private void PlayShootEffectsClientRpc()
    {
        if (muzzleFlashVFX != null) muzzleFlashVFX.Play();
        if (shootSfx != null && SfxManager.Instance != null)
            SfxManager.Instance.PlayAtPoint(shootSfx, transform.position);
    }

    [ClientRpc]
    private void PlayHitEffectsClientRpc() => PaperEffects.Hit(aircraft);

    [ClientRpc]
    private void PlayDeathSfxClientRpc()
    {
        PaperEffects.Burst(transform.position, Guest ? ArcadeAircraft.Amber : ArcadeAircraft.Cyan);
        if (deathSfx != null && SfxManager.Instance != null)
            SfxManager.Instance.PlayAtPoint(deathSfx, transform.position);
    }
}
