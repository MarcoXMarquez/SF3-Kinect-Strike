using System.Collections.Generic;
using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Contrato desacoplado de navegación táctica por waypoints (A* + suavizado de esquinas).
    /// Permite tanto al jugador (flecha naranja curva) como a los guardias rodear muros y coberturas.
    /// </summary>
    public interface ITacticalPathfinder
    {
        bool TryFindPath(Vector2 worldStart, Vector2 worldEnd, List<Vector2> outWaypoints, bool smoothCorners = true);
        bool IsWalkableWorld(Vector2 worldPos);
        Vector2 ClampToNearestWalkable(Vector2 worldPos);
    }
}
