using System;
using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Contrato para cualquier entidad que puede ser objetivo de asesinato o combate en el modo Hunter Assassin.
    /// </summary>
    public interface IHunterTarget
    {
        bool IsAlive { get; }
        Vector2 Position { get; }
        Transform TargetTransform { get; }

        /// <summary>
        /// Ejecuta un derribo o asesinato sigiloso instantáneo desde la espalda o flanco.
        /// </summary>
        void TakeAssassination();

        /// <summary>
        /// Recibe daño por impacto o proyectil.
        /// </summary>
        void TakeDamage(int damage);

        /// <summary>
        /// Evento invocado cuando el objetivo es eliminado.
        /// </summary>
        event Action<IHunterTarget> OnEliminated;
    }
}
