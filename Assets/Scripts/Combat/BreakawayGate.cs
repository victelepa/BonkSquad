using UnityEngine;

// Horizontal block stacks open a route. Retire their scattered debris after the impact.
public sealed class BreakawayGate : MonoBehaviour
{
    private Rigidbody[] pieces;
    private Vector3[] starts;
    private float clearAt = -1f;
    private EnemyWaveController encounter;

    private void Awake()
    {
        pieces = GetComponentsInChildren<Rigidbody>(true);
        starts = new Vector3[pieces.Length];
        for (int i = 0; i < pieces.Length; i++) starts[i] = pieces[i].position;
        encounter = FindFirstObjectByType<EnemyWaveController>();
    }

    private void Update()
    {
        if (encounter == null || !encounter.IsCombatActive) return;
        if (clearAt < 0f)
        {
            for (int i = 0; i < pieces.Length; i++)
                if ((pieces[i].position - starts[i]).sqrMagnitude > 1f)
                {
                    clearAt = Time.time + 4f;
                    break;
                }
        }
        else if (Time.time >= clearAt)
        {
            gameObject.SetActive(false);
            encounter.NotifyObstacleMoved();
        }
    }

    public void ResetGate()
    {
        clearAt = -1f;
        gameObject.SetActive(true);
    }
}
