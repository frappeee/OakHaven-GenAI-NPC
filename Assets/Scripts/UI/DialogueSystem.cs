using System;
using System.Collections;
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
    [SerializeField]
    private float textScrollSpeed = 0.015f;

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
            textScrollSpeed = PlayerPrefs.GetFloat(
                MainMenuManager.PREF_TEXT_SPEED,
                textScrollSpeed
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
        textScrollSpeed = Mathf.Clamp(speed, 0.005f, 0.2f);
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
            dialogueText.text = "";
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
            dialogueText.text = fallbackMessage;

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
            dialogueText.text = "";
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
        if (dialogueText != null)
            dialogueText.text = "";
        if (string.IsNullOrEmpty(text))
        {
            typewriterCoroutine = null;
            yield break;
        }

        foreach (char c in text.ToCharArray())
        {
            if (dialogueText != null)
                dialogueText.text += c;
            yield return new WaitForSeconds(textScrollSpeed);
        }

        typewriterCoroutine = null;
    }
}
