using UnityEngine;
using UnityEngine.UI;

/// Boss Enemy class based on Class Diagram Gambar 3.5.
/// Represents Ashen Fenrir with a two-phase fight and victory triggers.
public class BossEnemy : EnemyController
{
    [Header("Boss Specific Settings (Gambar 3.5)")]
    [SerializeField] private string bossName = "Ashen Fenrir";
    [SerializeField] private float phaseThreshold = 0.5f; // Enters phase 2 at 50% HP

    private bool isPhaseTwo = false;
    private GameObject bossHudCanvas;
    private Image bossHpFillImage;
    private Text bossTitleText;

    public string BossName => bossName;
    public bool IsPhaseTwo => isPhaseTwo;

    protected override void Awake()
    {
        showWorldHealthBar = false;
        respawns = false;

        // Apply Boss defaults unless explicitly overridden in the Inspector
        if (maxHP == 50) maxHP = 300;
        if (Mathf.Approximately(attackDamage, 10f)) attackDamage = 25f;
        if (expReward == 30) expReward = 500;

        base.Awake();
    }

    protected override void Start()
    {
        base.Start();
        CreateBossHealthBarUI();
    }

    public override void TakeDamage(int amount)
    {
        if (isDead) return;

        base.TakeDamage(amount);
        UpdateBossHealthBarUI();

        if (!isDead && !isPhaseTwo && currentHP <= maxHP * phaseThreshold)
        {
            EnterPhaseTwo();
        }
    }

    public virtual void EnterPhaseTwo()
    {
        isPhaseTwo = true;
        moveSpeed *= 1.35f;
        attackDamage *= 1.5f;
        attackCooldown *= 0.75f;

        baseSpriteColor = new Color(1f, 0.55f, 0.55f, 1f);
        if (spriteRenderer != null)
        {
            spriteRenderer.color = baseSpriteColor;
        }

        if (bossTitleText != null)
        {
            bossTitleText.text = $"{bossName.ToUpper()} — PHASE II (ENRAGED)";
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.ShowStatusBanner($"{bossName} enters PHASE TWO!", 3f);
        }

        Debug.Log($"[BossEnemy] {bossName} has entered PHASE TWO! Increased rage, speed, and damage!");
    }

    public virtual void TriggerVictorySequence()
    {
        Debug.Log($"[BossEnemy] {bossName} has been slain! Triggering Victory Sequence.");

        // Notify ContextInjector of boss defeat for lore consistency
        if (ContextInjector.Instance != null)
        {
            ContextInjector.Instance.SetBossDefeated(true);
        }

        // Notify GameManager to trigger victory state and unlock village victory dialogue
        if (GameManager.Instance != null)
        {
            GameManager.Instance.TriggerVictory();
        }
    }

    public override void Die()
    {
        if (isDead) return;
        DestroyBossHealthBarUI();
        TriggerVictorySequence();
        base.Die();
    }

    private void OnDestroy()
    {
        DestroyBossHealthBarUI();
    }

    private void CreateBossHealthBarUI()
    {
        DestroyBossHealthBarUI();

        bossHudCanvas = new GameObject("BossHealthBarCanvas");
        Canvas canvas = bossHudCanvas.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = bossHudCanvas.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        GameObject container = new GameObject("BossBarContainer");
        container.transform.SetParent(bossHudCanvas.transform, false);
        RectTransform containerRt = container.AddComponent<RectTransform>();
        containerRt.anchorMin = new Vector2(0.5f, 1f);
        containerRt.anchorMax = new Vector2(0.5f, 1f);
        containerRt.pivot = new Vector2(0.5f, 1f);
        containerRt.anchoredPosition = new Vector2(0f, -24f);
        containerRt.sizeDelta = new Vector2(760f, 70f);

        // Title
        GameObject titleObj = new GameObject("BossTitle");
        titleObj.transform.SetParent(container.transform, false);
        RectTransform titleRt = titleObj.AddComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 0.55f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.offsetMin = Vector2.zero;
        titleRt.offsetMax = Vector2.zero;

        bossTitleText = titleObj.AddComponent<Text>();
        bossTitleText.font = GetBuiltinFont();
        bossTitleText.fontSize = 24;
        bossTitleText.fontStyle = FontStyle.Bold;
        bossTitleText.alignment = TextAnchor.MiddleCenter;
        bossTitleText.color = new Color(1f, 0.88f, 0.88f, 1f);
        bossTitleText.text = bossName.ToUpper();

        // Bar frame
        GameObject frameObj = new GameObject("HPBarFrame");
        frameObj.transform.SetParent(container.transform, false);
        RectTransform frameRt = frameObj.AddComponent<RectTransform>();
        frameRt.anchorMin = new Vector2(0f, 0f);
        frameRt.anchorMax = new Vector2(1f, 0.45f);
        frameRt.offsetMin = Vector2.zero;
        frameRt.offsetMax = Vector2.zero;
        Image frameImg = frameObj.AddComponent<Image>();
        frameImg.color = new Color(0.1f, 0.1f, 0.12f, 0.9f);

        // Bar fill
        GameObject fillObj = new GameObject("HPBarFill");
        fillObj.transform.SetParent(frameObj.transform, false);
        RectTransform fillRt = fillObj.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(4f, 4f);
        fillRt.offsetMax = new Vector2(-4f, -4f);

        bossHpFillImage = fillObj.AddComponent<Image>();
        bossHpFillImage.sprite = GetWhiteSprite();
        bossHpFillImage.color = new Color(0.78f, 0.12f, 0.16f, 1f);
        bossHpFillImage.type = Image.Type.Filled;
        bossHpFillImage.fillMethod = Image.FillMethod.Horizontal;
        bossHpFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        bossHpFillImage.fillAmount = 1f;

        UpdateBossHealthBarUI();
    }

    private void UpdateBossHealthBarUI()
    {
        if (bossHpFillImage != null)
        {
            bossHpFillImage.fillAmount = maxHP > 0 ? Mathf.Clamp01((float)currentHP / maxHP) : 0f;
        }
    }

    private void DestroyBossHealthBarUI()
    {
        if (bossHudCanvas != null)
        {
            Destroy(bossHudCanvas);
            bossHudCanvas = null;
        }
    }

    private static Font GetBuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
        return font;
    }
}
