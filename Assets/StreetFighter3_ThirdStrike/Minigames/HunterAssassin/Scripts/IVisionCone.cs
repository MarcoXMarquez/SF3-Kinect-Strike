using UnityEngine;

namespace Minigame.HunterAssassin
{
    public enum VisionAlertState
    {
        Patrol,      // Amarillo suave / linterna normal
        Suspicious,  // Naranja / investigando
        AlertCombat  // Rojo intenso / disparando o persiguiendo
    }

    /// <summary>
    /// Contrato para el cono de visión procedural 2D con oclusión por raycast.
    /// </summary>
    public interface IVisionCone
    {
        bool CanSeeTarget(Vector2 targetPos, LayerMask obstacleMask, Collider2D targetCollider = null);
        void SetFacingDirection(Vector2 direction);
        void SetAlertState(VisionAlertState state);
        void SetVisible(bool visible);
    }
}
