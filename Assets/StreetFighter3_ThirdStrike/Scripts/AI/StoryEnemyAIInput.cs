using UnityEngine;

namespace StreetFighter3.AI
{
    public enum StoryAIDifficulty
    {
        Chapter1_Calibration,
        Chapter3_Tactical,
        Chapter6_BossAdaptive
    }

    public enum EnemyAIState
    {
        Approach,
        Spacing,
        Attack,
        Defend,
        Retreat
    }

    /// <summary>
    /// Controlador de IA táctica y adaptativa para los enemigos del Modo Historia.
    /// Implementa IFighterInput para desacoplarse por completo de DuelFighter sin afectar Versus 2P.
    /// Combina una Máquina de Estados Finitos (FSM) con lectura adaptativa de presión del jugador
    /// y perfiles de dificultad progresivos para los Capítulos I, III y VI.
    /// </summary>
    public class StoryEnemyAIInput : MonoBehaviour, IFighterInput
    {
        [Header("Perfil de IA del Capítulo")]
        [SerializeField] private StoryAIDifficulty difficulty = StoryAIDifficulty.Chapter1_Calibration;

        [Header("Rangos de Combate (Unidades 2D)")]
        [SerializeField] private float closeAttackRange = 1.05f;
        [SerializeField] private float midSpacingRange = 1.95f;
        [SerializeField] private float jumpChance = 0.08f;

        private DuelFighter selfFighter;
        private DuelFighter opponentFighter;

        // Parámetros ajustados por dificultad y/o Algoritmo Genético
        private float reactionInterval = 0.40f;
        private float baseGuardChance = 0.25f;
        private float baseAggression = 0.45f;
        private float heavyBiasGene = 0.45f;
        private float kickBiasGene = 0.50f;
        private float retreatBiasGene = 0.35f;
        private float adaptiveGain = 0.08f;
        private float attackCooldownMin = 0.55f;
        private float attackCooldownMax = 1.05f;
        private bool usingGeneticGenome = false;

        // Estado interno de FSM y adaptación
        private EnemyAIState currentState = EnemyAIState.Approach;
        private float decisionTimer = 0f;
        private float attackCooldownTimer = 0f;
        private float guardHoldTimer = 0f;
        private float crouchHoldTimer = 0f;
        private float horizontalOutput = 0f;
        private bool jumpRequested = false;

        // Lectura adaptativa de patrones del jugador
        private bool prevOpponentAttacking = false;
        private float playerPressureScore = 0f; // 0..1: aumenta si el jugador spamea ataques de cerca

        // Disparo de ataque de un solo frame
        private FighterAttackType queuedAttack = FighterAttackType.None;

        public EnemyAIState CurrentState => currentState;
        public StoryAIDifficulty Difficulty => difficulty;
        public float AdaptivePressure => playerPressureScore;

        public void Initialize(DuelFighter self, DuelFighter opponent, StoryAIDifficulty profile)
        {
            selfFighter = self;
            opponentFighter = opponent;
            ApplyDifficultyProfile(profile);
        }

        public void ApplyDifficultyProfile(StoryAIDifficulty profile)
        {
            difficulty = profile;

            switch (profile)
            {
                case StoryAIDifficulty.Chapter1_Calibration:
                    reactionInterval = 0.42f;
                    baseGuardChance = 0.25f;
                    baseAggression = 0.42f;
                    adaptiveGain = 0.06f;
                    attackCooldownMin = 0.70f;
                    attackCooldownMax = 1.20f;
                    jumpChance = 0.05f;
                    break;

                case StoryAIDifficulty.Chapter3_Tactical:
                    reactionInterval = 0.26f;
                    baseGuardChance = 0.48f;
                    baseAggression = 0.62f;
                    adaptiveGain = 0.11f;
                    attackCooldownMin = 0.45f;
                    attackCooldownMax = 0.85f;
                    jumpChance = 0.10f;
                    break;

                case StoryAIDifficulty.Chapter6_BossAdaptive:
                    reactionInterval = 0.15f;
                    baseGuardChance = 0.68f;
                    baseAggression = 0.78f;
                    adaptiveGain = 0.16f;
                    attackCooldownMin = 0.28f;
                    attackCooldownMax = 0.62f;
                    jumpChance = 0.14f;
                    break;
            }
        }

        public void ApplyGenome(FighterGenome genome)
        {
            if (genome == null) return;

            reactionInterval = genome.reactionInterval;
            baseGuardChance = genome.guardChance;
            baseAggression = genome.aggression;
            heavyBiasGene = genome.heavyBias;
            kickBiasGene = genome.kickBias;
            jumpChance = genome.jumpChance;
            retreatBiasGene = genome.retreatBias;
            usingGeneticGenome = true;
        }

        public string GetDifficultyLabel()
        {
            string baseLabel;
            switch (difficulty)
            {
                case StoryAIDifficulty.Chapter1_Calibration: baseLabel = "IA CAP. I"; break;
                case StoryAIDifficulty.Chapter3_Tactical: baseLabel = "IA CAP. III"; break;
                case StoryAIDifficulty.Chapter6_BossAdaptive: baseLabel = "IA JEFE FINAL"; break;
                default: baseLabel = "IA HISTORIA"; break;
            }

            return usingGeneticGenome
                ? baseLabel + " · " + GeneticEnemyEvolver.GetHudTelemetry()
                : baseLabel;
        }

        private void Update()
        {
            if (selfFighter == null || opponentFighter == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Consumir salto de frame anterior al iniciar un nuevo ciclo de decisión
            jumpRequested = false;

            if (attackCooldownTimer > 0f) attackCooldownTimer -= dt;
            if (guardHoldTimer > 0f) guardHoldTimer -= dt;
            if (crouchHoldTimer > 0f) crouchHoldTimer -= dt;

            // Decaimiento gradual de la memoria de presión del jugador
            playerPressureScore = Mathf.Max(0f, playerPressureScore - dt * 0.12f);

            float dx = opponentFighter.transform.position.x - selfFighter.transform.position.x;
            float dist = Mathf.Abs(dx);
            float dirToOpponent = dx >= 0f ? 1f : -1f;

            // Detección en vivo de ataques del jugador (alimenta la capa adaptativa)
            bool oppAttacking = opponentFighter.IsCurrentlyAttacking;
            if (oppAttacking && !prevOpponentAttacking && dist <= midSpacingRange)
            {
                playerPressureScore = Mathf.Clamp01(playerPressureScore + adaptiveGain);

                // Reacción inmediata de bloqueo si el jugador ataca a corta distancia
                float effectiveGuard = Mathf.Clamp01(baseGuardChance + playerPressureScore * 0.25f);
                if (dist <= closeAttackRange + 0.35f && Random.value < effectiveGuard)
                {
                    currentState = EnemyAIState.Defend;
                    guardHoldTimer = Random.Range(0.28f, 0.52f);
                    horizontalOutput = 0f;
                    prevOpponentAttacking = oppAttacking;
                    return;
                }
            }
            prevOpponentAttacking = oppAttacking;

            // Fase Enrage del Jefe Final cuando baja de 40 HP
            bool isBossEnraged = difficulty == StoryAIDifficulty.Chapter6_BossAdaptive && selfFighter.Health <= 40;
            float activeReaction = isBossEnraged ? reactionInterval * 0.78f : reactionInterval;

            decisionTimer -= dt;
            if (decisionTimer <= 0f)
            {
                decisionTimer = activeReaction * Random.Range(0.85f, 1.18f);
                EvaluateFSM(dist, dirToOpponent, oppAttacking, isBossEnraged);
            }
        }

        private void EvaluateFSM(float dist, float dirToOpponent, bool oppAttacking, bool isBossEnraged)
        {
            float effectiveAggression = Mathf.Clamp01(baseAggression + (isBossEnraged ? 0.15f : 0f));

            // 1. Si está manteniendo guardia activa
            if (guardHoldTimer > 0f)
            {
                currentState = EnemyAIState.Defend;
                horizontalOutput = 0f;
                return;
            }

            // 2. Muy lejos -> Acercarse
            if (dist > midSpacingRange)
            {
                currentState = EnemyAIState.Approach;
                horizontalOutput = dirToOpponent;
                if (Random.value < jumpChance * 0.5f)
                {
                    jumpRequested = true;
                }
                return;
            }

            // 3. Rango corto de combate -> Atacar, defender o retroceder
            if (dist <= closeAttackRange)
            {
                // Si el jugador está bloqueando mucho o atacando, ajustar táctica
                if (oppAttacking && Random.value < baseGuardChance + playerPressureScore * 0.2f)
                {
                    currentState = EnemyAIState.Defend;
                    guardHoldTimer = Random.Range(0.25f, 0.45f);
                    horizontalOutput = 0f;
                    return;
                }

                if (attackCooldownTimer <= 0f && Random.value < effectiveAggression)
                {
                    currentState = EnemyAIState.Attack;
                    horizontalOutput = 0f;
                    QueueContextualAttack(dist, isBossEnraged);
                    attackCooldownTimer = Random.Range(attackCooldownMin, attackCooldownMax) * (isBossEnraged ? 0.8f : 1f);
                    return;
                }

                // Retroceso breve para no quedarse pegado (guiado por gen retreatBias)
                if (Random.value < retreatBiasGene)
                {
                    currentState = EnemyAIState.Retreat;
                    horizontalOutput = -dirToOpponent;
                }
                else
                {
                    currentState = EnemyAIState.Spacing;
                    horizontalOutput = 0f;
                }
                return;
            }

            // 4. Rango medio (Footsies): presionar, amagar o lanzar patada larga
            float roll = Random.value;
            if (roll < 0.55f)
            {
                currentState = EnemyAIState.Approach;
                horizontalOutput = dirToOpponent;
            }
            else if (roll < 0.78f)
            {
                currentState = EnemyAIState.Spacing;
                horizontalOutput = (Random.value < 0.5f ? -dirToOpponent : 0f);
                if (Random.value < 0.22f) crouchHoldTimer = 0.25f;
            }
            else
            {
                currentState = EnemyAIState.Retreat;
                horizontalOutput = -dirToOpponent;
                if (Random.value < jumpChance) jumpRequested = true;
            }
        }

        private void QueueContextualAttack(float dist, bool isBossEnraged)
        {
            float heavyBias = usingGeneticGenome
                ? Mathf.Clamp01(heavyBiasGene + (isBossEnraged ? 0.12f : 0f))
                : (difficulty == StoryAIDifficulty.Chapter1_Calibration ? 0.25f
                    : difficulty == StoryAIDifficulty.Chapter3_Tactical ? 0.45f
                    : (isBossEnraged ? 0.65f : 0.55f));

            float kickProb = usingGeneticGenome
                ? (dist > closeAttackRange * 0.65f ? Mathf.Clamp01(kickBiasGene + 0.15f) : kickBiasGene)
                : (dist > closeAttackRange * 0.65f ? 0.65f : 0.40f);

            bool useHeavy = Random.value < heavyBias;
            bool useKick = Random.value < kickProb;

            if (useKick)
            {
                queuedAttack = useHeavy ? FighterAttackType.HeavyKick : FighterAttackType.LightKick;
            }
            else
            {
                queuedAttack = useHeavy ? FighterAttackType.HeavyPunch : FighterAttackType.LightPunch;
            }
        }

        // ============================================================
        // Implementación de IFighterInput
        // ============================================================
        public float GetHorizontalAxis() => horizontalOutput;
        public float GetHorizontalMove() => horizontalOutput;
        public bool IsCrouching() => crouchHoldTimer > 0f && guardHoldTimer <= 0f;
        public bool IsJumping() => jumpRequested;
        public bool IsBlocking() => guardHoldTimer > 0f;

        public bool IsAttacking(out FighterAttackType attackType)
        {
            attackType = queuedAttack;
            return queuedAttack != FighterAttackType.None;
        }

        public bool WasLightPunchPressed()
        {
            if (queuedAttack == FighterAttackType.LightPunch)
            {
                queuedAttack = FighterAttackType.None;
                return true;
            }
            return false;
        }

        public bool WasHeavyPunchPressed()
        {
            if (queuedAttack == FighterAttackType.HeavyPunch)
            {
                queuedAttack = FighterAttackType.None;
                return true;
            }
            return false;
        }

        public bool WasLightKickPressed()
        {
            if (queuedAttack == FighterAttackType.LightKick)
            {
                queuedAttack = FighterAttackType.None;
                return true;
            }
            return false;
        }

        public bool WasHeavyKickPressed()
        {
            if (queuedAttack == FighterAttackType.HeavyKick)
            {
                queuedAttack = FighterAttackType.None;
                return true;
            }
            return false;
        }

        public bool WasHadoukenGestureDetected() => false;
        public bool WasShoryukenGestureDetected() => false;
        public bool WasParryStanceDetected() => false;
    }
}
