using System.Collections.Generic;
using UnityEngine;

namespace StreetFighter3.AI.Steering
{
    /// <summary>
    /// Implementación del algoritmo de Flocking (Boids de Craig Reynolds) sobre ISteeringBehavior.
    /// Combina:
    /// 1. Separación (evitar colisiones con vecinos cercanos)
    /// 2. Alineación (igualar dirección/velocidad promedio de vecinos)
    /// 3. Cohesión (dirigirse al centro de masa del grupo)
    /// 4. Evasión de Obstáculos (pilares de roca para que la bandada se divida y reagrupe)
    /// 5. Seek / Flee reactivo respecto al jugador (Ryu y su Parry Pulse)
    /// </summary>
    public class FlockingBehavior : ISteeringBehavior
    {
        public string BehaviorName => "Reynolds Flocking (Separation + Alignment + Cohesion + Obstacles)";

        public float NeighborRadius { get; set; } = 2.5f;
        public float SeparationRadius { get; set; } = 0.95f;

        public bool EnableSeparation { get; set; } = true;
        public bool EnableAlignment { get; set; } = true;
        public bool EnableCohesion { get; set; } = true;

        public float SeparationWeight { get; set; } = 2.0f;
        public float AlignmentWeight { get; set; } = 1.25f;
        public float CohesionWeight { get; set; } = 1.05f;

        public float TargetSeekWeight { get; set; } = 0.72f;
        public float RepulsionWeight { get; set; } = 2.9f;
        public float RepulsionRadius { get; set; } = 3.5f;
        public float ObstacleAvoidWeight { get; set; } = 3.2f;
        public float ObstacleMargin { get; set; } = 0.55f;

        private readonly List<ISteeringAgent> swarmAgents;
        private readonly List<Rect> obstacleRects = new List<Rect>();
        private Vector2 targetPosition;
        private bool hasTarget = false;
        private bool isRepelling = false;

        public FlockingBehavior(List<ISteeringAgent> agents)
        {
            swarmAgents = agents;
        }

        public void SetObstacles(List<Rect> obstacles)
        {
            obstacleRects.Clear();
            if (obstacles == null) return;
            for (int i = 0; i < obstacles.Count; i++)
            {
                obstacleRects.Add(obstacles[i]);
            }
        }

        public void SetTarget(Vector2 position, bool active, bool repel = false)
        {
            targetPosition = position;
            hasTarget = active;
            isRepelling = repel;
        }

        public Vector2 CalculateSteering(ISteeringAgent agent)
        {
            if (agent == null || swarmAgents == null || swarmAgents.Count == 0)
            {
                return Vector2.zero;
            }

            Vector2 separationSum = Vector2.zero;
            int separationCount = 0;

            Vector2 alignmentSum = Vector2.zero;
            Vector2 cohesionSum = Vector2.zero;
            int neighborCount = 0;

            float neighborRadSq = NeighborRadius * NeighborRadius;
            float separationRadSq = SeparationRadius * SeparationRadius;

            for (int i = 0; i < swarmAgents.Count; i++)
            {
                ISteeringAgent other = swarmAgents[i];
                if (other == null || ReferenceEquals(other, agent)) continue;

                Vector2 toOther = other.Position - agent.Position;
                float distSq = toOther.sqrMagnitude;
                if (distSq <= 0.00001f || distSq > neighborRadSq) continue;

                neighborCount++;
                alignmentSum += other.Velocity;
                cohesionSum += other.Position;

                if (distSq < separationRadSq)
                {
                    float dist = Mathf.Sqrt(distSq);
                    separationSum -= (toOther / dist) / Mathf.Max(0.15f, dist);
                    separationCount++;
                }
            }

            Vector2 totalForce = Vector2.zero;

            // 1. Separación
            if (EnableSeparation && separationCount > 0)
            {
                Vector2 avgSep = separationSum / separationCount;
                if (avgSep.sqrMagnitude > 0.0001f)
                {
                    Vector2 desired = avgSep.normalized * agent.MaxSpeed;
                    Vector2 steer = Vector2.ClampMagnitude(desired - agent.Velocity, agent.MaxForce);
                    totalForce += steer * SeparationWeight;
                }
            }

            // 2. Alineación
            if (EnableAlignment && neighborCount > 0)
            {
                Vector2 avgVel = alignmentSum / neighborCount;
                if (avgVel.sqrMagnitude > 0.0001f)
                {
                    Vector2 desired = avgVel.normalized * agent.MaxSpeed;
                    Vector2 steer = Vector2.ClampMagnitude(desired - agent.Velocity, agent.MaxForce);
                    totalForce += steer * AlignmentWeight;
                }
            }

            // 3. Cohesión
            if (EnableCohesion && neighborCount > 0)
            {
                Vector2 centerOfMass = cohesionSum / neighborCount;
                Vector2 toCenter = centerOfMass - agent.Position;
                if (toCenter.sqrMagnitude > 0.0001f)
                {
                    Vector2 desired = toCenter.normalized * agent.MaxSpeed;
                    Vector2 steer = Vector2.ClampMagnitude(desired - agent.Velocity, agent.MaxForce);
                    totalForce += steer * CohesionWeight;
                }
            }

            // 4. Evasión suave de pilares de roca (la bandada se divide y vuelve a unirse)
            if (obstacleRects.Count > 0)
            {
                Vector2 pos = agent.Position;
                for (int i = 0; i < obstacleRects.Count; i++)
                {
                    Rect r = obstacleRects[i];
                    float closestX = Mathf.Clamp(pos.x, r.xMin, r.xMax);
                    float closestY = Mathf.Clamp(pos.y, r.yMin, r.yMax);
                    Vector2 away = new Vector2(pos.x - closestX, pos.y - closestY);
                    float distSq = away.sqrMagnitude;

                    if (distSq < ObstacleMargin * ObstacleMargin)
                    {
                        Vector2 pushDir;
                        if (distSq > 0.0001f)
                        {
                            pushDir = away / Mathf.Sqrt(distSq);
                        }
                        else
                        {
                            Vector2 fromCenter = pos - r.center;
                            pushDir = fromCenter.sqrMagnitude > 0.0001f ? fromCenter.normalized : Vector2.up;
                        }

                        float strength = 1f - (Mathf.Sqrt(distSq) / Mathf.Max(0.05f, ObstacleMargin));
                        Vector2 desired = pushDir * agent.MaxSpeed;
                        Vector2 steer = Vector2.ClampMagnitude(desired - agent.Velocity, agent.MaxForce);
                        totalForce += steer * (ObstacleAvoidWeight * (0.4f + strength));
                    }
                }
            }

            // 5. Fuerza reactiva hacia/desde Ryu (Seek normal o Flee durante Parry Pulse)
            if (hasTarget)
            {
                Vector2 toTarget = targetPosition - agent.Position;
                float distSq = toTarget.sqrMagnitude;
                if (distSq > 0.0001f)
                {
                    if (isRepelling)
                    {
                        if (distSq < RepulsionRadius * RepulsionRadius)
                        {
                            Vector2 desired = (-toTarget.normalized) * agent.MaxSpeed;
                            Vector2 steer = Vector2.ClampMagnitude(desired - agent.Velocity, agent.MaxForce);
                            totalForce += steer * RepulsionWeight;
                        }
                    }
                    else
                    {
                        Vector2 desired = toTarget.normalized * agent.MaxSpeed;
                        Vector2 steer = Vector2.ClampMagnitude(desired - agent.Velocity, agent.MaxForce);
                        totalForce += steer * TargetSeekWeight;
                    }
                }
            }

            return Vector2.ClampMagnitude(totalForce, agent.MaxForce * 2.5f);
        }
    }
}
