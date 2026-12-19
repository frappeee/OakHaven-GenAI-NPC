using System.Collections;
using UnityEngine;

/// Enemy class based on Class Diagram Gambar 3.5.
/// Handles enemy health, player detection, melee attacks, and EXP distribution upon death.

[RequireComponent(typeof(Collider2D))]
public class EnemyController : MonoBehaviour
{
    [Header("Enemy Attributes (Gambar 3.5)")]
    [SerializeField] protected int maxHP = 50;
    [SerializeField] protected int currentHP;
    [SerializeField] protected float attackDamage = 10f;
    [SerializeField] protected int expReward = 30;

    [Header("Combat & Movement Settings")]
    [SerializeField] protected float moveSpeed = 2f;
    [SerializeField] protected float detectionRange = 5f;
    [SerializeField] protected float attackRange = 0.25f;
    [SerializeField] protected float attackCooldown = 1.2f;

    [Header("Mob Respawn (GDD Scene 2)")]
    [SerializeField] protected bool respawns = true;
    [SerializeField] protected float respawnTime = 5f;

    [Header("Visual Feedback")]
    [SerializeField] protected bool showWorldHealthBar = true;
    [SerializeField] protected float healthBarYOffset = 0.8f;

    protected Transform playerTransform;
    protected PlayerController playerController;
    protected Collider2D playerCollider;
    protected Rigidbody2D rb;
    protected Collider2D bodyCollider;
    protected SpriteRenderer spriteRenderer;
    protected Color baseSpriteColor = Color.white;
    protected float lastAttackTime = -99f;
    protected bool isDead = false;
    protected Vector3 initialPosition;
    protected Vector2 chaseDirection = Vector2.zero;

    private ContactFilter2D obstacleFilter;
    private readonly RaycastHit2D[] castHits = new RaycastHit2D[8];
    private readonly Collider2D[] overlapHits = new Collider2D[8];

    private GameObject hpBarRoot;
    private Transform hpBarFillTransform;
    private Coroutine hitFlashCoroutine;
    private static Sprite cachedWhiteSprite;

    private const float HP_BAR_WIDTH = 0.9f;
    private const float HP_BAR_HEIGHT = 0.12f;

    public int MaxHP => maxHP;
    public int CurrentHP => currentHP;
    public bool IsDead => isDead;

    protected virtual void Awake()
    {
        currentHP = maxHP;
        initialPosition = transform.position;
        rb = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        if (rb != null)
        {
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.velocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }

        obstacleFilter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true
        };
        obstacleFilter.SetLayerMask(Physics2D.GetLayerCollisionMask(gameObject.layer));

        spriteRenderer = GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            baseSpriteColor = spriteRenderer.color;
        }

        if (showWorldHealthBar)
        {
            CreateWorldHealthBar();
        }
    }

    protected virtual void Start()
    {
        FindPlayer();
    }

    protected void FindPlayer()
    {
        PlayerController p = FindObjectOfType<PlayerController>();
        if (p != null)
        {
            playerController = p;
            playerTransform = p.transform;
            playerCollider = p.GetComponent<Collider2D>() ?? p.GetComponentInChildren<Collider2D>();
        }
    }

    protected virtual void Update()
    {
        chaseDirection = Vector2.zero;

        if (isDead) return;

        if (GameManager.Instance != null && GameManager.Instance.gameState != GameState.Playing)
            return;

        if (playerTransform == null)
        {
            FindPlayer();
            if (playerTransform == null) return;
        }

        if (playerController != null && playerController.IsDead)
            return;

        float distance = GetDistanceToPlayer();

        if (distance <= detectionRange)
        {
            if (distance > attackRange)
            {
                // Chase player (aim from collider center to collider center so offset hitboxes align cleanly)
                Vector2 myPos = bodyCollider != null ? (Vector2)bodyCollider.bounds.center : (Vector2)transform.position;
                Vector2 targetPos = playerCollider != null ? (Vector2)playerCollider.bounds.center : (Vector2)playerTransform.position;
                Vector2 toPlayer = targetPos - myPos;
                Vector2 dir = toPlayer.sqrMagnitude > 0.0001f ? toPlayer.normalized : Vector2.zero;
                chaseDirection = dir;

                if (rb == null)
                {
                    transform.position += (Vector3)(dir * moveSpeed * Time.deltaTime);
                }

                if (spriteRenderer != null && Mathf.Abs(dir.x) > 0.01f)
                {
                    spriteRenderer.flipX = dir.x < 0f;
                }
            }
            else
            {
                // In attack range
                TryAttackPlayer(playerController);
            }
        }
    }

    protected virtual void FixedUpdate()
    {
        if (rb == null || isDead)
            return;

        if (GameManager.Instance != null && GameManager.Instance.gameState != GameState.Playing)
            return;

        Vector2 nextPosition = rb.position;

        if (chaseDirection != Vector2.zero)
        {
            float step = moveSpeed * Time.fixedDeltaTime;
            nextPosition += ComputeSafeMove(chaseDirection, step);
        }

        ResolveEnemyOverlaps(ref nextPosition);

        if (nextPosition != rb.position)
        {
            rb.MovePosition(nextPosition);
        }
    }

    private Vector2 ComputeSafeMove(Vector2 desiredDir, float step)
    {
        if (TryCastMove(desiredDir, step, blockEnemies: true, out float allowedDist, out Vector2 hitNormal, out bool hitEnemy))
        {
            return desiredDir * step;
        }

        Vector2 totalMove = Vector2.zero;
        if (allowedDist > 0.0001f)
        {
            totalMove += desiredDir * allowedDist;
        }

        float remaining = step - allowedDist;
        if (remaining <= 0.0001f)
            return totalMove;

        // Project movement onto the surface tangent so the enemy slides around walls and other enemies
        Vector2 slideDir = desiredDir - Vector2.Dot(desiredDir, hitNormal) * hitNormal;
        if (slideDir.sqrMagnitude < 0.01f && hitEnemy)
        {
            // Head-on with another enemy: flank consistently around it
            Vector2 perp = new Vector2(-hitNormal.y, hitNormal.x);
            slideDir = (GetInstanceID() % 2 == 0) ? perp : -perp;
        }

        if (slideDir.sqrMagnitude > 0.0001f)
        {
            slideDir.Normalize();
            float slideStep = remaining * (hitEnemy ? 0.85f : Mathf.Clamp01(Vector2.Dot(desiredDir, slideDir) + 0.5f));
            if (TryCastMove(slideDir, slideStep, blockEnemies: true, out float slideAllowed, out _, out _))
            {
                totalMove += slideDir * slideStep;
            }
            else if (slideAllowed > 0.0001f)
            {
                totalMove += slideDir * slideAllowed;
            }
        }

        return totalMove;
    }

    private void ResolveEnemyOverlaps(ref Vector2 nextPosition)
    {
        if (bodyCollider == null || !bodyCollider.enabled)
            return;

        int overlapCount = bodyCollider.OverlapCollider(obstacleFilter, overlapHits);
        for (int i = 0; i < overlapCount; i++)
        {
            Collider2D other = overlapHits[i];
            if (other == null || other == bodyCollider || other.isTrigger)
                continue;

            EnemyController otherEnemy = other.GetComponentInParent<EnemyController>();
            if (otherEnemy == null || otherEnemy == this || otherEnemy.IsDead)
                continue;

            ColliderDistance2D dist = bodyCollider.Distance(other);
            if (!dist.isOverlapped || dist.distance >= -0.001f)
                continue;

            Vector2 pushDir = (Vector2)(bodyCollider.bounds.center - other.bounds.center);
            if (pushDir.sqrMagnitude < 0.0001f)
            {
                pushDir = GetInstanceID() > otherEnemy.GetInstanceID() ? Vector2.right : Vector2.left;
            }
            else
            {
                pushDir.Normalize();
            }

            float pushDist = (-dist.distance) * 0.5f;
            if (TryCastMove(pushDir, pushDist, blockEnemies: false, out float allowedDist, out _, out _))
            {
                nextPosition += pushDir * pushDist;
            }
            else if (allowedDist > 0.0001f)
            {
                nextPosition += pushDir * allowedDist;
            }
        }
    }

    private bool TryCastMove(
        Vector2 dir,
        float distance,
        bool blockEnemies,
        out float allowedDistance,
        out Vector2 blockingNormal,
        out bool blockedByEnemy
    )
    {
        const float skinWidth = 0.01f;
        allowedDistance = distance;
        blockingNormal = Vector2.zero;
        blockedByEnemy = false;

        int hitCount = rb.Cast(dir, obstacleFilter, castHits, distance + skinWidth);
        bool blocked = false;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit2D hit = castHits[i];
            if (hit.collider == null || hit.collider.isTrigger)
                continue;

            bool isStaticObstacle = hit.rigidbody == null || hit.rigidbody.bodyType == RigidbodyType2D.Static;
            EnemyController hitEnemyComp = blockEnemies ? hit.collider.GetComponentInParent<EnemyController>() : null;
            bool isOtherEnemy = hitEnemyComp != null && hitEnemyComp != this && !hitEnemyComp.IsDead;

            if (!isStaticObstacle && !isOtherEnemy)
                continue;

            // When starting in contact/overlap (distance == 0), Box2D sets hit.normal = -dir for any cast
            // direction, which would falsely block moving AWAY from the obstacle. Compute the true outward normal.
            Vector2 surfaceNormal = hit.normal;
            if (hit.distance <= 0.0001f && bodyCollider != null)
            {
                Vector2 myCenter = bodyCollider.bounds.center;
                if (isOtherEnemy)
                {
                    Vector2 away = myCenter - (Vector2)hit.collider.bounds.center;
                    if (away.sqrMagnitude > 0.0001f)
                    {
                        surfaceNormal = away.normalized;
                    }
                }
                else
                {
                    Vector2 closest = hit.collider.ClosestPoint(myCenter);
                    Vector2 away = myCenter - closest;
                    if (away.sqrMagnitude > 0.0001f)
                    {
                        surfaceNormal = away.normalized;
                    }
                }
            }

            // Only block if moving INTO the surface, never when moving away or parallel
            if (Vector2.Dot(dir, surfaceNormal) >= -0.01f)
                continue;

            float safeDist = Mathf.Max(0f, hit.distance - skinWidth);
            if (!blocked || safeDist < allowedDistance)
            {
                blocked = true;
                allowedDistance = safeDist;
                blockingNormal = surfaceNormal;
                blockedByEnemy = isOtherEnemy;
            }
        }

        return !blocked;
    }

    public virtual void TakeDamage(int amount)
    {
        if (isDead) return;

        currentHP = Mathf.Max(0, currentHP - amount);
        Debug.Log($"[{gameObject.name}] Took {amount} damage. HP: {currentHP}/{maxHP}");
        UpdateHealthBar();

        if (spriteRenderer != null && gameObject.activeInHierarchy)
        {
            if (hitFlashCoroutine != null)
                StopCoroutine(hitFlashCoroutine);
            hitFlashCoroutine = StartCoroutine(HitFlashRoutine());
        }

        if (currentHP <= 0)
        {
            Die();
        }
    }

    protected float GetDistanceToPlayer()
    {
        if (bodyCollider != null && bodyCollider.enabled && playerCollider != null && playerCollider.enabled)
        {
            ColliderDistance2D colDist = bodyCollider.Distance(playerCollider);
            if (colDist.isValid)
            {
                return Mathf.Max(0f, colDist.distance);
            }
        }
        return Vector2.Distance(transform.position, playerTransform.position);
    }

    protected void TryAttackPlayer(PlayerController target)
    {
        if (isDead || target == null || target.IsDead) return;
        if (GameManager.Instance != null && GameManager.Instance.gameState != GameState.Playing) return;

        if (Time.time >= lastAttackTime + attackCooldown)
        {
            Attack(target);
        }
    }

    protected virtual void OnCollisionEnter2D(Collision2D collision)
    {
        HandlePlayerContact(collision.collider);
    }

    protected virtual void OnCollisionStay2D(Collision2D collision)
    {
        HandlePlayerContact(collision.collider);
    }

    private void HandlePlayerContact(Collider2D other)
    {
        if (other == null) return;

        PlayerController hitPlayer = other.GetComponentInParent<PlayerController>();
        if (hitPlayer != null)
        {
            TryAttackPlayer(hitPlayer);
        }
    }

    public virtual void Attack(PlayerController target)
    {
        if (target == null || target.IsDead) return;

        lastAttackTime = Time.time;
        Debug.Log($"[{gameObject.name}] Attacking Player for {attackDamage} damage.");
        target.TakeDamage((int)attackDamage);
    }

    public virtual void Die()
    {
        if (isDead) return;
        isDead = true;

        if (hpBarRoot != null)
        {
            hpBarRoot.SetActive(false);
        }

        Debug.Log($"[{gameObject.name}] Defeated! Rewarding {expReward} EXP.");

        if (playerController != null)
        {
            playerController.GainExp(expReward);
        }

        if (respawns)
        {
            StartCoroutine(RespawnRoutine());
        }
        else
        {
            Destroy(gameObject, 0.2f);
        }
    }

    protected virtual IEnumerator RespawnRoutine()
    {
        Collider2D col = GetComponent<Collider2D>();

        if (col != null) col.enabled = false;
        if (spriteRenderer != null) spriteRenderer.enabled = false;

        yield return new WaitForSeconds(respawnTime);

        transform.position = initialPosition;
        if (rb != null)
        {
            rb.position = initialPosition;
            rb.velocity = Vector2.zero;
        }
        chaseDirection = Vector2.zero;
        currentHP = maxHP;
        isDead = false;
        UpdateHealthBar();

        if (spriteRenderer != null)
        {
            spriteRenderer.color = baseSpriteColor;
            spriteRenderer.enabled = true;
        }
        if (col != null) col.enabled = true;
        if (hpBarRoot != null) hpBarRoot.SetActive(true);

        Debug.Log($"[{gameObject.name}] Respawned at initial position.");
    }

    private IEnumerator HitFlashRoutine()
    {
        spriteRenderer.color = new Color(1f, 0.35f, 0.35f, 1f);
        yield return new WaitForSeconds(0.1f);
        if (spriteRenderer != null)
        {
            spriteRenderer.color = baseSpriteColor;
        }
        hitFlashCoroutine = null;
    }

    private void CreateWorldHealthBar()
    {
        Sprite sprite = GetWhiteSprite();

        hpBarRoot = new GameObject("WorldHPBar");
        hpBarRoot.transform.SetParent(transform, false);
        hpBarRoot.transform.localPosition = new Vector3(0f, healthBarYOffset, 0f);

        GameObject bgObj = new GameObject("Background");
        bgObj.transform.SetParent(hpBarRoot.transform, false);
        bgObj.transform.localScale = new Vector3(HP_BAR_WIDTH + 0.06f, HP_BAR_HEIGHT + 0.04f, 1f);
        SpriteRenderer bgSr = bgObj.AddComponent<SpriteRenderer>();
        bgSr.sprite = sprite;
        bgSr.color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
        bgSr.sortingOrder = 50;

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(hpBarRoot.transform, false);
        SpriteRenderer fillSr = fillObj.AddComponent<SpriteRenderer>();
        fillSr.sprite = sprite;
        fillSr.color = new Color(0.85f, 0.18f, 0.18f, 1f);
        fillSr.sortingOrder = 51;

        hpBarFillTransform = fillObj.transform;
        UpdateHealthBar();
    }

    protected void UpdateHealthBar()
    {
        if (hpBarFillTransform == null) return;

        float ratio = maxHP > 0 ? Mathf.Clamp01((float)currentHP / maxHP) : 0f;
        float fillWidth = HP_BAR_WIDTH * ratio;
        hpBarFillTransform.localScale = new Vector3(fillWidth, HP_BAR_HEIGHT, 1f);
        hpBarFillTransform.localPosition = new Vector3(-(HP_BAR_WIDTH - fillWidth) * 0.5f, 0f, 0f);
    }

    protected static Sprite GetWhiteSprite()
    {
        if (cachedWhiteSprite == null)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            cachedWhiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
        }
        return cachedWhiteSprite;
    }

    protected virtual void OnDrawGizmosSelected()
    {
        Collider2D col = GetComponent<Collider2D>();
        Vector3 center = col != null ? col.bounds.center : transform.position;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(center, detectionRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(center, attackRange);
    }
}
