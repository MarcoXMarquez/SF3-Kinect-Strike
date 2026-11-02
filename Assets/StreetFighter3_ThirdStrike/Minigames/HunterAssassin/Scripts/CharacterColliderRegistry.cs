using System.Collections.Generic;
using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Registro estático O(1) libre de GC para identificar colliders de personajes (Jugador y Guardias)
    /// sin invocar GetComponent dentro de Update / FixedUpdate / LateUpdate.
    /// </summary>
    public static class CharacterColliderRegistry
    {
        private static readonly HashSet<int> registeredColliderIds = new HashSet<int>();

        public static void Register(Collider2D col)
        {
            if (col != null)
            {
                registeredColliderIds.Add(col.GetInstanceID());
            }
        }

        public static void Unregister(Collider2D col)
        {
            if (col != null)
            {
                registeredColliderIds.Remove(col.GetInstanceID());
            }
        }

        public static bool IsCharacter(Collider2D col)
        {
            if (col == null) return false;
            return registeredColliderIds.Contains(col.GetInstanceID());
        }
    }
}
