using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Robot Steering")]
    [Min(0f)] [SerializeField] private float turnSpeed = 14f;
    [Min(0f)] [SerializeField] private float groundAcceleration = 28f;
    [Min(0f)] [SerializeField] private float groundDeceleration = 20f;
    [Header("High-Speed Drift")]
    [Min(0f)] [SerializeField] private float driftFacingTurnSpeed = 360f;
    [Min(0f)] [SerializeField] private float driftExitBoost = 3f;

    private CharacterController controller;
    private Transform cameraTransform;
    private BonkRobotController speedSystem;
    private float verticalVelocity;
    private Vector3 planarVelocity;
    private bool carryingMomentum;
    private bool driftBoostEligible;
    private bool resolvedSideHit;
    private bool controlLocked;

    public Vector3 CurrentPlanarVelocity => planarVelocity;
    public PlayerSpeedSettings SpeedSettings => speedSystem != null ? speedSystem.SpeedSettings : PlayerSpeedSettings.Default;

    public void Configure(BonkRobotController owner) => speedSystem = owner;

    public void StopForSnare()
    {
        planarVelocity = Vector3.zero;
        carryingMomentum = false;
        driftBoostEligible = false;
    }

    public void ApplyKnockback(Vector3 direction, float strength)
    {
        if (speedSystem != null && speedSystem.IsAirBoundaryFalling) return;
        planarVelocity = PlayerMovementMath.KnockbackVelocity(planarVelocity, direction, strength, SpeedSettings.MaximumSpeed);
        carryingMomentum = true;
        driftBoostEligible = false;
    }

    public void SetControlLocked(bool locked)
    {
        controlLocked = locked;
        if (!locked) return;
        planarVelocity = Vector3.zero;
        carryingMomentum = false;
        driftBoostEligible = false;
        resolvedSideHit = false;
    }

    public void Teleport(Vector3 position, Quaternion rotation)
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        bool wasEnabled = controller.enabled;
        controller.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        controller.enabled = wasEnabled;
    }

    public void EnterStandingMode(Vector3 inheritedVelocity)
    {
        planarVelocity = PlayerMovementMath.Planar(inheritedVelocity);
        carryingMomentum = planarVelocity.magnitude > SpeedSettings.RobotBaseSpeed;
        driftBoostEligible = carryingMomentum;
        verticalVelocity = -2f;
    }

    public Vector3 GetBallLaunchVelocity()
    {
        if (!driftBoostEligible || planarVelocity.magnitude <= SpeedSettings.RobotBaseSpeed)
            return planarVelocity;

        Vector3 heading = PlayerMovementMath.Planar(transform.forward).normalized;
        if (heading.sqrMagnitude < 0.0001f) heading = planarVelocity.normalized;
        float launchSpeed = Mathf.Min(SpeedSettings.MaximumSpeed,
            planarVelocity.magnitude + driftExitBoost);
        return heading * launchSpeed;
    }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (Camera.main != null) cameraTransform = Camera.main.transform;
        if (speedSystem == null) speedSystem = GetComponentInParent<BonkRobotController>();
    }

    private void Update()
    {
        if (speedSystem != null && speedSystem.IsAirBoundaryFalling)
        {
            planarVelocity = Vector3.zero;
            carryingMomentum = driftBoostEligible = false;
            verticalVelocity = Mathf.Min(verticalVelocity, -2f) + Physics.gravity.y * Time.deltaTime;
            controller.Move(Vector3.up * verticalVelocity * Time.deltaTime);
            if (controller.isGrounded) speedSystem.EndAirBoundaryFall();
            return;
        }
        if (speedSystem != null && (speedSystem.IsEncounterLocked || speedSystem.IsSnared)) return;
        if (controlLocked && (speedSystem == null || !speedSystem.IsKnockedBack))
        {
            // Gravity continues, but no horizontal movement or facing change is allowed.
            planarVelocity = Vector3.zero;
            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            verticalVelocity += Physics.gravity.y * Time.deltaTime;
            controller.Move(Vector3.up * verticalVelocity * Time.deltaTime);
            return;
        }
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        Vector3 inputDirection = speedSystem != null && speedSystem.IsKnockedBack
            ? Vector3.zero : PlayerMovementMath.ReadInputDirection(cameraTransform);
        float speed = planarVelocity.magnitude;
        if (speed > SpeedSettings.RobotBaseSpeed) carryingMomentum = true;
        bool wasCarryingMomentum = carryingMomentum;
        if (carryingMomentum)
        {
            // Braking changes speed only; the robot can face a new direction while
            // its inherited travel direction continues until the next form switch.
            speed = SpeedSettings.DecelerateRobot(speed, Time.deltaTime);
            planarVelocity = planarVelocity.normalized * speed;
            if (speed <= SpeedSettings.RobotBaseSpeed)
            {
                carryingMomentum = false;
                driftBoostEligible = false;
            }
        }
        else
        {
            planarVelocity = Vector3.MoveTowards(planarVelocity,
                inputDirection * SpeedSettings.RobotBaseSpeed,
                (inputDirection.sqrMagnitude > 0f ? groundAcceleration : groundDeceleration) * Time.deltaTime);
        }

        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += Physics.gravity.y * Time.deltaTime;
        resolvedSideHit = false;
        // OnControllerColliderHit runs inside Move and updates planarVelocity.
        // Do not replace the reflected velocity with controller.velocity afterward.
        controller.Move((planarVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);

        if (wasCarryingMomentum && speed > SpeedSettings.RobotBaseSpeed &&
            inputDirection.sqrMagnitude > 0f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(inputDirection), driftFacingTurnSpeed * Time.deltaTime);
        }
        else if (inputDirection.sqrMagnitude > 0f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(inputDirection), turnSpeed * Time.deltaTime);
        }
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.collider.GetComponentInParent<AirBoundary>() != null)
        {
            planarVelocity = Vector3.zero;
            carryingMomentum = driftBoostEligible = false;
            verticalVelocity = Mathf.Min(verticalVelocity, -2f);
            resolvedSideHit = true;
            speedSystem?.BeginAirBoundaryFall();
            return;
        }
        if (speedSystem != null && speedSystem.IsAirBoundaryFalling) return;
        if (controlLocked && (speedSystem == null || !speedSystem.IsKnockedBack)) return;
        hit.collider.GetComponentInParent<EnemyBumper>()?.ContactPlayer(GetComponentInParent<PlayerHealth>());
        // Mesh-floor contacts can have small sideways normals at triangle edges.
        // Walkable ground must not reflect momentum as if the robot hit a wall.
        if (hit.normal.y > 0f && hit.normal.y >= Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad)) return;
        Vector3 normal = PlayerMovementMath.Planar(hit.normal);
        if (normal.sqrMagnitude < 0.0001f || Vector3.Dot(planarVelocity, normal) >= 0f) return;
        // CharacterController can report several contacts during one Move. Resolve
        // only the first blocking surface to avoid reflecting the same impact twice.
        if (resolvedSideHit) return;
        resolvedSideHit = true;
        planarVelocity = PlayerMovementMath.ReflectPlanar(planarVelocity, normal);
        carryingMomentum = true;
    }
}
