using UnityEngine;

// Marks the invisible upper perimeter. Player controllers stop instead of reflecting here.
[DisallowMultipleComponent]
public sealed class AirBoundary : MonoBehaviour
{
    public Vector3 KeepInside(Vector3 position, float radius, Vector3 normal)
    {
        Bounds bounds = GetComponent<Collider>().bounds;
        const float clearance = .03f;
        if (Mathf.Abs(normal.x) > Mathf.Abs(normal.z))
            position.x = normal.x > 0f ? Mathf.Max(position.x, bounds.max.x + radius + clearance)
                : Mathf.Min(position.x, bounds.min.x - radius - clearance);
        else if (Mathf.Abs(normal.z) > .01f)
            position.z = normal.z > 0f ? Mathf.Max(position.z, bounds.max.z + radius + clearance)
                : Mathf.Min(position.z, bounds.min.z - radius - clearance);
        return position;
    }
}
