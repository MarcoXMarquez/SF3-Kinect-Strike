using System.Collections.Generic;
using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Coordinador estático y reactivo de perturbaciones acústicas en el nivel.
    /// </summary>
    public class StealthAlertManager : MonoBehaviour, IStealthAlertSystem
    {
        private static StealthAlertManager instance;
        private readonly List<IStealthAlertListener> listeners = new List<IStealthAlertListener>();

        public static StealthAlertManager Instance => instance;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            listeners.Clear();
        }

        public void RegisterListener(IStealthAlertListener listener)
        {
            if (listener != null && !listeners.Contains(listener))
            {
                listeners.Add(listener);
            }
        }

        public void UnregisterListener(IStealthAlertListener listener)
        {
            if (listener != null)
            {
                listeners.Remove(listener);
            }
        }

        public void EmitNoise(Vector2 origin, float radius)
        {
            for (int i = listeners.Count - 1; i >= 0; i--)
            {
                if (listeners[i] != null)
                {
                    listeners[i].OnDisturbanceHeard(origin, radius);
                }
            }
        }

        /// <summary>
        /// Método estático conveniente para emitir sonido desde cualquier script.
        /// </summary>
        public static void EmitNoiseGlobal(Vector2 origin, float radius)
        {
            if (instance != null)
            {
                instance.EmitNoise(origin, radius);
            }
        }
    }
}
