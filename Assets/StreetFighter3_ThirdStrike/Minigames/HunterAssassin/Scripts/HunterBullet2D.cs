using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Proyectil físico trazador disparado por los guardias en estado de alerta roja.
    /// Se bloquea físicamente contra muros/pilares/cajas y aplica daño real al jugador.
    /// </summary>
    public class HunterBullet2D : MonoBehaviour
    {
        private Vector2 moveDir;
        private float speed = 15.0f;
        private int damage = 125;
        private float lifeTimer = 1.6f;
        private Collider2D shooterCol;
        private HunterVFXManager vfxOwner;

        private readonly RaycastHit2D[] hitBuffer = new RaycastHit2D[6];
        private ContactFilter2D filter;

        public void Initialize(Vector2 dir, float bulletSpeed, int bulletDamage, Collider2D shooter, HunterVFXManager owner)
        {
            moveDir = dir;
            speed = bulletSpeed;
            damage = bulletDamage;
            shooterCol = shooter;
            vfxOwner = owner;

            filter = new ContactFilter2D();
            filter.useTriggers = false;
            filter.useLayerMask = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            lifeTimer -= dt;
            if (lifeTimer <= 0f)
            {
                Consume(transform.position, false);
                return;
            }

            Vector2 currentPos = transform.position;
            float step = speed * dt;

            int count = Physics2D.CircleCast(currentPos, 0.08f, moveDir, filter, hitBuffer, step);
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = hitBuffer[i];
                Collider2D col = hit.collider;
                if (col == null || col.isTrigger || col == shooterCol) continue;

                // Si impacta un personaje, comprobar si es el jugador (solo al colisionar, no en bucle libre)
                if (CharacterColliderRegistry.IsCharacter(col))
                {
                    if (col.TryGetComponent<HunterPlayerController>(out HunterPlayerController player))
                    {
                        player.TakeBulletDamage(damage);
                        Consume(hit.point, true);
                        return;
                    }
                    // Ignorar a otros guardias amigos
                    continue;
                }

                // Impactó un muro, caja o pilar de cobertura -> chispa y bloqueo de bala!
                Consume(hit.point, true);
                return;
            }

            Vector2 nextPos = currentPos + moveDir * step;
            transform.position = new Vector3(nextPos.x, nextPos.y, 0f);
        }

        private void Consume(Vector2 pos, bool spark)
        {
            if (vfxOwner != null)
            {
                vfxOwner.NotifyBulletDestroyed(this, pos, spark);
            }
            Destroy(gameObject);
        }
    }
}
