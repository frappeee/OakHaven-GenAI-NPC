using System;
using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Animator))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement Settings")]
    [SerializeField]
    private float moveSpeed = 4f;
    private bool isMovementLocked = false;

    [Header("Interaction Settings")]
    [SerializeField]
    private KeyCode interactKey = KeyCode.E;
    private NPCController nearbyNPC;

    [Header("Player Stats (Gambar 3.5 & GDD Section 3.3.2.3)")]
    [SerializeField]
    private int maxHP = 100;

    [SerializeField]
    private int currentHP;

    [SerializeField]
    private int level = 1;

    [SerializeField]
    private int experience = 0;

    [SerializeField]
    private float attackDamage = 25f;

    [Header("Combat Settings")]
    [SerializeField]
    private float attackCooldown = 0.6f;

    [SerializeField]
    private float attackHitDelay = 0.15f;

    [SerializeField]
    private float attackStopDelay = 0.15f;

    [SerializeField]
    private float attackRange = 0.8f;

    [SerializeField]
    private Transform attackPoint = null;

    [SerializeField]
    private LayerMask enemyLayers = default;
    private float lastAttackTime = -99f;
    private bool isAttacking = false;
    private Coroutine attackCoroutine;
    private bool isDead = false;

    [Header("Level Up Feedback (GDD Section 3.3.2.3)")]
    [SerializeField]
    private ParticleSystem levelUpParticle = null;

    [SerializeField]
    private AudioSource audioSource = null;

    [SerializeField]
    private AudioClip levelUpAudio = null;

    public int MaxHP => maxHP;
    public int CurrentHP => currentHP;
    public int Level => level;
    public int Experience => experience;
    public float AttackDamage => attackDamage;
    public int ExpToNextLevel => level * 100;
    public bool IsDead => isDead;

    public event Action<int, int> OnHealthChanged;
    public event Action<int, int> OnExpChanged;
    public event Action<int> OnLevelUpEvent;

    private Rigidbody2D rb;
    private Animator animator;
    private SpriteRenderer spriteRenderer;
    private Color baseSpriteColor = Color.white;
    private Coroutine hitFlashCoroutine;
    private Vector2 moveInput;
    private Vector2 lastFacingDirection = Vector2.down;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            baseSpriteColor = spriteRenderer.color;
        }

        rb.gravityScale = 0f;
        rb.freezeRotation = true;

        currentHP = maxHP;

        // auto finds attackPoint if child exists and not assigned in inspector
        if (attackPoint == null)
        {
            Transform foundPoint = transform.Find("AttackPoint");
            if (foundPoint != null)
                attackPoint = foundPoint;
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }
    }

    private void Start()
    {
        // Restore persistent run stats across scene transitions (or seed GameManager on first load)
        if (GameManager.Instance != null)
        {
            if (GameManager.Instance.hasSavedPlayerStats)
            {
                level = GameManager.Instance.playerLevel;
                experience = GameManager.Instance.playerExperience;
                maxHP = GameManager.Instance.playerMaxHP;
                currentHP =
                    GameManager.Instance.playerCurrentHP > 0
                        ? Mathf.Min(GameManager.Instance.playerCurrentHP, maxHP)
                        : maxHP;
                attackDamage = GameManager.Instance.playerAttackDamage;
            }
            else
            {
                GameManager.Instance.SavePlayerStats(
                    level,
                    experience,
                    maxHP,
                    currentHP,
                    attackDamage
                );
            }
        }

        if (ContextInjector.Instance != null)
        {
            ContextInjector.Instance.UpdatePlayerLevel(level);
        }
        if (UIManager.Instance != null)
        {
            UIManager.Instance.BindPlayer(this);
        }

        OnHealthChanged?.Invoke(currentHP, maxHP);
        OnExpChanged?.Invoke(experience, ExpToNextLevel);
        OnLevelUpEvent?.Invoke(level);

        // vcam.Follow = GameObject.FindWithTag("Player").transform;
    }

    private void Update()
    {
        if (isDead)
            return;

        if (
            GameManager.Instance != null
            && (
                GameManager.Instance.gameState == GameState.GameOver
                || GameManager.Instance.gameState == GameState.Victory
            )
        )
        {
            moveInput = Vector2.zero;
            if (animator != null)
                animator.SetFloat("Speed", 0f);
            return;
        }

        bool isTypingInDialogue =
            DialogueSystem.Instance != null && DialogueSystem.Instance.IsInputFocused;

        // NPC Interaction Trigger (ignore E while typing in the dialogue input field)
        if (!isTypingInDialogue && Input.GetKeyDown(interactKey) && nearbyNPC != null)
        {
            nearbyNPC.OnInteractKeyPressed();
        }

        // Combat Swing (Left Mouse Click)
        if (
            Input.GetMouseButtonDown(0)
            && !isMovementLocked
            && !isAttacking
            && Time.time >= lastAttackTime + attackCooldown
        )
        {
            Attack();
        }

        if (isMovementLocked || isAttacking)
        {
            moveInput = Vector2.zero;
            animator.SetFloat("Speed", 0f);
            return;
        }

        float moveX = Input.GetAxisRaw("Horizontal");
        float moveY = Input.GetAxisRaw("Vertical");

        Move(new Vector2(moveX, moveY));
    }

    private void FixedUpdate()
    {
        if (isDead || isAttacking)
        {
            rb.velocity = Vector2.zero;
            return;
        }
        rb.velocity = moveInput * moveSpeed;
    }

    /// <summary>
    /// Processes movement input (Gambar 3.5 Move method)
    /// </summary>
    public void Move(Vector2 direction)
    {
        moveInput = direction.normalized;

        if (moveInput != Vector2.zero)
        {
            lastFacingDirection = moveInput;
        }

        animator.SetFloat("MoveX", lastFacingDirection.x);
        animator.SetFloat("MoveY", lastFacingDirection.y);
        animator.SetFloat("Speed", moveInput.sqrMagnitude);
    }

    /// <summary>
    /// Performs melee attack swing using sword hitbox (Gambar 3.5 & GDD Section 3.3.2.3)
    /// </summary>
    public void Attack()
    {
        if (isAttacking || isDead)
            return;

        lastAttackTime = Time.time;

        // Trigger attack animation if available in controller
        animator.SetTrigger("Attack");

        attackCoroutine = StartCoroutine(AttackRoutine());
    }

    private IEnumerator AttackRoutine()
    {
        isAttacking = true;
        moveInput = Vector2.zero;
        if (rb != null)
            rb.velocity = Vector2.zero;
        if (animator != null)
            animator.SetFloat("Speed", 0f);

        if (attackHitDelay > 0f)
        {
            yield return new WaitForSeconds(attackHitDelay);
        }

        if (!isDead && !isMovementLocked)
        {
            // Determine center of attack hitbox
            Vector2 attackOrigin =
                attackPoint != null
                    ? (Vector2)attackPoint.position
                    : (Vector2)transform.position + (lastFacingDirection * 0.6f);

            // Detect all enemies within attack range
            Collider2D[] hits =
                enemyLayers != 0
                    ? Physics2D.OverlapCircleAll(attackOrigin, attackRange, enemyLayers)
                    : Physics2D.OverlapCircleAll(attackOrigin, attackRange);

            foreach (Collider2D hit in hits)
            {
                EnemyController enemy = hit.GetComponentInParent<EnemyController>();
                if (enemy != null && !enemy.IsDead)
                {
                    Debug.Log($"[PlayerController] Hit {enemy.name} for {attackDamage} damage.");
                    enemy.TakeDamage((int)attackDamage);
                }
            }
        }

        if (attackStopDelay > 0f)
        {
            yield return new WaitForSeconds(attackStopDelay);
        }

        isAttacking = false;
        attackCoroutine = null;
    }

    /// <summary>
    /// Reduces player health and evaluates death condition (Gambar 3.5)
    /// </summary>
    public void TakeDamage(int amount)
    {
        if (isDead)
            return;

        currentHP = Mathf.Max(0, currentHP - amount);
        Debug.Log($"[PlayerController] Took {amount} damage. Current HP: {currentHP}/{maxHP}");

        if (spriteRenderer != null)
        {
            if (hitFlashCoroutine != null)
                StopCoroutine(hitFlashCoroutine);
            hitFlashCoroutine = StartCoroutine(HitFlashRoutine());
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.SavePlayerStats(level, experience, maxHP, currentHP, attackDamage);
        }

        OnHealthChanged?.Invoke(currentHP, maxHP);

        if (UIManager.Instance != null)
        {
            UIManager.Instance.UpdateHealth(currentHP, maxHP);
        }

        if (currentHP <= 0)
        {
            Die();
        }
    }

    private IEnumerator HitFlashRoutine()
    {
        spriteRenderer.color = new Color(1f, 0.35f, 0.35f, 1f);
        yield return new WaitForSeconds(0.12f);
        if (spriteRenderer != null)
        {
            spriteRenderer.color = baseSpriteColor;
        }
        hitFlashCoroutine = null;
    }

    /// <summary>
    /// Adds Experience points and triggers LevelUp when threshold is reached (Gambar 3.5)
    /// </summary>
    public void GainExp(int amount)
    {
        if (isDead)
            return;

        experience += amount;
        Debug.Log($"[PlayerController] Gained {amount} EXP. Total: {experience}/{ExpToNextLevel}");

        while (experience >= ExpToNextLevel)
        {
            LevelUp();
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.SavePlayerStats(level, experience, maxHP, currentHP, attackDamage);
        }

        OnExpChanged?.Invoke(experience, ExpToNextLevel);

        if (UIManager.Instance != null)
        {
            UIManager.Instance.UpdateExperience(experience, ExpToNextLevel);
        }
    }

    public void ApplySwordUpgrade(float bonusDamage)
    {
        attackDamage += bonusDamage;
        Debug.Log($"[PlayerController] Equipped Steel Sword! Attack Damage is now {attackDamage}.");

        if (GameManager.Instance != null)
        {
            GameManager.Instance.SavePlayerStats(level, experience, maxHP, currentHP, attackDamage);
        }
    }

    public int Heal(int amount)
    {
        if (isDead || amount <= 0)
            return 0;

        int previousHP = currentHP;
        currentHP = Mathf.Min(maxHP, currentHP + amount);
        int healedAmount = currentHP - previousHP;

        if (healedAmount > 0)
        {
            Debug.Log(
                $"[PlayerController] Healed for {healedAmount} HP. Current HP: {currentHP}/{maxHP}"
            );

            if (GameManager.Instance != null)
            {
                GameManager.Instance.SavePlayerStats(
                    level,
                    experience,
                    maxHP,
                    currentHP,
                    attackDamage
                );
            }

            OnHealthChanged?.Invoke(currentHP, maxHP);

            if (UIManager.Instance != null)
            {
                UIManager.Instance.UpdateHealth(currentHP, maxHP);
            }
        }

        return healedAmount;
    }

    /// <summary>
    /// Levels up the character: increases max HP (+20), damage (+10), updates ContextInjector and GameManager.
    /// </summary>
    public void LevelUp()
    {
        experience -= ExpToNextLevel;
        level++;
        maxHP += 20; // GDD Section 3.3.2.3 (+20 HP per level)
        currentHP = maxHP; // Full heal upon level up
        attackDamage += 10f; // Attacks become visibly stronger

        Debug.Log(
            $"[PlayerController] LEVEL UP! Now Level {level}! Max HP: {maxHP}, Attack: {attackDamage}"
        );

        // Feedback: Bright particle effect & audio chime (GDD Section 3.3.2.3)
        if (levelUpParticle != null)
        {
            levelUpParticle.Play();
        }
        if (audioSource != null && levelUpAudio != null)
        {
            audioSource.PlayOneShot(levelUpAudio);
        }

        // Sync with AI ContextInjector & GameManager
        if (ContextInjector.Instance != null)
        {
            ContextInjector.Instance.UpdatePlayerLevel(level);
        }
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SavePlayerStats(level, experience, maxHP, currentHP, attackDamage);
        }

        OnHealthChanged?.Invoke(currentHP, maxHP);
        OnLevelUpEvent?.Invoke(level);

        if (UIManager.Instance != null)
        {
            UIManager.Instance.UpdateHealth(currentHP, maxHP);
            UIManager.Instance.UpdateLevel(level);
            UIManager.Instance.UpdateExperience(experience, ExpToNextLevel);
        }
    }

    public void Die()
    {
        if (isDead)
            return;
        isDead = true;

        Debug.LogWarning("[PlayerController] Player has died!");
        SetMovementLock(true);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.TriggerGameOver();
        }
    }

    // Public method for NPCController / GameManager to lock movement during dialogue
    public void SetMovementLock(bool locked)
    {
        isMovementLocked = locked;
        if (locked)
        {
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
            isAttacking = false;
            moveInput = Vector2.zero;
            if (rb != null)
                rb.velocity = Vector2.zero;
            if (animator != null)
                animator.SetFloat("Speed", 0f);
        }
    }

    public void SetNearbyNPC(NPCController npc)
    {
        nearbyNPC = npc;
    }

    public void ClearNearbyNPC(NPCController npc)
    {
        if (nearbyNPC == npc)
        {
            nearbyNPC = null;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        NPCController npc = other.GetComponentInParent<NPCController>();
        if (npc != null)
        {
            nearbyNPC = npc;
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        NPCController npc = other.GetComponentInParent<NPCController>();
        if (npc != null && nearbyNPC == npc)
        {
            nearbyNPC = null;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector2 origin =
            attackPoint != null
                ? (Vector2)attackPoint.position
                : (Vector2)transform.position + (lastFacingDirection * 0.6f);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(origin, attackRange);
    }
}
