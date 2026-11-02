using System;
using System.Collections.Generic;
using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Gestor de efectos visuales tácticos estilo Hunter Assassin:
    /// manchas de sangre persistentes en el piso, anillos de impacto de corte,
    /// explosión radial de gemas celestes con atracción magnética hacia Ryu y chispas balísticas.
    /// </summary>
    public class HunterVFXManager : MonoBehaviour
    {
        public static HunterVFXManager Instance { get; private set; }

        [Header("Sprites de Efectos")]
        [SerializeField] private Sprite bloodSplatterSprite;
        [SerializeField] private Sprite shockwaveSprite;
        [SerializeField] private Sprite gemSprite;
        [SerializeField] private Sprite bulletSprite;

        private struct ActiveGem
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Vector2 Velocity;
            public float Elapsed;
            public float ScatterDuration;
            public Transform MagnetTarget;
        }

        private struct ActiveRing
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public float Elapsed;
            public float Duration;
            public float MaxScale;
            public Color BaseColor;
        }

        private struct ActivePopup
        {
            public Transform Transform;
            public TextMesh Text;
            public float Elapsed;
            public float Duration;
        }

        private readonly List<GameObject> spawnedDecals = new List<GameObject>(32);
        private readonly List<ActiveGem> activeGems = new List<ActiveGem>(64);
        private readonly List<ActiveRing> activeRings = new List<ActiveRing>(16);
        private readonly List<ActivePopup> activePopups = new List<ActivePopup>(16);
        private readonly List<HunterBullet2D> activeBullets = new List<HunterBullet2D>(32);

        public event Action<int> OnGemsAbsorbed;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ConfigureSprites(Sprite blood, Sprite ring, Sprite gem, Sprite bullet)
        {
            bloodSplatterSprite = blood;
            shockwaveSprite = ring;
            gemSprite = gem;
            bulletSprite = bullet;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateRings(dt);
            UpdateGems(dt);
            UpdatePopups(dt);
        }

        public void SpawnAssassinationEffects(Vector2 worldPos, Transform playerTarget, int gemCount = 12)
        {
            // 1. Mancha de sangre persistente en el piso (como en t=18.0s del video)
            if (bloodSplatterSprite != null)
            {
                GameObject decal = new GameObject("FloorBloodDecal");
                decal.transform.SetParent(transform);
                decal.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
                decal.transform.rotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                float sc = UnityEngine.Random.Range(0.95f, 1.30f);
                decal.transform.localScale = new Vector3(sc, sc, 1f);

                SpriteRenderer sr = decal.AddComponent<SpriteRenderer>();
                sr.sprite = bloodSplatterSprite;
                sr.sortingOrder = 2;
                sr.color = new Color(0.75f, 0.10f, 0.14f, 0.88f);
                spawnedDecals.Add(decal);
            }

            // 2. Onda expansiva naranja-roja de corte (como en t=14.0s y t=21.0s)
            SpawnExpandingRing(worldPos, 1.85f, 0.28f, new Color(1.0f, 0.45f, 0.12f, 0.95f));

            // 3. Explosión radial de gemas celestes que vuelan magnéticamente a Ryu
            if (gemSprite != null && gemCount > 0)
            {
                for (int i = 0; i < gemCount; i++)
                {
                    GameObject gemObj = new GameObject("HunterGem");
                    gemObj.transform.SetParent(transform);
                    gemObj.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
                    float gScale = UnityEngine.Random.Range(0.42f, 0.58f);
                    gemObj.transform.localScale = new Vector3(gScale, gScale, 1f);

                    SpriteRenderer sr = gemObj.AddComponent<SpriteRenderer>();
                    sr.sprite = gemSprite;
                    sr.sortingOrder = 15;

                    float angle = (i / (float)gemCount) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
                    float burstSpeed = UnityEngine.Random.Range(3.2f, 6.2f);
                    Vector2 vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * burstSpeed;

                    activeGems.Add(new ActiveGem
                    {
                        Transform = gemObj.transform,
                        Renderer = sr,
                        Velocity = vel,
                        Elapsed = 0f,
                        ScatterDuration = UnityEngine.Random.Range(0.24f, 0.36f),
                        MagnetTarget = playerTarget
                    });
                }

                SpawnFloatingText(worldPos + new Vector2(0f, 0.45f), "+" + gemCount, new Color(0.45f, 0.92f, 1.0f, 1f));
            }
        }

        public void SpawnExpandingRing(Vector2 pos, float maxScale, float duration, Color color)
        {
            if (shockwaveSprite == null) return;

            GameObject ringObj = new GameObject("ImpactRing");
            ringObj.transform.SetParent(transform);
            ringObj.transform.position = new Vector3(pos.x, pos.y, 0f);
            ringObj.transform.localScale = new Vector3(0.25f, 0.25f, 1f);

            SpriteRenderer sr = ringObj.AddComponent<SpriteRenderer>();
            sr.sprite = shockwaveSprite;
            sr.sortingOrder = 14;
            sr.color = color;

            activeRings.Add(new ActiveRing
            {
                Transform = ringObj.transform,
                Renderer = sr,
                Elapsed = 0f,
                Duration = duration,
                MaxScale = maxScale,
                BaseColor = color
            });
        }

        public void SpawnFloatingText(Vector2 pos, string content, Color color)
        {
            GameObject txtObj = new GameObject("FloatingPopup");
            txtObj.transform.SetParent(transform);
            txtObj.transform.position = new Vector3(pos.x, pos.y, -0.5f);
            txtObj.transform.localScale = new Vector3(0.11f, 0.11f, 1f);

            TextMesh tm = txtObj.AddComponent<TextMesh>();
            tm.text = content;
            tm.fontSize = 44;
            tm.fontStyle = FontStyle.Bold;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;

            MeshRenderer mr = txtObj.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 22;

            activePopups.Add(new ActivePopup
            {
                Transform = txtObj.transform,
                Text = tm,
                Elapsed = 0f,
                Duration = 0.85f
            });
        }

        public void SpawnGuardBullet(Vector2 origin, Vector2 direction, int damage, Collider2D shooterCollider)
        {
            GameObject bObj = new GameObject("GuardBulletTracer");
            bObj.transform.SetParent(transform);
            bObj.transform.position = new Vector3(origin.x, origin.y, 0f);
            float ang = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
            bObj.transform.rotation = Quaternion.Euler(0f, 0f, ang);
            bObj.transform.localScale = new Vector3(0.85f, 1.25f, 1f);

            SpriteRenderer sr = bObj.AddComponent<SpriteRenderer>();
            sr.sprite = bulletSprite;
            sr.sortingOrder = 13;

            HunterBullet2D bullet = bObj.AddComponent<HunterBullet2D>();
            bullet.Initialize(direction.normalized, 15.0f, damage, shooterCollider, this);
            activeBullets.Add(bullet);
        }

        public void NotifyBulletDestroyed(HunterBullet2D bullet, Vector2 hitPos, bool showSpark)
        {
            activeBullets.Remove(bullet);
            if (showSpark)
            {
                SpawnExpandingRing(hitPos, 0.48f, 0.14f, new Color(1.0f, 0.85f, 0.30f, 0.9f));
            }
        }

        public void ClearAllRuntimeEffects()
        {
            for (int i = 0; i < spawnedDecals.Count; i++)
            {
                if (spawnedDecals[i] != null) Destroy(spawnedDecals[i]);
            }
            spawnedDecals.Clear();

            for (int i = 0; i < activeGems.Count; i++)
            {
                if (activeGems[i].Transform != null) Destroy(activeGems[i].Transform.gameObject);
            }
            activeGems.Clear();

            for (int i = 0; i < activeRings.Count; i++)
            {
                if (activeRings[i].Transform != null) Destroy(activeRings[i].Transform.gameObject);
            }
            activeRings.Clear();

            for (int i = 0; i < activePopups.Count; i++)
            {
                if (activePopups[i].Transform != null) Destroy(activePopups[i].Transform.gameObject);
            }
            activePopups.Clear();

            for (int i = activeBullets.Count - 1; i >= 0; i--)
            {
                if (activeBullets[i] != null) Destroy(activeBullets[i].gameObject);
            }
            activeBullets.Clear();
        }

        private void UpdateRings(float dt)
        {
            for (int i = activeRings.Count - 1; i >= 0; i--)
            {
                ActiveRing r = activeRings[i];
                if (r.Transform == null)
                {
                    activeRings.RemoveAt(i);
                    continue;
                }

                r.Elapsed += dt;
                float t = Mathf.Clamp01(r.Elapsed / r.Duration);
                float scale = Mathf.Lerp(0.25f, r.MaxScale, 1f - (1f - t) * (1f - t));
                r.Transform.localScale = new Vector3(scale, scale, 1f);

                Color c = r.BaseColor;
                c.a = r.BaseColor.a * (1f - t);
                r.Renderer.color = c;

                if (t >= 1f)
                {
                    Destroy(r.Transform.gameObject);
                    activeRings.RemoveAt(i);
                }
                else
                {
                    activeRings[i] = r;
                }
            }
        }

        private void UpdateGems(float dt)
        {
            int collectedNow = 0;
            for (int i = activeGems.Count - 1; i >= 0; i--)
            {
                ActiveGem g = activeGems[i];
                if (g.Transform == null)
                {
                    activeGems.RemoveAt(i);
                    continue;
                }

                g.Elapsed += dt;
                Vector2 pos = g.Transform.position;

                if (g.Elapsed < g.ScatterDuration || g.MagnetTarget == null)
                {
                    pos += g.Velocity * dt;
                    g.Velocity = Vector2.Lerp(g.Velocity, Vector2.zero, dt * 8.5f);
                    g.Transform.position = new Vector3(pos.x, pos.y, 0f);
                    g.Transform.Rotate(0f, 0f, 260f * dt);
                    activeGems[i] = g;
                }
                else
                {
                    Vector2 targetPos = g.MagnetTarget.position;
                    Vector2 toTarget = targetPos - pos;
                    float dist = toTarget.magnitude;

                    if (dist <= 0.35f)
                    {
                        collectedNow++;
                        Destroy(g.Transform.gameObject);
                        activeGems.RemoveAt(i);
                    }
                    else
                    {
                        float magnetSpeed = Mathf.Lerp(9f, 22f, Mathf.Clamp01((g.Elapsed - g.ScatterDuration) * 2.5f));
                        pos += (toTarget / dist) * (magnetSpeed * dt);
                        g.Transform.position = new Vector3(pos.x, pos.y, 0f);
                        activeGems[i] = g;
                    }
                }
            }

            if (collectedNow > 0 && OnGemsAbsorbed != null)
            {
                OnGemsAbsorbed.Invoke(collectedNow);
            }
        }

        private void UpdatePopups(float dt)
        {
            for (int i = activePopups.Count - 1; i >= 0; i--)
            {
                ActivePopup p = activePopups[i];
                if (p.Transform == null)
                {
                    activePopups.RemoveAt(i);
                    continue;
                }

                p.Elapsed += dt;
                float t = Mathf.Clamp01(p.Elapsed / p.Duration);
                p.Transform.position += new Vector3(0f, 1.1f * dt, 0f);

                Color c = p.Text.color;
                c.a = 1f - t * t;
                p.Text.color = c;

                if (t >= 1f)
                {
                    Destroy(p.Transform.gameObject);
                    activePopups.RemoveAt(i);
                }
                else
                {
                    activePopups[i] = p;
                }
            }
        }
    }
}
