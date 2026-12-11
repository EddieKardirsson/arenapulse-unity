using ArenaPulse.Core;
using UnityEngine;

namespace ArenaPulse.Combat
{
    [RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
    public class Projectile : MonoBehaviour
    {
        // Laser sprites point up (+Y); rotate so their long axis follows the travel direction.
        private const float SpriteAngleOffset = -90f;

        private static int wallLayer = -1;

        private Rigidbody2D body;
        private SpriteRenderer spriteRenderer;
        private GameObjectPool pool;
        private float damage;
        private float lifetimeRemaining;
        private bool active;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            spriteRenderer = GetComponent<SpriteRenderer>();
            if (wallLayer < 0)
            {
                wallLayer = LayerMask.NameToLayer("Wall");
            }
        }

        public void Launch(GameObjectPool ownerPool, float projectileDamage, float speed, float lifetime,
            Vector2 direction, Sprite sprite, Color tint)
        {
            pool = ownerPool;
            damage = projectileDamage;
            lifetimeRemaining = lifetime;
            active = true;

            spriteRenderer.sprite = sprite;
            spriteRenderer.color = tint;

            Vector2 facing = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            float angle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
            body.rotation = angle + SpriteAngleOffset;
            transform.rotation = Quaternion.Euler(0f, 0f, angle + SpriteAngleOffset);
            body.linearVelocity = facing * speed;
        }

        private void Update()
        {
            if (!active)
            {
                return;
            }

            lifetimeRemaining -= Time.deltaTime;
            if (lifetimeRemaining <= 0f)
            {
                ReturnToPool();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!active)
            {
                return;
            }

            if (other.gameObject.layer == wallLayer)
            {
                ReturnToPool();
                return;
            }

            if (other.gameObject.layer != gameObject.layer && other.TryGetComponent<IDamageable>(out var target))
            {
                target.TakeDamage(damage);
                ReturnToPool();
            }
        }

        private void ReturnToPool()
        {
            active = false;
            body.linearVelocity = Vector2.zero;
            if (pool != null)
            {
                pool.Return(gameObject);
            }
            else
            {
                gameObject.SetActive(false);   // unpooled fallback (e.g. a hand-placed test instance)
            }
        }
    }
}
