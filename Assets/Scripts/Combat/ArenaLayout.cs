using UnityEngine;

// Each wave owns independent scenery while sharing the arena floor and encounter state.
public sealed class ArenaLayout : MonoBehaviour
{
    [SerializeField] private Rect[] spawnRegions;
    [SerializeField] private Vector3[] fallbackPositions;

    public void Apply(CombatPlacement placement) =>
        placement.Configure(placement.Floor, placement.Diameter, spawnRegions, fallbackPositions);
}
