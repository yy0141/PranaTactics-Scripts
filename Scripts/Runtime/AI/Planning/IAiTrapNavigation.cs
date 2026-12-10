using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.AI.Solo
{
    internal interface IAiTrapNavigation
    {
        IReadOnlyList<Vector2Int> GetTrapNeighbors(Vector2Int coordinate);
        bool CanStep(Vector2Int from, Vector2Int to, int maximumClimbHeight);
        int GetFloor(Vector2Int coordinate);
        Vector3 GetWorldPosition(Vector2Int coordinate);
    }
}
