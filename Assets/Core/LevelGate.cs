using UnityEngine;
using UnityEngine.SceneManagement;

/// Implementation for Scene 3 or The Forest Gate/Level Check (GDD & Gambar 3.1 Flowchart)
/// Preventing the player from entering the boss arena until level 5
[RequireComponent(typeof(Collider2D))]
public class LevelGate : MonoBehaviour
{
    [Header("Gate Settings")]
    [SerializeField] private int requiredLevel = 5;
    [SerializeField] private string bossSceneName = "Boss_Arena";
    [SerializeField] private GameObject lockedBarrierVisual = null;

    public bool IsPlayerAtGate { get; private set; }

    private bool isTransitioning = false;
    private bool showedDialogueFallback = false;

    private void Awake()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    private void Start()
    {
        UpdateGateStatus();
    }

    public void UpdateGateStatus()
    {
        bool isUnlocked = GameManager.Instance != null && GameManager.Instance.playerLevel >= requiredLevel;
        if (lockedBarrierVisual != null)
        {
            lockedBarrierVisual.SetActive(!isUnlocked);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player != null)
        {
            IsPlayerAtGate = true;
            AttemptPassThrough(player);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() != null)
        {
            IsPlayerAtGate = false;
            if (showedDialogueFallback && DialogueSystem.Instance != null)
            {
                DialogueSystem.Instance.Hide();
                showedDialogueFallback = false;
            }
        }
    }

    public bool AttemptPassThrough(PlayerController player)
    {
        if (player == null || isTransitioning)
            return false;

        int currentLevel = Mathf.Max(
            player.Level,
            GameManager.Instance != null ? GameManager.Instance.playerLevel : 1
        );

        if (currentLevel >= requiredLevel)
        {
            if (!Application.CanStreamedLevelBeLoaded(bossSceneName))
            {
                Debug.LogError(
                    $"[LevelGate] Scene '{bossSceneName}' cannot be loaded. Add it to File > Build Settings."
                );
                return false;
            }

            isTransitioning = true;
            player.SetMovementLock(true);
            Debug.Log($"[LevelGate] Access Granted: Player is Level {currentLevel}. Transitioning to {bossSceneName}.");

            if (GameManager.Instance != null)
            {
                GameManager.Instance.LoadScene(bossSceneName);
            }
            else
            {
                SceneManager.LoadScene(bossSceneName);
            }
            return true;
        }
        else
        {
            string lockedMessage =
                $"The Forest Gate is sealed. You are Level {currentLevel}. Reach Level {requiredLevel} to enter!";
            Debug.LogWarning($"[LevelGate] Access Denied: {lockedMessage}");

            if (DialogueSystem.Instance != null)
            {
                DialogueSystem.Instance.ShowFallback(lockedMessage);
                showedDialogueFallback = true;
            }
            else if (GameManager.Instance != null)
            {
                GameManager.Instance.ShowStatusBanner(lockedMessage, 3.5f);
            }
            return false;
        }
    }
}
