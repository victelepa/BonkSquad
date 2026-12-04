using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public enum MinionPatrolAxis { Horizontal, Vertical, DiagonalUp, DiagonalDown }

public enum EnemyHitResult { Rejected, Damaged, Defeated }

// Size selects the shared player-speed threshold; hit points count qualifying impacts.
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public class EnemyBumper : MonoBehaviour
{
    [Header("Enemy Size")]
    [Tooltip("Checked = small enemy, unchecked = large enemy. Only the ball can defeat enemies at the matching speed threshold.")]
    [FormerlySerializedAs("destroyedByBall")]
    [SerializeField] private bool isSmallEnemy;
    public bool IsSmallEnemy => isSmallEnemy;

    [Header("Wandering")]
    [Min(0f)]
    [SerializeField] private float moveSpeed = 1f;
    [Tooltip("Seconds between random changes of direction.")]
    [SerializeField] private Vector2 directionChangeInterval = new Vector2(2f, 5f);
    [Tooltip("Allowed center positions on the X/Z plane, inside the arena walls.")]
    [SerializeField] private Vector2 arenaMin = new Vector2(-22f, -22f);
    [SerializeField] private Vector2 arenaMax = new Vector2(22f, 22f);

    private readonly RaycastHit[] obstacleHits = new RaycastHit[16];
    private Rigidbody body;
    private CapsuleCollider capsule;
    private Vector3 direction;
    private float nextDirectionChange;
    [Header("Predictable minion patrol")]
    [SerializeField] private bool useStraightPatrol;
    [SerializeField] private MinionPatrolAxis patrolAxis;
    [Min(0f)] [SerializeField] private float reversalPause = .2f;
    private float patrolResumeAt;
    public bool UsesStraightPatrol => useStraightPatrol;
    public Vector3 PatrolDirection => direction;
    public string PatrolArrow => !useStraightPatrol ? "" : Mathf.Abs(direction.z) < .1f ? (direction.x > 0 ? "→" : "←") :
        Mathf.Abs(direction.x) < .1f ? (direction.z > 0 ? "↑" : "↓") : direction.x > 0 ? (direction.z > 0 ? "↗" : "↘") : (direction.z > 0 ? "↖" : "↙");
    public void ConfigurePatrol(MinionPatrolAxis axis)
    {
        useStraightPatrol = true; patrolAxis = axis; patrolResumeAt = 0f;
        direction = axis == MinionPatrolAxis.Horizontal ? Vector3.right : axis == MinionPatrolAxis.Vertical ? Vector3.forward :
            axis == MinionPatrolAxis.DiagonalUp ? new Vector3(1, 0, 1).normalized : new Vector3(1, 0, -1).normalized;
    }
    private void ReversePatrol()
    {
        direction = -direction;
        patrolResumeAt = Time.time + reversalPause;
    }
    [Header("Combat")]
    [Min(1)] [SerializeField] private int maximumHitPoints = 1;
    [SerializeField] private bool contactDamage;
    [SerializeField] private bool showHealthBar;
    [Header("Hit Feedback")]
    [Min(0f)] [SerializeField] private float hitWhiteSeconds = .1f;
    [Min(0f)] [SerializeField] private float hitSquashSeconds = .22f;
    [Range(0f, .5f)] [SerializeField] private float hitSquashAmount = .3f;
    public int HitPoints { get; private set; }
    public int MaximumHitPoints => maximumHitPoints;
    public float MoveSpeed => moveSpeed;
    public void SetMoveSpeed(float speed) => moveSpeed = Mathf.Max(0f, speed);
    public bool ShowHealthBar => showHealthBar;
    public bool IsHitFlashing => Time.time < hitFlashUntil;
    public bool IsDefeated => isDefeated;
    public bool IsBasicMinion => contactDamage && maximumHitPoints == 1;
    public EnemyWaveController Encounter { get; private set; }
    public event System.Action<EnemyBumper> HealthChanged;
    public event System.Action<EnemyBumper> Defeated;
    private bool isDefeated;
    private float hitFlashUntil;
    private float hitVisualStartedAt;
    private bool hitVisualActive;
    private bool destroyAfterHitVisual;
    private const float DeathDisappearSeconds = .08f;
    private readonly List<HitSurface> hitSurfaces = new List<HitSurface>();
    private readonly List<HitShape> hitShapes = new List<HitShape>();
    private static Material deathParticleMaterial;

    private sealed class HitSurface
    {
        public Renderer renderer;
        public int slot, colorProperty;
        public Color baseColor;
        public readonly MaterialPropertyBlock original = new MaterialPropertyBlock();
        public readonly MaterialPropertyBlock working = new MaterialPropertyBlock();
    }

    private sealed class HitShape
    {
        public Transform transform;
        public Vector3 baseScale;
    }

    public void ConfigureCombat(int hitPoints, bool small, float wanderingSpeed, bool damagesOnContact,
        Vector2 minimum, Vector2 maximum)
    {
        maximumHitPoints = Mathf.Max(1, hitPoints);
        HitPoints = maximumHitPoints;
        isSmallEnemy = small;
        moveSpeed = wanderingSpeed;
        contactDamage = damagesOnContact;
        showHealthBar = true;
        arenaMin = minimum;
        arenaMax = maximum;
    }

    public void Bind(EnemyWaveController encounter)
    {
        Encounter = encounter;
        if (encounter == null) return;
        arenaMin = encounter.Placement.ArenaMin;
        arenaMax = encounter.Placement.ArenaMax;
    }

    public void SetPatrolArea(Vector3 center, Vector2 halfExtents)
    {
        Vector2 point = new Vector2(center.x, center.z);
        arenaMin = Vector2.Max(arenaMin, point - halfExtents);
        arenaMax = Vector2.Min(arenaMax, point + halfExtents);
    }

    public void ContactPlayer(PlayerHealth health)
    {
        if (!contactDamage || isDefeated || health == null || (Encounter != null && !Encounter.IsCombatActive)) return;
        BonkRobotController player = health.GetComponent<BonkRobotController>();
        if (player != null && player.IsBallForm) return; // The ball is safe from minion contact, not explosions.
        health.TryDamageFrom(transform.position);
    }

    private void OnCollisionStay(Collision collision)
    {
        // Ball contacts are handled after its speed-qualified hit has been resolved.
        if (collision.collider.GetComponentInParent<BouncingBallController>() == null)
            ContactPlayer(collision.collider.GetComponentInParent<PlayerHealth>());
    }

    private void Awake()
    {
        HitPoints = Mathf.Max(1, maximumHitPoints);
        body = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.constraints = RigidbodyConstraints.FreezeRotation;
        CacheHitVisuals();
    }

    private void CacheHitVisuals()
    {
        int baseColor = Shader.PropertyToID("_BaseColor");
        int legacyColor = Shader.PropertyToID("_Color");
        var shaped = new HashSet<Transform>();
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
            if (renderer.transform != transform && shaped.Add(renderer.transform))
                hitShapes.Add(new HitShape { transform = renderer.transform, baseScale = renderer.transform.localScale });
            Material[] materials = renderer.sharedMaterials;
            for (int slot = 0; slot < materials.Length; slot++)
            {
                Material material = materials[slot];
                if (material == null) continue;
                int property = material.HasProperty(baseColor) ? baseColor
                    : material.HasProperty(legacyColor) ? legacyColor : -1;
                if (property < 0) continue;
                hitSurfaces.Add(new HitSurface {
                    renderer = renderer, slot = slot, colorProperty = property,
                    baseColor = material.GetColor(property)
                });
            }
        }
    }

    private void PlayHitVisual()
    {
        if (!hitVisualActive)
        {
            foreach (HitSurface surface in hitSurfaces)
            {
                if (surface.renderer == null) continue;
                surface.renderer.GetPropertyBlock(surface.original, surface.slot);
                if (surface.original.HasProperty(surface.colorProperty))
                    surface.baseColor = surface.original.GetColor(surface.colorProperty);
            }
        }
        hitVisualStartedAt = Time.unscaledTime;
        hitVisualActive = true;
        UpdateHitVisual(0f);
    }

    private void Update()
    {
        if (!hitVisualActive) return;
        float elapsed = Time.unscaledTime - hitVisualStartedAt;
        if (elapsed >= (destroyAfterHitVisual ? DeathDisappearSeconds : Mathf.Max(hitWhiteSeconds, hitSquashSeconds)))
        {
            if (destroyAfterHitVisual) Destroy(gameObject);
            else RestoreHitVisual();
            return;
        }
        UpdateHitVisual(elapsed);
    }

    private void UpdateHitVisual(float elapsed)
    {
        float white = hitWhiteSeconds > 0f ? 1f - Mathf.Clamp01(elapsed / hitWhiteSeconds) : 0f;
        float t = hitSquashSeconds > 0f ? Mathf.Clamp01(elapsed / hitSquashSeconds) : 1f;
        float squash = Mathf.Cos(t * Mathf.PI * 2f) * (1f - t) * hitSquashAmount;
        Vector3 scale = new Vector3(1f + squash * .6f, 1f - squash, 1f + squash * .6f);
        foreach (HitShape shape in hitShapes)
            if (shape.transform != null) shape.transform.localScale = Vector3.Scale(shape.baseScale, scale);
        foreach (HitSurface surface in hitSurfaces)
        {
            if (surface.renderer == null) continue;
            surface.renderer.GetPropertyBlock(surface.working, surface.slot);
            surface.working.SetColor(surface.colorProperty, Color.Lerp(surface.baseColor, Color.white, white));
            surface.renderer.SetPropertyBlock(surface.working, surface.slot);
        }
    }

    private void RestoreHitVisual()
    {
        if (!hitVisualActive) return;
        hitVisualActive = false;
        foreach (HitShape shape in hitShapes)
            if (shape.transform != null) shape.transform.localScale = shape.baseScale;
        foreach (HitSurface surface in hitSurfaces)
            if (surface.renderer != null) surface.renderer.SetPropertyBlock(surface.original, surface.slot);
    }

    private void SpawnDeathParticles()
    {
        if (deathParticleMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) return;

            var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false)
            {
                name = "Enemy death particle dot",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                float radius = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - radius) * 5f)));
            }
            texture.Apply(false, true);
            deathParticleMaterial = new Material(shader)
            {
                name = "Enemy death particles",
                mainTexture = texture,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        Vector3 scale = transform.lossyScale;
        float radiusWorld = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        Color color = hitSurfaces.Count > 0 ? hitSurfaces[0].baseColor : Color.white;
        var effect = new GameObject("Enemy death particles");
        effect.SetActive(false);
        effect.transform.position = transform.TransformPoint(capsule.center);
        ParticleSystem particles = effect.AddComponent<ParticleSystem>();
        var main = particles.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = .1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.35f, .65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(radiusWorld * .12f, radiusWorld * .28f);
        main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, .55f));
        main.gravityModifier = .7f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.useUnscaledTime = true;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var emission = particles.emission;
        emission.rateOverTime = 0f;
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = Mathf.Max(.05f, radiusWorld * .3f);
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .3f), new GradientAlphaKey(0f, 1f) });
        var colorOverLifetime = particles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        colorOverLifetime.color = fade;

        var particleRenderer = effect.GetComponent<ParticleSystemRenderer>();
        particleRenderer.sharedMaterial = deathParticleMaterial;
        effect.SetActive(true);
        particles.Play();
        particles.Emit(IsBasicMinion ? 18 : 28);
    }

    private void OnDisable() => RestoreHitVisual();

    private void OnEnable()
    {
        if (useStraightPatrol) ConfigurePatrol(patrolAxis); else ChooseDirection();
    }

    private void ChooseDirection()
    {
        float angle = Random.Range(0f, Mathf.PI * 2f);
        direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        nextDirectionChange = Time.time + Random.Range(
            Mathf.Max(0.1f, directionChangeInterval.x),
            Mathf.Max(0.1f, directionChangeInterval.x, directionChangeInterval.y));
    }

    private void FixedUpdate()
    {
        if (isDefeated || (Encounter != null && !Encounter.IsCombatActive) || moveSpeed <= 0f)
        {
            return;
        }

        if (useStraightPatrol && Time.time < patrolResumeAt) return;
        if (!useStraightPatrol && Time.time >= nextDirectionChange)
        {
            ChooseDirection();
        }

        float distance = moveSpeed * Time.fixedDeltaTime;
        Vector3 destination = body.position + direction * distance;
        if (useStraightPatrol && (destination.x < arenaMin.x || destination.x > arenaMax.x || destination.z < arenaMin.y || destination.z > arenaMax.y))
        {
            ReversePatrol(); return;
        }
        if (destination.x < arenaMin.x || destination.x > arenaMax.x)
            direction.x = -direction.x;
        if (destination.z < arenaMin.y || destination.z > arenaMax.y)
            direction.z = -direction.z;
        
        Vector3 scale = transform.lossyScale;
        float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfSegment = Mathf.Max(0f, capsule.height * Mathf.Abs(scale.y) * 0.5f - radius);
        Vector3 center = transform.TransformPoint(capsule.center) + Vector3.up * 0.05f;
        int count = Physics.CapsuleCastNonAlloc(
            center + Vector3.up * halfSegment, center - Vector3.up * halfSegment,
            radius, direction, obstacleHits, distance + 0.15f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (obstacleHits[i].collider.attachedRigidbody == body)
                continue;

            if (useStraightPatrol) ReversePatrol(); else ChooseDirection();
            return;
        }

        body.MovePosition(body.position + direction * distance);
    }
    
    // Compatibility wrapper for existing callers; true still means the enemy was destroyed.
    public bool TryDefeatFromBall(float incomingPlayerSpeed, PlayerSpeedSettings settings)
        => TryHitFromBall(incomingPlayerSpeed, settings) == EnemyHitResult.Defeated;

    public EnemyHitResult TryHitFromBall(float incomingPlayerSpeed, PlayerSpeedSettings settings, int damage = 1)
    {
        if (isDefeated) return EnemyHitResult.Defeated;
        if ((Encounter != null && !Encounter.IsCombatActive) ||
            !settings.CanKill(incomingPlayerSpeed, isSmallEnemy)) return EnemyHitResult.Rejected;
        return ApplyDamage(damage);
    }

    internal void TryCrush()
    {
        if (!isDefeated && Encounter != null && Encounter.IsCombatActive)
            ApplyDamage(HitPoints);
    }

    private EnemyHitResult ApplyDamage(int damage)
    {
        HitPoints = Mathf.Max(0, HitPoints - Mathf.Max(1, damage));
        hitFlashUntil = Time.time + .18f;
        PlayHitVisual();
        HealthChanged?.Invoke(this);
        if (HitPoints > 0) return EnemyHitResult.Damaged;
        isDefeated = true;
        SpawnDeathParticles();
        foreach (Collider enemyCollider in GetComponentsInChildren<Collider>()) enemyCollider.enabled = false;
        Defeated?.Invoke(this);
        destroyAfterHitVisual = true;
        if (Mathf.Max(hitWhiteSeconds, hitSquashSeconds) <= 0f) Destroy(gameObject);
        return EnemyHitResult.Defeated;
    }
}
