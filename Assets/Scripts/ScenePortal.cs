using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent(typeof(Collider2D))]
public class ScenePortal : MonoBehaviour
{
    private sealed class TransitionRunner : MonoBehaviour { }

    [Header("Portal Settings")]
    [SerializeField]
    private string targetSceneName = "Forest";

    [Header("Transition Settings")]
    [Tooltip("Brief pause before the fade-out begins (seconds).")]
    [SerializeField]
    private float transitionDelay = 0.1f;

    [Tooltip("Duration to fade to black before loading the target scene (seconds).")]
    [SerializeField]
    private float fadeOutDuration = 0.4f;

    [Tooltip("Brief hold on the black screen after the new scene loads so player position and camera settle (seconds).")]
    [SerializeField]
    private float blackScreenHoldDuration = 0.1f;

    [Tooltip("Duration to fade back in after the new scene loads (seconds).")]
    [SerializeField]
    private float fadeInDuration = 0.4f;

    [SerializeField]
    private Color fadeColor = Color.black;

    [Header("Return Spawn Settings")]
    [Tooltip("Optional exact point where the player returns when coming back to this scene. Leave empty to use the exact position where the player left.")]
    [SerializeField]
    private Transform returnSpawnPoint;

    [Tooltip("Optional offset applied to the saved return position.")]
    [SerializeField]
    private Vector2 returnOffset = Vector2.zero;

    private static readonly Dictionary<string, Vector3> savedReturnPositions = new Dictionary<string, Vector3>();
    private static int spawnGraceEndFrame = -1;
    private static float spawnGraceEndTime = -1f;
    private static bool sceneLoadedHookRegistered = false;
    private static bool isGlobalTransitioning = false;

    private bool isTransitioning = false;
    private bool waitingForPlayerExit = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        savedReturnPositions.Clear();
        spawnGraceEndFrame = -1;
        spawnGraceEndTime = -1f;
        isGlobalTransitioning = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        sceneLoadedHookRegistered = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneLoadedHook()
    {
        if (!sceneLoadedHookRegistered)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            sceneLoadedHookRegistered = true;
        }
    }

    public static void ClearSavedReturnPositions()
    {
        savedReturnPositions.Clear();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu")
        {
            savedReturnPositions.Clear();
            return;
        }

        if (savedReturnPositions.TryGetValue(scene.name, out Vector3 savedPos))
        {
            savedReturnPositions.Remove(scene.name);

            PlayerController player = Object.FindObjectOfType<PlayerController>();
            if (player != null)
            {
                Vector3 targetPos = new Vector3(savedPos.x, savedPos.y, player.transform.position.z);
                player.transform.position = targetPos;

                if (player.TryGetComponent<Rigidbody2D>(out Rigidbody2D rb))
                {
                    rb.position = targetPos;
                    rb.velocity = Vector2.zero;
                }

                Physics2D.SyncTransforms();

                spawnGraceEndFrame = Time.frameCount + 10;
                spawnGraceEndTime = Time.time + 0.5f;

                Debug.Log($"[ScenePortal] Restored player to return position {targetPos} in '{scene.name}'.");
            }
        }
    }

    private void Awake()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (isTransitioning || isGlobalTransitioning)
            return;

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null && !other.CompareTag("Player"))
            return;

        if (Time.frameCount <= spawnGraceEndFrame || Time.time < spawnGraceEndTime)
        {
            waitingForPlayerExit = true;
            return;
        }

        if (waitingForPlayerExit)
            return;

        if (string.IsNullOrWhiteSpace(targetSceneName))
        {
            Debug.LogError($"[ScenePortal] Target scene name is empty on '{gameObject.name}'.");
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(targetSceneName))
        {
            Debug.LogError(
                $"[ScenePortal] Scene '{targetSceneName}' cannot be loaded. Verify the scene name and ensure it is added and enabled in File > Build Settings."
            );
            return;
        }

        string currentSceneName = SceneManager.GetActiveScene().name;
        Vector3 returnPos = returnSpawnPoint != null
            ? returnSpawnPoint.position
            : (player != null ? player.transform.position : other.transform.position);
        returnPos += new Vector3(returnOffset.x, returnOffset.y, 0f);
        savedReturnPositions[currentSceneName] = returnPos;

        isTransitioning = true;
        isGlobalTransitioning = true;

        if (player != null)
        {
            player.SetMovementLock(true);
        }

        Debug.Log($"[ScenePortal] Transitioning to scene: {targetSceneName}");
        StartSceneTransition(targetSceneName);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() != null || other.CompareTag("Player"))
        {
            waitingForPlayerExit = false;
        }
    }

    private void StartSceneTransition(string sceneName)
    {
        GameObject overlayRoot = new GameObject("ScenePortalTransitionOverlay");
        DontDestroyOnLoad(overlayRoot);

        Canvas canvas = overlayRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;

        CanvasScaler scaler = overlayRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        CanvasGroup overlayGroup = overlayRoot.AddComponent<CanvasGroup>();
        overlayGroup.alpha = 0f;
        overlayGroup.blocksRaycasts = true;

        GameObject imageObj = new GameObject("FadeImage");
        imageObj.transform.SetParent(overlayRoot.transform, false);

        RectTransform rt = imageObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image img = imageObj.AddComponent<Image>();
        img.color = fadeColor;
        img.raycastTarget = true;

        TransitionRunner runner = overlayRoot.AddComponent<TransitionRunner>();
        runner.StartCoroutine(
            TransitionRoutine(
                overlayRoot,
                overlayGroup,
                sceneName,
                transitionDelay,
                fadeOutDuration,
                blackScreenHoldDuration,
                fadeInDuration
            )
        );
    }

    private static IEnumerator TransitionRoutine(
        GameObject overlayRoot,
        CanvasGroup overlayGroup,
        string sceneName,
        float delay,
        float fadeOut,
        float holdDuration,
        float fadeIn
    )
    {
        if (delay > 0f)
        {
            yield return new WaitForSecondsRealtime(delay);
        }

        if (fadeOut > 0f)
        {
            float elapsed = 0f;
            while (elapsed < fadeOut)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeOut);
                overlayGroup.alpha = t * t * (3f - 2f * t);
                yield return null;
            }
        }
        overlayGroup.alpha = 1f;

        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(sceneName);
        if (asyncLoad != null)
        {
            while (!asyncLoad.isDone)
            {
                yield return null;
            }
        }
        else
        {
            SceneManager.LoadScene(sceneName);
            yield return null;
        }

        yield return null;

        if (holdDuration > 0f)
        {
            yield return new WaitForSecondsRealtime(holdDuration);
        }

        if (fadeIn > 0f)
        {
            float elapsed = 0f;
            while (elapsed < fadeIn)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeIn);
                float eased = t * t * (3f - 2f * t);
                overlayGroup.alpha = 1f - eased;
                yield return null;
            }
        }

        overlayGroup.alpha = 0f;
        overlayGroup.blocksRaycasts = false;
        isGlobalTransitioning = false;
        Destroy(overlayRoot);
    }
}
