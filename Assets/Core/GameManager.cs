using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum GameState
{
    Playing,
    Dialogue,
    GameOver,
    Victory
}

/// This is the core Game Manager based on Class Diagram Gambar 3.5
/// which will track the current scene, player level, level-based gating and global game state
public class GameManager : MonoBehaviour
{
    private static GameManager instance;
    private static bool isQuitting = false;

    public static GameManager Instance
    {
        get
        {
            if (isQuitting)
                return null;

            if (instance == null)
            {
                instance = FindObjectOfType<GameManager>();
                if (instance == null)
                {
                    GameObject go = new GameObject("[GameManager]");
                    instance = go.AddComponent<GameManager>();
                }
            }
            return instance;
        }
        private set => instance = value;
    }

    [Header("Game State (Gambar 3.5)")]
    public string currentScene = "Village_Hub";
    public int playerLevel = 1;
    public int playerMaxHP = 100;
    public int playerCurrentHP = 100;
    public int playerExperience = 0;
    public float playerAttackDamage = 25f;
    public bool bossUnlocked = false;
    public bool bossDefeated = false;
    public bool hasInitialSword = false;
    public bool hasSavedPlayerStats = false;
    public GameState gameState = GameState.Playing;

    [Header("Progression Rules (GDD)")]
    public const int REQUIRED_LEVEL_FOR_BOSS = 5;

    public event Action<int> OnPlayerLevelChanged;
    public event Action<GameState> OnGameStateChanged;

    private GameObject activeEndOverlay;
    private GameObject activeBannerRoot;
    private Coroutine bannerCoroutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        instance = null;
        isQuitting = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void EnsureGameManagerExists()
    {
        if (!isQuitting && instance == null)
        {
            _ = Instance;
        }
    }

    private void Awake()
    {
        if (instance == null || instance == this)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        currentScene = SceneManager.GetActiveScene().name;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnApplicationQuit()
    {
        isQuitting = true;
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        currentScene = scene.name;
        DestroyActiveEndOverlay();
        DestroyActiveBanner();

        if (scene.name == "MainMenu")
        {
            ResetRunState();
        }
        else
        {
            gameState = GameState.Playing;
            SyncContextInjector();
        }

        Debug.Log($"[GameManager] Loaded scene: {currentScene}");
    }

    public void SavePlayerStats(int level, int exp, int maxHP, int currentHP, float attackDamage)
    {
        bool levelChanged = playerLevel != level;

        playerLevel = Mathf.Max(1, level);
        playerExperience = Mathf.Max(0, exp);
        playerMaxHP = Mathf.Max(1, maxHP);
        playerCurrentHP = Mathf.Clamp(currentHP, 0, playerMaxHP);
        playerAttackDamage = attackDamage;
        hasSavedPlayerStats = true;

        CheckLevelGate();
        SyncContextInjector();

        if (levelChanged)
        {
            OnPlayerLevelChanged?.Invoke(playerLevel);
        }
    }

    public void SetPlayerLevel(int newLevel)
    {
        playerLevel = Mathf.Max(1, newLevel);
        CheckLevelGate();
        SyncContextInjector();

        OnPlayerLevelChanged?.Invoke(playerLevel);
    }

    private void SyncContextInjector()
    {
        if (ContextInjector.Instance != null)
        {
            ContextInjector.Instance.UpdatePlayerLevel(playerLevel);
            ContextInjector.Instance.UpdatePlayerHealth(playerCurrentHP, playerMaxHP);
            ContextInjector.Instance.SetBossDefeated(bossDefeated);
            ContextInjector.Instance.SetHasInitialSword(hasInitialSword);
        }
    }

    public void GrantInitialSword(float bonusDamage = 15f)
    {
        if (hasInitialSword)
            return;

        hasInitialSword = true;
        playerAttackDamage += bonusDamage;
        hasSavedPlayerStats = true;

        PlayerController player = FindObjectOfType<PlayerController>();
        if (player != null)
        {
            player.ApplySwordUpgrade(bonusDamage);
            playerAttackDamage = player.AttackDamage;
        }

        SyncContextInjector();
        ShowStatusBanner($"Received Steel Sword from Garrick! (+{bonusDamage:0} Attack Damage)", 4f);
        Debug.Log($"[GameManager] Agentic Action: Granted initial Steel Sword (+{bonusDamage} DMG). Total DMG: {playerAttackDamage}");
    }

    public bool HealPlayer(int healAmount = 0)
    {
        PlayerController player = FindObjectOfType<PlayerController>();
        int maxHp = player != null ? player.MaxHP : playerMaxHP;
        int amountToHeal = healAmount > 0 ? healAmount : maxHp;

        int actualHealed;
        if (player != null)
        {
            actualHealed = player.Heal(amountToHeal);
            playerCurrentHP = player.CurrentHP;
            playerMaxHP = player.MaxHP;
        }
        else
        {
            int previousHP = playerCurrentHP;
            playerCurrentHP = Mathf.Min(playerMaxHP, playerCurrentHP + amountToHeal);
            actualHealed = playerCurrentHP - previousHP;
        }

        hasSavedPlayerStats = true;
        SyncContextInjector();

        if (actualHealed > 0)
        {
            ShowStatusBanner($"Father Dennis restored your health! (+{actualHealed} HP)", 4f);
            Debug.Log($"[GameManager] Agentic Action: Healed player for +{actualHealed} HP ({playerCurrentHP}/{playerMaxHP}).");
            return true;
        }

        ShowStatusBanner("Father Dennis blessed your spirit! (HP Already Full)", 3f);
        Debug.Log("[GameManager] Agentic Action: HEAL_PLAYER triggered while player HP was already full.");
        return false;
    }

    /// checks whether the player meets the Level 5 gate requirement (GDD Section 3.3.3 & Gambar 3.5).
    public bool CheckLevelGate()
    {
        if (playerLevel >= REQUIRED_LEVEL_FOR_BOSS)
        {
            bossUnlocked = true;
            return true;
        }
        bossUnlocked = false;
        return false;
    }

    public void LoadScene(string sceneName)
    {
        Debug.Log($"[GameManager] Loading scene: {sceneName}");
        SceneManager.LoadScene(sceneName);
    }

    public void TriggerGameOver()
    {
        if (gameState == GameState.GameOver)
            return;

        gameState = GameState.GameOver;
        Debug.Log("[GameManager] GAME OVER: Player HP reached zero.");
        OnGameStateChanged?.Invoke(gameState);

        ShowEndScreenOverlay(
            title: "YOU DIED",
            subtitle: "The wolves of Aethelgard proved too fierce.",
            accentColor: new Color(0.85f, 0.2f, 0.2f, 1f),
            includeRetryButton: true
        );
    }

    public void TriggerVictory()
    {
        if (gameState == GameState.Victory)
            return;

        bossDefeated = true;
        gameState = GameState.Victory;
        Debug.Log("[GameManager] VICTORY: Boss Ashen Fenrir has been defeated!");
        SyncContextInjector();
        OnGameStateChanged?.Invoke(gameState);

        ShowEndScreenOverlay(
            title: "ASHEN FENRIR SLAIN!",
            subtitle: "Oakhaven is saved! Return to the village to speak with the villagers.",
            accentColor: new Color(0.95f, 0.78f, 0.22f, 1f),
            includeRetryButton: false
        );
    }

    public void SetGameState(GameState newState)
    {
        gameState = newState;
        OnGameStateChanged?.Invoke(gameState);
    }

    public void ResetRunState()
    {
        playerLevel = 1;
        playerExperience = 0;
        playerMaxHP = 100;
        playerCurrentHP = 100;
        playerAttackDamage = 25f;
        bossUnlocked = false;
        bossDefeated = false;
        hasInitialSword = false;
        hasSavedPlayerStats = false;
        gameState = GameState.Playing;

        ScenePortal.ClearSavedReturnPositions();
        DestroyActiveEndOverlay();
        SyncContextInjector();
    }

    public void RetryCurrentScene()
    {
        DestroyActiveEndOverlay();
        playerCurrentHP = playerMaxHP;
        gameState = GameState.Playing;
        LoadScene(SceneManager.GetActiveScene().name);
    }

    public void ReturnToVillageHub()
    {
        DestroyActiveEndOverlay();
        playerCurrentHP = playerMaxHP;
        gameState = GameState.Playing;
        ScenePortal.ClearSavedReturnPositions();
        LoadScene("Village_Hub");
    }

    public void ReturnToMainMenu()
    {
        ResetRunState();
        LoadScene("MainMenu");
    }

    public void ShowStatusBanner(string message, float duration = 3.5f)
    {
        if (string.IsNullOrEmpty(message))
            return;

        if (bannerCoroutine != null)
        {
            StopCoroutine(bannerCoroutine);
            bannerCoroutine = null;
        }

        DestroyActiveBanner();
        bannerCoroutine = StartCoroutine(ShowStatusBannerRoutine(message, duration));
    }

    private IEnumerator ShowStatusBannerRoutine(string message, float duration)
    {
        GameObject canvasObj = new GameObject("StatusBannerCanvas");
        DontDestroyOnLoad(canvasObj);
        activeBannerRoot = canvasObj;

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 950;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        GameObject panelObj = new GameObject("BannerPanel");
        panelObj.transform.SetParent(canvasObj.transform, false);

        RectTransform panelRt = panelObj.AddComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 1f);
        panelRt.anchorMax = new Vector2(0.5f, 1f);
        panelRt.pivot = new Vector2(0.5f, 1f);
        panelRt.anchoredPosition = new Vector2(0f, -36f);
        panelRt.sizeDelta = new Vector2(960f, 76f);

        Image bg = panelObj.AddComponent<Image>();
        bg.color = new Color(0.06f, 0.06f, 0.08f, 0.85f);
        bg.raycastTarget = false;

        GameObject textObj = new GameObject("BannerText");
        textObj.transform.SetParent(panelObj.transform, false);

        RectTransform textRt = textObj.AddComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(24f, 10f);
        textRt.offsetMax = new Vector2(-24f, -10f);

        Text label = textObj.AddComponent<Text>();
        label.font = GetBuiltinFont();
        label.fontSize = 26;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.text = message;
        label.raycastTarget = false;

        yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, duration));

        DestroyActiveBanner();
        bannerCoroutine = null;
    }

    private void ShowEndScreenOverlay(string title, string subtitle, Color accentColor, bool includeRetryButton)
    {
        DestroyActiveEndOverlay();
        EnsureEventSystemExists();

        GameObject canvasObj = new GameObject("GameEndOverlayCanvas");
        DontDestroyOnLoad(canvasObj);
        activeEndOverlay = canvasObj;

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        canvasObj.AddComponent<GraphicRaycaster>();

        // Full-screen dim backdrop
        GameObject backdropObj = new GameObject("Backdrop");
        backdropObj.transform.SetParent(canvasObj.transform, false);
        RectTransform backdropRt = backdropObj.AddComponent<RectTransform>();
        backdropRt.anchorMin = Vector2.zero;
        backdropRt.anchorMax = Vector2.one;
        backdropRt.offsetMin = Vector2.zero;
        backdropRt.offsetMax = Vector2.zero;
        Image backdropImg = backdropObj.AddComponent<Image>();
        backdropImg.color = new Color(0f, 0f, 0f, 0.72f);

        // Center card
        GameObject cardObj = new GameObject("EndScreenCard");
        cardObj.transform.SetParent(backdropObj.transform, false);
        RectTransform cardRt = cardObj.AddComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(720f, includeRetryButton ? 420f : 360f);
        Image cardImg = cardObj.AddComponent<Image>();
        cardImg.color = new Color(0.11f, 0.11f, 0.14f, 0.96f);

        Font font = GetBuiltinFont();

        // Title
        CreateOverlayText(
            cardObj.transform,
            "TitleText",
            title,
            font,
            50,
            FontStyle.Bold,
            accentColor,
            new Vector2(0f, includeRetryButton ? 120f : 95f),
            new Vector2(660f, 70f)
        );

        // Subtitle
        CreateOverlayText(
            cardObj.transform,
            "SubtitleText",
            subtitle,
            font,
            24,
            FontStyle.Normal,
            new Color(0.92f, 0.92f, 0.92f, 1f),
            new Vector2(0f, includeRetryButton ? 45f : 20f),
            new Vector2(640f, 70f)
        );

        if (includeRetryButton)
        {
            CreateOverlayButton(cardObj.transform, "RetryButton", "Retry", font, new Vector2(0f, -40f), RetryCurrentScene);
            CreateOverlayButton(cardObj.transform, "ReturnVillageButton", "Return to Village", font, new Vector2(0f, -108f), ReturnToVillageHub);
            CreateOverlayButton(cardObj.transform, "MainMenuButton", "Main Menu", font, new Vector2(0f, -176f), ReturnToMainMenu);
        }
        else
        {
            CreateOverlayButton(cardObj.transform, "ReturnVillageButton", "Return to Village", font, new Vector2(0f, -65f), ReturnToVillageHub);
            CreateOverlayButton(cardObj.transform, "MainMenuButton", "Main Menu", font, new Vector2(0f, -135f), ReturnToMainMenu);
        }
    }

    private void CreateOverlayText(
        Transform parent,
        string objectName,
        string content,
        Font font,
        int fontSize,
        FontStyle fontStyle,
        Color color,
        Vector2 anchoredPos,
        Vector2 size
    )
    {
        GameObject textObj = new GameObject(objectName);
        textObj.transform.SetParent(parent, false);

        RectTransform rt = textObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Text text = textObj.AddComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = color;
        text.text = content;
    }

    private void CreateOverlayButton(
        Transform parent,
        string objectName,
        string label,
        Font font,
        Vector2 anchoredPos,
        UnityEngine.Events.UnityAction onClickAction
    )
    {
        GameObject btnObj = new GameObject(objectName);
        btnObj.transform.SetParent(parent, false);

        RectTransform rt = btnObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(320f, 52f);

        Image btnImg = btnObj.AddComponent<Image>();
        btnImg.color = new Color(0.24f, 0.25f, 0.30f, 1f);

        Button btn = btnObj.AddComponent<Button>();
        ColorBlock colors = btn.colors;
        colors.normalColor = new Color(0.24f, 0.25f, 0.30f, 1f);
        colors.highlightedColor = new Color(0.36f, 0.38f, 0.45f, 1f);
        colors.pressedColor = new Color(0.18f, 0.19f, 0.22f, 1f);
        btn.colors = colors;
        btn.onClick.AddListener(onClickAction);

        CreateOverlayText(btnObj.transform, "Label", label, font, 24, FontStyle.Bold, Color.white, Vector2.zero, new Vector2(300f, 44f));
    }

    private void EnsureEventSystemExists()
    {
        if (EventSystem.current == null && FindObjectOfType<EventSystem>() == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<StandaloneInputModule>();
        }
    }

    private void DestroyActiveEndOverlay()
    {
        if (activeEndOverlay != null)
        {
            Destroy(activeEndOverlay);
            activeEndOverlay = null;
        }
    }

    private void DestroyActiveBanner()
    {
        if (activeBannerRoot != null)
        {
            Destroy(activeBannerRoot);
            activeBannerRoot = null;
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
