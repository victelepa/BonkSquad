using UnityEngine;

// Restore loose scenery with the encounter, including independently stacked tower blocks.
public sealed class ArenaPhysicsProps : MonoBehaviour
{
    private Rigidbody[] bodies;
    private Vector3[] positions;
    private Quaternion[] rotations;
    private Vector3[] mappedPositions;
    private Quaternion[] mappedRotations;
    private EnemyWaveController encounter;
    private float nextMapCheck;

    private void Awake()
    {
        bodies = GetComponentsInChildren<Rigidbody>(true);
        positions = new Vector3[bodies.Length];
        rotations = new Quaternion[bodies.Length];
        for (int i = 0; i < bodies.Length; i++)
        {
            positions[i] = bodies[i].position;
            rotations[i] = bodies[i].rotation;
        }
        mappedPositions = (Vector3[])positions.Clone();
        mappedRotations = (Quaternion[])rotations.Clone();
        encounter = FindFirstObjectByType<EnemyWaveController>();
    }

    private void Update()
    {
        if (encounter == null || !encounter.IsCombatActive || Time.time < nextMapCheck) return;
        nextMapCheck = Time.time + .5f;
        bool moved = false;
        for (int i = 0; i < bodies.Length; i++)
            moved |= (bodies[i].position - mappedPositions[i]).sqrMagnitude > .04f
                || Quaternion.Angle(bodies[i].rotation, mappedRotations[i]) > 10f;
        if (!moved) return;
        for (int i = 0; i < bodies.Length; i++)
        {
            mappedPositions[i] = bodies[i].position;
            mappedRotations[i] = bodies[i].rotation;
        }
        encounter.NotifyObstacleMoved();
    }

    public void ResetLayout()
    {
        foreach (var gate in GetComponentsInChildren<BreakawayGate>(true)) gate.ResetGate();
        for (int i = 0; i < bodies.Length; i++)
        {
            Rigidbody body = bodies[i];
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = positions[i];
            body.rotation = rotations[i];
            body.Sleep();
        }
    }
}
