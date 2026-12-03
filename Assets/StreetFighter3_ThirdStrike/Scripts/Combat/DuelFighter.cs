using System.Collections.Generic;
using UnityEngine;

public class DuelFighter : MonoBehaviour
{
    public DuelFighter opponent;
    public IFighterInput inputProvider;
    public int Health { get; private set; }
    public string FighterDisplayName { get; private set; } = "FIGHTER";
    public bool IsCurrentlyAttacking => attack >= 0;
    public bool IsCurrentlyBlocking => guarding;
    private JapanDuel duel;
    private bool first, crouching, guarding, spentHit, finished, attackWasCrouching, wasGrounded = true;
    private Rigidbody2D body;
    private BoxCollider2D pushbox, attackBox;
    private readonly List<BoxCollider2D> hurtboxes = new List<BoxCollider2D>();
    private readonly Dictionary<string, Sprite[]> frames = new Dictionary<string, Sprite[]>();
    private readonly Dictionary<string, int> motionLoopStart = new Dictionary<string, int>();
    private readonly Collider2D[] contacts = new Collider2D[16];
    private SpriteRenderer visual;
    private AudioSource sfxSource;
    private AudioSource voiceSource;
    private AudioClip[] hitClips;
    private AudioClip swingLightClip, swingHeavyClip;
    private AudioClip blockLightClip, blockHeavyClip;
    private AudioClip jumpClip, landClip, koClip;
    private AudioClip voiceAttackLight, voiceAttackHeavy, voiceHurtLight, voiceHurtHeavy, voiceKo;
    private string motion = "";
    private float motionTime, attackTime, stun, move;
    private int facing, attack = -1;
    private const float AttackDuration = 0.55f;
    private const float JumpSpeed = 7.5f;
    private static readonly string[] AttackMotionNames = { "light_punch", "heavy_punch", "light_kick", "heavy_kick" };
    private static readonly KeyCode[] KenAttacksPrimary = { KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.O };
    private static readonly KeyCode[] KenAttacksSecondary = { KeyCode.F, KeyCode.H, KeyCode.V, KeyCode.B };
    private static readonly KeyCode[] RyuAttacks = { KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad4, KeyCode.Keypad5 };
    private static readonly KeyCode[] RyuAlternates = { KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0 };
    private bool Grounded => body.position.y <= duel.FloorY + 0.035f && body.linearVelocity.y <= 0.1f;

    public void Initialize(JapanDuel arena, DuelRoster.Motion[] motions, bool playerOne, string customDisplayName = null, string customVoicePrefix = null)
    {
        duel = arena;
        first = playerOne;
        FighterDisplayName = string.IsNullOrEmpty(customDisplayName) ? (playerOne ? "KEN" : "RYU") : customDisplayName;
        foreach (var item in motions)
        {
            frames[item.name] = item.frames;
            motionLoopStart[item.name] = Mathf.Max(0, item.loopStartFrame);
        }
        body = gameObject.AddComponent<Rigidbody2D>();
        body.gravityScale = 3;
        body.freezeRotation = true;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        pushbox = gameObject.AddComponent<BoxCollider2D>();
        pushbox.size = new Vector2(0.38f, 0.9f);
        pushbox.offset = new Vector2(0, 0.46f);
        visual = new GameObject("Visuals").AddComponent<SpriteRenderer>();
        visual.transform.SetParent(transform, false);
        visual.sortingLayerName = "Fighters";
        visual.sortingOrder = 10;
        foreach (string region in new[] { "Head", "Torso", "Legs" })
        {
            var box = NewBox("Hurtbox_" + region);
            var hurt = box.gameObject.AddComponent<FighterHurtbox>();
            hurt.owner = gameObject;
            hurt.onHitReceived += ReceiveHit;
            hurtboxes.Add(box);
        }
        attackBox = NewBox("Hitbox_Attack");
        attackBox.enabled = false;
        InitializeAudio(customVoicePrefix);
    }

    private void InitializeAudio(string customVoicePrefix = null)
    {
        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        sfxSource.spatialBlend = 0f;

        voiceSource = gameObject.AddComponent<AudioSource>();
        voiceSource.playOnAwake = false;
        voiceSource.spatialBlend = 0f;

        const string root = "Audio/Combat/";
        hitClips = new[]
        {
            Resources.Load<AudioClip>(root + "Hit_Punch_Light"),
            Resources.Load<AudioClip>(root + "Hit_Punch_Heavy"),
            Resources.Load<AudioClip>(root + "Hit_Kick_Light"),
            Resources.Load<AudioClip>(root + "Hit_Kick_Heavy"),
        };
        swingLightClip = Resources.Load<AudioClip>(root + "Swoosh_Swing_Light");
        swingHeavyClip = Resources.Load<AudioClip>(root + "Swoosh_Swing_Heavy");
        blockLightClip = Resources.Load<AudioClip>(root + "Guard_Block_Light");
        blockHeavyClip = Resources.Load<AudioClip>(root + "Guard_Block_Heavy");
        jumpClip = Resources.Load<AudioClip>(root + "Jump_Takeoff");
        landClip = Resources.Load<AudioClip>(root + "Ground_Landing");
        koClip = Resources.Load<AudioClip>(root + "K_O_Victory");

        string voicePrefix = !string.IsNullOrEmpty(customVoicePrefix)
            ? customVoicePrefix
            : (gameObject.name.Contains("Ken") || first ? "Ken_" : "Ryu_");
        voiceAttackLight = Resources.Load<AudioClip>(root + voicePrefix + "Attack_Light") ?? Resources.Load<AudioClip>(root + "Ken_Attack_Light");
        voiceAttackHeavy = Resources.Load<AudioClip>(root + voicePrefix + "Attack_Heavy") ?? Resources.Load<AudioClip>(root + "Ken_Attack_Heavy");
        voiceHurtLight = Resources.Load<AudioClip>(root + voicePrefix + "Hurt_Light") ?? Resources.Load<AudioClip>(root + "Ken_Hurt_Light");
        voiceHurtHeavy = Resources.Load<AudioClip>(root + voicePrefix + "Hurt_Heavy") ?? Resources.Load<AudioClip>(root + "Ken_Hurt_Heavy");
        voiceKo = Resources.Load<AudioClip>(root + voicePrefix + "KO") ?? Resources.Load<AudioClip>(root + "Ken_KO");
    }

    private void PlaySfx(AudioClip clip, float volume = 0.9f)
    {
        if (sfxSource != null && clip != null) sfxSource.PlayOneShot(clip, volume);
    }

    private void PlayVoice(AudioClip clip, float volume = 0.75f)
    {
        if (voiceSource == null || clip == null) return;
        voiceSource.Stop();
        voiceSource.clip = clip;
        voiceSource.volume = volume;
        voiceSource.Play();
    }

    private void TriggerJump()
    {
        body.linearVelocity = new Vector2(body.linearVelocity.x, JumpSpeed);
        PlaySfx(jumpClip, 0.55f);
    }

    private BoxCollider2D NewBox(string boxName)
    {
        var child = new GameObject(boxName);
        child.transform.SetParent(transform, false);
        var box = child.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        return box;
    }

    public void ResetFighter(float x)
    {
        Health = 100;
        body.position = new Vector2(x, duel.FloorY + 0.02f);
        body.linearVelocity = Vector2.zero;
        facing = first ? 1 : -1;
        attack = -1;
        attackTime = 0;
        stun = 0;
        move = 0;
        finished = crouching = guarding = attackWasCrouching = false;
        wasGrounded = true;
        attackBox.enabled = false;
        foreach (var box in hurtboxes) box.enabled = true;
        Play("idle_stance", true);
        UpdateBoxes();
        Animate(true);
    }

    private void Update()
    {
        if (duel == null) return;
        motionTime += Time.deltaTime;
        stun = Mathf.Max(0, stun - Time.deltaTime);
        if (finished) { Animate(false); return; }
        if (!duel.Fighting) { move = 0; Animate(true); return; }
        bool groundedNow = Grounded;
        if (!wasGrounded && groundedNow)
        {
            PlaySfx(landClip, 0.45f);
        }
        wasGrounded = groundedNow;
        if (attack < 0 && opponent != null) facing = opponent.transform.position.x >= transform.position.x ? 1 : -1;
        if (attack >= 0)
        {
            attackTime += Time.deltaTime;
            attackBox.enabled = !spentHit && attackTime >= 0.13f && attackTime <= 0.28f && stun <= 0;
            if (attackTime >= AttackDuration) { attack = -1; attackBox.enabled = false; }
        }
        if (stun <= 0 && attack < 0)
        {
            if (inputProvider != null)
            {
                // Entrada desacoplada (IA del Modo Historia para P1, o Kinect/ML para P2)
                move = inputProvider.GetHorizontalAxis();
                crouching = Grounded && inputProvider.IsCrouching();
                guarding = Grounded && inputProvider.IsBlocking();
                if (Grounded && !crouching && !guarding && inputProvider.IsJumping())
                    TriggerJump();

                if (!guarding)
                {
                    if (inputProvider.WasLightPunchPressed()) BeginAttack(0);
                    else if (inputProvider.WasHeavyPunchPressed()) BeginAttack(1);
                    else if (inputProvider.WasLightKickPressed()) BeginAttack(2);
                    else if (inputProvider.WasHeavyKickPressed()) BeginAttack(3);
                }
            }
            else if (first)
            {
                // Jugador 1 (Ken) en Versus 2P: EXCLUSIVAMENTE WASD
                bool right = Input.GetKey(KeyCode.D);
                bool left = Input.GetKey(KeyCode.A);
                move = (right ? 1 : 0) - (left ? 1 : 0);
                crouching = Grounded && Input.GetKey(KeyCode.S);
                guarding = Grounded && (Input.GetKey(KeyCode.G) || Input.GetKey(KeyCode.P));
                if (Grounded && !crouching && !guarding && Input.GetKeyDown(KeyCode.W))
                    TriggerJump();

                if (!guarding)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (Input.GetKeyDown(KenAttacksPrimary[i]) || Input.GetKeyDown(KenAttacksSecondary[i]))
                        {
                            BeginAttack(i);
                            break;
                        }
                    }
                    if (attack < 0 && (Input.GetKeyDown(KeyCode.U) || Input.GetKeyDown(KeyCode.I)))
                    {
                        BeginAttack(Input.GetKeyDown(KeyCode.U) ? 0 : 1);
                    }
                }
            }
            else
            {
                // Fallback directo Jugador 2 (Ryu): EXCLUSIVAMENTE Flechas y Teclado Numérico
                move = (Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
                crouching = Grounded && Input.GetKey(KeyCode.DownArrow);
                guarding = Grounded && (Input.GetKey(KeyCode.RightShift) || Input.GetKey(KeyCode.Keypad0));
                if (Grounded && !crouching && !guarding && Input.GetKeyDown(KeyCode.UpArrow))
                    TriggerJump();

                if (!guarding)
                {
                    for (int i = 0; i < RyuAttacks.Length; i++)
                    {
                        if (Input.GetKeyDown(RyuAttacks[i]) || Input.GetKeyDown(RyuAlternates[i]))
                        {
                            BeginAttack(i);
                            break;
                        }
                    }
                    if (attack < 0)
                    {
                        if (Input.GetKeyDown(KeyCode.B)) BeginAttack(0);
                        else if (Input.GetKeyDown(KeyCode.N)) BeginAttack(1);
                        else if (Input.GetKeyDown(KeyCode.M)) BeginAttack(2);
                        else if (Input.GetKeyDown(KeyCode.Comma)) BeginAttack(3);
                    }
                }
            }

            if (attack < 0)
            {
                string nextMotion = !Grounded ? "jump_neutral"
                    : guarding ? "block_standing"
                    : crouching ? "crouch_idle"
                    : move == 0 ? "idle_stance"
                    : move * facing > 0 ? "walk_forward" : "walk_backward";
                Play(nextMotion);
                // Si venimos de un ataque agachado y seguimos agachados, saltar los frames de bajada iniciales
                int crouchStart = motionLoopStart.TryGetValue("crouch_idle", out int ls) && ls > 0 ? ls : 2;
                if (nextMotion == "crouch_idle" && attackWasCrouching && motionTime < (crouchStart / 14f))
                {
                    motionTime = crouchStart / 14f;
                }
                if (nextMotion != "crouch_idle")
                {
                    attackWasCrouching = false;
                }
            }
        }
        Animate(attack < 0 && stun <= 0 && Grounded);
        UpdateBoxes();
    }

    private void BeginAttack(int index)
    {
        attack = index;
        attackTime = 0;
        spentHit = false;
        attackWasCrouching = Grounded && crouching;
        string prefix = !Grounded ? "jump_" : crouching ? "crouch_" : "";
        Play(prefix + AttackMotionNames[index], true);

        bool heavy = (index % 2) == 1;
        PlaySfx(heavy ? swingHeavyClip : swingLightClip, heavy ? 0.65f : 0.50f);
        PlayVoice(heavy ? voiceAttackHeavy : voiceAttackLight, heavy ? 0.78f : 0.62f);
    }

    private void FixedUpdate()
    {
        if (body == null) return;
        float speed = duel.Fighting && !finished && stun <= 0 && attack < 0 && !crouching && !guarding ? move * 1.7f : 0;
        body.linearVelocity = new Vector2(speed, body.linearVelocity.y);
        if (body.position.x < -3.7f || body.position.x > 3.7f)
            body.position = new Vector2(Mathf.Clamp(body.position.x, -3.7f, 3.7f), body.position.y);
        if (body.position.y < duel.FloorY - 2) body.position = new Vector2(body.position.x, duel.FloorY + 0.1f);
        if (!attackBox.enabled || spentHit || !duel.Fighting) return;
        Physics2D.SyncTransforms();
        var filter = new ContactFilter2D { useTriggers = true };
        int count = attackBox.Overlap(filter, contacts);
        for (int i = 0; i < count; i++)
        {
            var hurt = contacts[i].GetComponent<FighterHurtbox>();
            if (hurt == null || opponent == null || hurt.owner != opponent.gameObject) continue;
            spentHit = true;
            AudioClip impactClip = (hitClips != null && attack >= 0 && attack < hitClips.Length) ? hitClips[attack] : null;
            hurt.TakeHit(attack % 2 == 0 ? 7 : 12, attack % 2 == 0 ? 0.18f : 0.3f, false, impactClip);
            attackBox.enabled = false;
            break;
        }
    }

    private void ReceiveHit(float damage, float duration, bool knockdown, AudioClip sound)
    {
        if (!duel.Fighting || finished || Health <= 0) return;
        bool blocked = guarding && Grounded && stun <= 0 && opponent != null
            && (opponent.transform.position.x - transform.position.x) * facing >= 0;
        Health = Mathf.Max(0, Health - (blocked ? 0 : Mathf.RoundToInt(damage)));
        stun = blocked ? 0.12f : duration;
        attack = -1;
        attackBox.enabled = false;
        move = 0;
        Play(blocked ? "block_standing" : "hit_standing", true);
        visual.color = blocked ? new Color(0.4f, 0.9f, 1) : new Color(1, 0.55f, 0.55f);

        bool heavyHit = damage >= 10f;
        if (blocked)
        {
            PlaySfx(heavyHit ? blockHeavyClip : blockLightClip, 0.85f);
        }
        else
        {
            PlaySfx(sound != null ? sound : (heavyHit ? hitClips?[1] : hitClips?[0]), 0.95f);
            if (Health <= 0)
            {
                PlaySfx(koClip, 0.95f);
                PlayVoice(voiceKo, 0.95f);
            }
            else
            {
                PlayVoice(heavyHit ? voiceHurtHeavy : voiceHurtLight, 0.78f);
            }
        }
    }

    public void EndRound(bool won)
    {
        finished = true;
        attack = -1;
        move = 0;
        attackBox.enabled = false;
        foreach (var box in hurtboxes) box.enabled = false;
        Play(won ? "victory_pose_1" : "defeat_timeout", true);
    }

    private void Play(string name, bool restart = false)
    {
        if (motion == name && !restart) return;
        motion = frames.ContainsKey(name) ? name : "idle_stance";
        motionTime = 0;
    }

    private void Animate(bool loop)
    {
        if (!frames.TryGetValue(motion, out Sprite[] sequence) || sequence.Length == 0) return;
        int index = (int)(motionTime * 14);
        if (attack >= 0) index = (int)(Mathf.Clamp01(attackTime / AttackDuration) * sequence.Length);
        else if (motion == "jump_neutral") index = (int)(Mathf.Clamp01((JumpSpeed - body.linearVelocity.y) / (2 * JumpSpeed)) * (sequence.Length - 1));

        int frameIndex;
        int customLoopStart = motionLoopStart.TryGetValue(motion, out int lsVal) ? lsVal : 0;
        if (motion == "crouch_idle" && customLoopStart > 0 && customLoopStart < sequence.Length)
        {
            // Animación pre-recortada (bajada 0..customLoopStart-1 + bucle agachado customLoopStart..end)
            int holdCount = Mathf.Max(1, sequence.Length - customLoopStart);
            frameIndex = index < customLoopStart
                ? index
                : (loop ? customLoopStart + ((index - customLoopStart) % holdCount) : sequence.Length - 1);
        }
        else if (motion == "crouch_idle" && sequence.Length >= 10)
        {
            // Fallback legacy (Ken/Ryu 12 frames): [0..1] bajar, [2..8] guardia agachada, [9..11] pararse.
            int holdStart = 2;
            int holdCount = Mathf.Max(1, sequence.Length - 5);
            frameIndex = index < holdStart
                ? index
                : (loop ? holdStart + ((index - holdStart) % holdCount) : holdStart + holdCount - 1);
        }
        else
        {
            loop &= motion == "idle_stance" || motion == "walk_forward" || motion == "walk_backward" || motion == "crouch_idle" || motion == "block_standing";
            frameIndex = loop ? index % sequence.Length : Mathf.Min(index, sequence.Length - 1);
        }

        visual.sprite = sequence[Mathf.Clamp(frameIndex, 0, sequence.Length - 1)];
        if (visual.sprite == null) return;
        visual.flipX = facing < 0;
        Bounds bounds = visual.sprite.bounds;
        visual.transform.localPosition = new Vector3(-bounds.center.x * facing, -bounds.min.y, 0);
        if (stun <= 0) visual.color = Color.white;
    }

    private void UpdateBoxes()
    {
        float height = crouching ? 0.6f : 1f;
        float lean = attack >= 0 ? facing * 0.06f : 0;
        for (int i = 0; i < hurtboxes.Count; i++)
        {
            hurtboxes[i].size = new Vector2(i == 0 ? 0.25f : 0.36f, height / 3);
            hurtboxes[i].offset = new Vector2(lean, height * (5 - i * 2) / 6);
        }
        pushbox.size = new Vector2(0.38f, height * 0.9f);
        pushbox.offset = new Vector2(0, height * 0.45f + 0.01f);
        bool kick = attack >= 2;
        float extension = Mathf.Sin(Mathf.Clamp01(attackTime / 0.28f) * Mathf.PI * 0.5f);
        attackBox.size = new Vector2(kick ? 0.55f : 0.4f, kick ? 0.26f : 0.22f);
        attackBox.offset = new Vector2(facing * (0.22f + extension * (kick ? 0.43f : 0.3f)), height * (kick ? 0.42f : 0.78f));
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        foreach (var box in hurtboxes) if (box != null && box.enabled) Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);
        Gizmos.color = Color.red;
        if (attackBox != null && attackBox.enabled) Gizmos.DrawWireCube(attackBox.bounds.center, attackBox.bounds.size);
    }
}
