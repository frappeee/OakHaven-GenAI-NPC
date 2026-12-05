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
    [SerializeField] protected float attackRange = 1f;
    [SerializeField] protected float attackCooldown = 1.2f;

    [Header("Mob Respawn (GDD Scene 2)")]
    [SerializeField] protected bool respawns = true;
    [SerializeField] protected float respawnTime = 5f;

    [Header("Visual Feedback")]
    [SerializeField] protected bool showWorldHealthBar = true;
    [SerializeField] protected float healthBarYOffset = 0.8f;

    protected Transform playerTransform;
    protected PlayerController playerController;
    protected SpriteRenderer spriteRenderer;
    protected Color baseSpriteColor = Color.white;
    protected float lastAttackTime = -99f;
    protected bool isDead = false;
    protected Vector3 initialPosition;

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
        }
    }

    protected virtual void Update()
    {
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

        float distance = Vector2.Distance(transform.position, playerTransform.position);

        if (distance <= detectionRange)
        {
            if (distance > attackRange)
            {
                // Chase player
                Vector2 dir = (playerTransform.position - transform.position).normalized;
                transform.position += (Vector3)(dir * moveSpeed * Time.deltaTime);

                if (spriteRenderer != null && Mathf.Abs(dir.x) > 0.01f)
                {
                    spriteRenderer.flipX = dir.x < 0f;
                }
            }
            else
            {
                // In attack range
                if (Time.time >= lastAttackTime + attackCooldown)
                {
                    Attack(playerController);
                }
            }
        }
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
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}
