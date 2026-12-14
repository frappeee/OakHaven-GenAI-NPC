using System;
using System.Collections;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DialogueSystem : MonoBehaviour
{
#pragma warning disable 0649
    [Header("UI References")]
    [SerializeField]
    private GameObject dialoguePanel;

    [SerializeField]
    private Image portraitImage;

    [SerializeField]
    private TextMeshProUGUI npcNameText;

    [SerializeField]
    private TextMeshProUGUI dialogueText;

    [SerializeField]
    private GameObject thinkingIndicator;

    [Header("Reactive Player Input UI")]
    [SerializeField]
    private GameObject playerInputRow;

    [SerializeField]
    private TMP_InputField playerInputField;

    [SerializeField]
    private Button sendButton;

#pragma warning restore 0649

    [Header("Dialogue Settings")]
    [Tooltip("Seconds per revealed character (lower = faster). 0.005 = 200 chars/sec.")]
    [SerializeField]
    private float textScrollSpeed = 0.005f;

    [SerializeField]
    private int maxInputCharacters = 120;

    private static DialogueSystem instance;
    public static DialogueSystem Instance
    {
        get
        {
            if (instance == null)
            {
                // finds DialogueSystem even if DialogueCanvas starts inactive in the Hierarchy
                instance = FindObjectOfType<DialogueSystem>(true);
            }
            return instance;
        }
    }

    public bool IsActive => dialoguePanel != null && dialoguePanel.activeInHierarchy;
    public bool IsInputFocused => playerInputField != null && playerInputField.isFocused;
    public bool IsTyping => typewriterCoroutine != null;

    /// Fired when the player submits a non-empty reply via the Send button or Enter key.
    public event Action<string> OnPlayerSubmitted;

    private Coroutine typewriterCoroutine;
    private bool isInputInteractable = false;

    private void Awake()
    {
        if (instance == null || instance == this)
        {
            instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        if (PlayerPrefs.HasKey(MainMenuManager.PREF_TEXT_SPEED))
        {
            SetTextScrollSpeed(
                PlayerPrefs.GetFloat(MainMenuManager.PREF_TEXT_SPEED, textScrollSpeed)
            );
        }

        ResolveInputReferences();
        BindInputListeners();
        SetInputState(visible: false, interactable: false);
    }

    private void OnDestroy()
    {
        UnbindInputListeners();
        if (instance == this)
        {
            instance = null;
        }
    }

    private void ResolveInputReferences()
    {
        if (playerInputRow == null)
        {
            Transform rowTransform = FindChildByName(transform, "PlayerInputRow");
            if (rowTransform != null)
            {
                playerInputRow = rowTransform.gameObject;
            }
        }

        if (playerInputField == null)
        {
            Transform inputTransform = FindChildByName(
                playerInputRow != null ? playerInputRow.transform : transform,
                "PlayerInputField"
            );
            if (inputTransform != null)
            {
                playerInputField = inputTransform.GetComponent<TMP_InputField>();
            }
        }

        if (sendButton == null)
        {
            Transform buttonTransform = FindChildByName(
                playerInputRow != null ? playerInputRow.transform : transform,
                "SendButton"
            );
            if (buttonTransform != null)
            {
                sendButton = buttonTransform.GetComponent<Button>();
            }
        }

        if (playerInputField != null && maxInputCharacters > 0)
        {
            playerInputField.characterLimit = maxInputCharacters;
        }
    }

    private static Transform FindChildByName(Transform root, string childName)
    {
        if (root == null)
            return null;

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == childName)
            {
                return child;
            }
        }
        return null;
    }

    private void BindInputListeners()
    {
        if (sendButton != null)
        {
            sendButton.onClick.RemoveListener(HandleSubmitButton);
            sendButton.onClick.AddListener(HandleSubmitButton);
        }

        if (playerInputField != null)
        {
            playerInputField.onSubmit.RemoveListener(HandleInputSubmit);
            playerInputField.onSubmit.AddListener(HandleInputSubmit);
        }
    }

    private void UnbindInputListeners()
    {
        if (sendButton != null)
        {
            sendButton.onClick.RemoveListener(HandleSubmitButton);
        }

        if (playerInputField != null)
        {
            playerInputField.onSubmit.RemoveListener(HandleInputSubmit);
        }
    }

    public void SetTextScrollSpeed(float speed)
    {
        textScrollSpeed = Mathf.Clamp(speed, 0.001f, 0.05f);
    }

    public static string SanitizeDialogueText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        // Remove all double quotation mark variants (ASCII, curly/typographic, guillemets)
        string cleaned = Regex.Replace(text, "[\"\u201C\u201D\u201E\u201F\u00AB\u00BB]", "");
        cleaned = cleaned.Trim();

        // Strip wrapping single quotation marks at the outer boundaries without touching contractions
        while (
            cleaned.Length >= 2
            && IsSingleQuote(cleaned[0])
            && IsSingleQuote(cleaned[cleaned.Length - 1])
        )
        {
            cleaned = cleaned.Substring(1, cleaned.Length - 2).Trim();
        }

        // Strip any stray leading single quote (e.g. "'Hello there!")
        while (cleaned.Length > 0 && IsSingleQuote(cleaned[0]))
        {
            cleaned = cleaned.Substring(1).TrimStart();
        }

        // Strip a stray trailing single quote after punctuation (e.g. "Hello there!'")
        while (
            cleaned.Length >= 2
            && IsSingleQuote(cleaned[cleaned.Length - 1])
            && !char.IsLetter(cleaned[cleaned.Length - 2])
        )
        {
            cleaned = cleaned.Substring(0, cleaned.Length - 1).TrimEnd();
        }

        // Collapse repeated horizontal spaces left behind by removed quotes
        cleaned = Regex.Replace(cleaned, @"[ \t]{2,}", " ").Trim();
        return cleaned;
    }

    private static bool IsSingleQuote(char c)
    {
        return c == '\'' || c == '\u2018' || c == '\u2019';
    }

    public void ShowThinking(string npcName, Sprite portrait = null)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        StopTypewriter();
        if (dialoguePanel != null)
            dialoguePanel.SetActive(true);
        if (npcNameText != null)
            npcNameText.text = npcName;
        if (portraitImage != null)
        {
            portraitImage.sprite = portrait;
            portraitImage.gameObject.SetActive(portrait != null);
        }
        if (dialogueText != null)
        {
            dialogueText.text = "";
            dialogueText.maxVisibleCharacters = int.MaxValue;
        }
        if (thinkingIndicator != null)
            thinkingIndicator.SetActive(true);

        ClearInputField();
        SetInputState(visible: false, interactable: false);
    }

    public void DisplayResponse(string text, bool allowPlayerInput = true)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        if (thinkingIndicator != null)
            thinkingIndicator.SetActive(false);
        StopTypewriter();

        SetInputState(visible: allowPlayerInput, interactable: allowPlayerInput);
        if (allowPlayerInput)
        {
            FocusInputField();
        }

        typewriterCoroutine = StartCoroutine(StreamText(text));
    }

    public void ShowFallback(
        string fallbackMessage =
            "Forgive me, adventurer. My mind is elsewhere... (Connection timeout)",
        bool allowPlayerInput = false
    )
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        StopTypewriter();
        if (dialoguePanel != null)
            dialoguePanel.SetActive(true);
        if (thinkingIndicator != null)
            thinkingIndicator.SetActive(false);
        if (dialogueText != null)
        {
            dialogueText.text = SanitizeDialogueText(fallbackMessage);
            dialogueText.maxVisibleCharacters = int.MaxValue;
        }

        SetInputState(visible: allowPlayerInput, interactable: allowPlayerInput);
        if (allowPlayerInput)
        {
            FocusInputField();
        }
    }

    public void Hide()
    {
        StopTypewriter();
        ClearInputField();
        SetInputState(visible: false, interactable: false);

        if (thinkingIndicator != null)
            thinkingIndicator.SetActive(false);
        if (dialoguePanel != null)
            dialoguePanel.SetActive(false);
        if (dialogueText != null)
        {
            dialogueText.text = "";
            dialogueText.maxVisibleCharacters = int.MaxValue;
        }
    }

    public void SetInputState(bool visible, bool interactable)
    {
        isInputInteractable = visible && interactable;

        if (playerInputRow != null)
        {
            playerInputRow.SetActive(visible);
        }

        if (playerInputField != null)
        {
            if (!isInputInteractable && playerInputField.isFocused)
            {
                playerInputField.DeactivateInputField();
            }
            playerInputField.interactable = isInputInteractable;
        }

        if (sendButton != null)
        {
            sendButton.interactable = isInputInteractable;
        }
    }

    public void FocusInputField()
    {
        if (playerInputField == null || !isInputInteractable || !playerInputField.gameObject.activeInHierarchy)
            return;

        playerInputField.Select();
        playerInputField.ActivateInputField();
    }

    private void ClearInputField()
    {
        if (playerInputField != null)
        {
            playerInputField.SetTextWithoutNotify("");
        }
    }

    private void HandleSubmitButton()
    {
        SubmitCurrentInput();
    }

    private void HandleInputSubmit(string _)
    {
        SubmitCurrentInput();
    }

    private void SubmitCurrentInput()
    {
        if (!isInputInteractable || playerInputField == null)
            return;

        string trimmedInput = playerInputField.text != null ? playerInputField.text.Trim() : "";
        if (string.IsNullOrEmpty(trimmedInput))
        {
            FocusInputField();
            return;
        }

        ClearInputField();
        SetInputState(visible: false, interactable: false);
        OnPlayerSubmitted?.Invoke(trimmedInput);
    }

    private void StopTypewriter()
    {
        if (typewriterCoroutine != null)
        {
            StopCoroutine(typewriterCoroutine);
            typewriterCoroutine = null;
        }
    }

    private IEnumerator StreamText(string text)
    {
        if (dialogueText == null)
        {
            typewriterCoroutine = null;
            yield break;
        }

        string cleanedText = SanitizeDialogueText(text);
        if (string.IsNullOrEmpty(cleanedText))
        {
            dialogueText.text = "";
            dialogueText.maxVisibleCharacters = int.MaxValue;
            typewriterCoroutine = null;
            yield break;
        }

        dialogueText.text = cleanedText;
        dialogueText.maxVisibleCharacters = 0;
        dialogueText.ForceMeshUpdate();

        int totalCharacters = dialogueText.textInfo.characterCount;
        if (totalCharacters <= 0)
        {
            totalCharacters = cleanedText.Length;
        }

        if (textScrollSpeed <= 0.0001f)
        {
            dialogueText.maxVisibleCharacters = int.MaxValue;
            typewriterCoroutine = null;
            yield break;
        }

        float elapsed = 0f;
        int visibleCharacters = 0;

        while (visibleCharacters < totalCharacters)
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            int targetVisible = Mathf.Min(
                totalCharacters,
                Mathf.FloorToInt(elapsed / textScrollSpeed)
            );
            if (targetVisible > visibleCharacters)
            {
                visibleCharacters = targetVisible;
                dialogueText.maxVisibleCharacters = visibleCharacters;
            }
            yield return null;
        }

        dialogueText.maxVisibleCharacters = int.MaxValue;
        typewriterCoroutine = null;
    }
}
