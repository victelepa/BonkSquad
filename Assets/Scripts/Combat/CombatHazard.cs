using UnityEngine;

// One instance owns one explosion; damage is attempted only once.
public sealed class CombatHazard : MonoBehaviour
{
    [SerializeField] private bool isMine;
    [Min(0f)] [SerializeField] private float armSeconds = 1.5f;
    [Min(1f)] [SerializeField] private float lifetime = 12f;
    [Min(.1f)] [SerializeField] private float flightSeconds = 2f;
    [Min(.1f)] [SerializeField] private float radiusInDiameters = 1.5f;
    [SerializeField] private Transform visual;

    [Header("Mortar Trajectory")]
    [SerializeField] private bool showTrajectory = true;
    [Range(8, 64)] [SerializeField] private int trajectorySegments = 32;

    [Header("Explosion VFX")]
    [SerializeField] private GameObject explosionVfxPrefab;
    [Min(.1f)] [SerializeField] private float explosionVfxLifetime = 3f;

    [Header("Mine Blink")]
    [Min(.05f)] [SerializeField] private float mineBlinkInterval = .2f;

    private EnemyWaveController run;
    private Vector3 launchPoint;
    private float createdAt;
    private float blastUntil;
    private bool exploded;

    private GameObject marker;
    private LineRenderer trajectory;
    private Material trajectoryMaterial;
    private Renderer[] mineRenderers;

    public string WarningLabel =>
        exploded ? "! BLAST" :
        !isMine ? "! MORTAR — MOVE" :
        Time.time - createdAt < armSeconds
            ? "! MINE ARMING"
            : "! ARMED MINE";

    public float Radius =>
        radiusInDiameters *
        (run != null ? run.Placement.Diameter : .8f);

    public bool Contains(Vector3 point, float clearance) =>
        PlayerMovementMath.Planar(point - transform.position).magnitude
        < Radius + clearance;

    public void ConfigurePrefab(bool mine, Transform model)
    {
        isMine = mine;
        radiusInDiameters = mine ? 1.5f : 2f;
        visual = model;
    }

    public void Initialize(EnemyWaveController owner, Vector3 origin)
    {
        run = owner;
        createdAt = Time.time;
        launchPoint = origin;

        marker = run.CreateMarker(
            isMine ? "Mine arming" : "Mortar landing zone",
            transform.position,
            Radius,
            isMine
                ? new Color(1f, .6f, .05f)
                : new Color(1f, .15f, .4f));

        if (isMine)
        {
            if (visual != null)
                mineRenderers =
                    visual.GetComponentsInChildren<Renderer>(true);
        }
        else
        {
            if (visual != null)
                visual.position = origin;

            if (showTrajectory)
                CreateTrajectory();
        }
    }
    
    private Vector3 FlightPosition(float fraction)
    {
        return Vector3.Lerp(
                   launchPoint,
                   transform.position,
                   fraction)
               + Vector3.up
               * Mathf.Sin(fraction * Mathf.PI)
               * run.Placement.Diameter
               * 6f;
    }

    private void CreateTrajectory()
    {
        Shader shader = Shader.Find("Sprites/Default");

        if (shader == null)
            shader = Shader.Find(
                "Universal Render Pipeline/Unlit");

        if (shader == null)
        {
            return;
        }

        trajectoryMaterial = new Material(shader);

        trajectory = gameObject.AddComponent<LineRenderer>();
        trajectory.sharedMaterial = trajectoryMaterial;
        trajectory.useWorldSpace = true;
        trajectory.loop = false;
        trajectory.widthMultiplier =
            Mathf.Max(.025f, run.Placement.Diameter * .06f);
        trajectory.startColor =
            new Color(1f, .25f, .45f, .7f);
        trajectory.endColor =
            new Color(1f, .25f, .45f, .25f);
        trajectory.shadowCastingMode =
            UnityEngine.Rendering.ShadowCastingMode.Off;

        int segments = Mathf.Max(8, trajectorySegments);
        trajectory.positionCount = segments + 1;

        for (int i = 0; i <= segments; i++)
        {
            float fraction = (float)i / segments;
            trajectory.SetPosition(
                i,
                FlightPosition(fraction));
        }
    }

    private void Update()
    {
        if (exploded)
        {
            if (Time.time >= blastUntil)
                Destroy(gameObject);

            return;
        }

        if (run == null || !run.IsCombatActive)
        {
            if (trajectory != null)
                trajectory.enabled = false;

            return;
        }

        if (trajectory != null)
            trajectory.enabled = true;

        float age = Time.time - createdAt;

        if (!isMine)
        {
            float fraction =
                Mathf.Clamp01(age / flightSeconds);

            if (visual != null)
                visual.position = FlightPosition(fraction);

            if (age >= flightSeconds)
                Explode();
        }
        else
        {
            if (marker != null)
            {
                marker.transform.localScale =
                    Vector3.one *
                    (age < armSeconds
                        ? .8f + .2f *
                          Mathf.PingPong(age * 3f, 1f)
                        : 1f);
            }
            
            bool visible =
                Mathf.FloorToInt(
                    age / Mathf.Max(.05f, mineBlinkInterval)
                ) % 2 == 0;

            if (mineRenderers != null)
            {
                foreach (Renderer renderer in mineRenderers)
                {
                    if (renderer != null)
                        renderer.forceRenderingOff = !visible;
                }
            }

            if (age >= lifetime)
            {
                Destroy(gameObject);
                return;
            }

            if (age >= armSeconds && InBlast())
                Explode();
        }
    }

    private bool InBlast() =>
        Contains(
            run.Player.ActivePosition,
            run.Placement.Diameter * .5f);

    private void Explode()
    {
        if (exploded)
            return;

        exploded = true;

        if (InBlast())
            run.Health.TryDamageFrom(transform.position);

        if (explosionVfxPrefab != null)
        {
            GameObject effect = Instantiate(
                explosionVfxPrefab,
                transform.position,
                Quaternion.identity);
            Destroy(
                effect,
                Mathf.Max(.1f, explosionVfxLifetime));
        }

        blastUntil = Time.time + .25f;

        if (trajectory != null)
            trajectory.enabled = false;

        if (visual != null)
            visual.gameObject.SetActive(false);

        if (marker != null)
        {
            marker.transform.localScale = Vector3.one;

            LineRenderer ring =
                marker.GetComponent<LineRenderer>();

            if (ring != null)
            {
                ring.startColor =
                    ring.endColor = Color.white;
                ring.widthMultiplier *= 3f;
            }
        }
    }

    private void OnDestroy()
    {
        if (marker != null)
            Destroy(marker);

        if (trajectoryMaterial != null)
            Destroy(trajectoryMaterial);
    }
}