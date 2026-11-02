using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Receptor de perturbaciones acústicas o visuales en el entorno de sigilo.
    /// </summary>
    public interface IStealthAlertListener
    {
        void OnDisturbanceHeard(Vector2 soundOrigin, float radius);
    }

    /// <summary>
    /// Sistema emisor y coordinador de alertas sonoras y disturbios para la IA de guardias.
    /// </summary>
    public interface IStealthAlertSystem
    {
        void EmitNoise(Vector2 origin, float radius);
        void RegisterListener(IStealthAlertListener listener);
        void UnregisterListener(IStealthAlertListener listener);
    }
}
