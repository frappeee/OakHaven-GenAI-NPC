using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

[RequireComponent(typeof(CircleCollider2D))]
public class NPCController : MonoBehaviour
{
    [Header("NPC Persona (UC-04)")]
    [SerializeField] private string npcName = "Village Elder";
    [SerializeField] private string npcRole = "weary leader of Oakhaven";
    
    [Tooltip("Tags to retrieve from LoreDatabase.json (e.g., 'general', 'elder', 'blacksmith', 'baker', 'fisherman')")]
    [SerializeField] private List<string> npcKnowledgeTags = new List<string> { "general", "elder" };

    [Header("Conversation Memory & Multi-Turn (Gambar 3.6)")]
    [SerializeField] private ConversationHistory conversationHistory = new ConversationHistory();
    [SerializeField] private string lastNPCResponse = "";
    [Tooltip("If enabled, the NPC will ask the player a question to trigger a multi-turn interaction")]
    [SerializeField] private bool asksQuestionToPlayer = false;
    [SerializeField] private string questionPrompt = "Warn the adventurer about the boss Ashen Fenrir and remind them they need to reach Level 5 to defeat it based on their current level.";

    [Header("Agentic Actions")]
    [SerializeField] private bool enableAgenticActions = true;
    [SerializeField] private float swordDamageBonus = 15f;
    [Tooltip("0 = full heal; > 0 = specific HP restored by [ACTION:HEAL_PLAYER]")]
    [SerializeField] private int healAmount = 0;

    private bool isPlayerInRange = false;
    private bool isGenerating = false;
private bool isSubscribedToDialogueInput = false;
    private static int lastGlobalInteractFrame = -1;
    private static NPCController activeDialogueNPC = null;
    private PlayerController nearbyPlayer;
    private PlayerController lockedPlayer;

    private void Awake()
    {
        CircleCollider2D circle = GetComponent<CircleCollider2D>();
        if (circle != null)
        {
            circle.isTrigger = true;
        }
    }

    private void Update()
    {
        if (isGenerating) return;

        bool dialogueOpen = DialogueSystem.Instance != null && DialogueSystem.Instance.IsActive;
        bool isTypingInInput = DialogueSystem.Instance != null && DialogueSystem.Instance.IsInputFocused;

        // Allow closing an active dialogue with Escape anytime, or E when not typing in the input box
        if (dialogueOpen && (activeDialogueNPC == this || activeDialogueNPC == null))
        {
            if (Input.GetKeyDown(KeyCode.Escape) || (!isTypingInInput && Input.GetKeyDown(KeyCode.E)))
            {
                OnInteractKeyPressed();
                return;
            }
        }

        if (!dialogueOpen && !isTypingInInput && isPlayerInRange && Input.GetKeyDown(KeyCode.E))
        {
            OnInteractKeyPressed();
        }
    }

    public void OnInteractKeyPressed()
    {
        // Static frame guard prevents another overlapping NPC (or PlayerController + NPCController)
        // from closing and immediately re-opening dialogue in the same frame.
        if (isGenerating || lastGlobalInteractFrame == Time.frameCount) return;
        lastGlobalInteractFrame = Time.frameCount;

        if (DialogueSystem.Instance == null)
        {
            Debug.LogError("[NPCController] DialogueSystem.Instance is missing in the scene.");
            return;
        }

        // If dialogue is currently open and finished generating, close it and unlock the player
        if (DialogueSystem.Instance.IsActive)
        {
            if (activeDialogueNPC != null && activeDialogueNPC != this)
            {
                activeDialogueNPC.CloseDialogue();
            }
            else
            {
                CloseDialogue();
            }
            return;
        }

        activeDialogueNPC = this;
        StartCoroutine(StartInteraction());
    }

    private IEnumerator StartInteraction()
    {
        isGenerating = true;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetGameState(GameState.Dialogue);
        }

        if (nearbyPlayer != null)
        {
            lockedPlayer = nearbyPlayer;
            lockedPlayer.SetMovementLock(true);
        }

        DialogueSystem.Instance.ShowThinking(npcName);
        SubscribeToDialogueInput();

        // Fallback check for ContextInjector and OllamaAPIClient
        if (ContextInjector.Instance == null || OllamaAPIClient.Instance == null)
        {
            Debug.LogError("[NPCController] ContextInjector or OllamaAPIClient is missing from the scene.");
            DialogueSystem.Instance.ShowFallback("Error: System middleware missing.");
            CloseDialogue();
            yield break;
        }

        // Determine prompt based on whether NPC asks a question or greets (skip pre-boss question after victory)
        bool bossAlreadyDefeated = GameManager.Instance != null && GameManager.Instance.bossDefeated;
        string promptToSend = (asksQuestionToPlayer && !bossAlreadyDefeated && !string.IsNullOrWhiteSpace(questionPrompt))
            ? questionPrompt
            : "Greet the adventurer from your perspective and speak about the current situation.";

        // Pass this specific NPC's name, role, and knowledge tags to ContextInjector
        PromptPayload payload = ContextInjector.Instance.AssemblePayload(
            npcName,
            npcRole,
            npcKnowledgeTags,
            promptToSend,
            conversationHistory
        );

        yield return StartCoroutine(OllamaAPIClient.Instance.PostAsync(
            payload,
            onComplete: (response, tps) =>
            {
                lastNPCResponse = ProcessAgenticActions(response);
                conversationHistory.Append("assistant", lastNPCResponse);
                DialogueSystem.Instance.DisplayResponse(lastNPCResponse);
                isGenerating = false;
            },
            onTimeout: () =>
            {
                DialogueSystem.Instance.ShowFallback("Sorry. I'm Busy (Server Timeout)");
                isGenerating = false;
            }
        ));

        // Failsafe in case PostAsync exited early (e.g. client was busy)
        isGenerating = false;
    }

    private string ProcessAgenticActions(string rawResponse, string playerInput = "")
    {
        if (string.IsNullOrEmpty(rawResponse))
            return "...";

        bool triggeredGiveSword = false;
        bool triggeredHealPlayer = false;

        if (enableAgenticActions)
        {
            MatchCollection matches = Regex.Matches(rawResponse, @"\[ACTION:\s*([A-Za-z0-9_]+)\s*\]", RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                string actionName = match.Groups[1].Value.Trim().ToUpperInvariant();
                if (actionName == "GIVE_SWORD")
                {
                    triggeredGiveSword = true;
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.GrantInitialSword(swordDamageBonus);
                    }
                }
                else if (actionName == "HEAL_PLAYER" || actionName == "GIVE_POTION")
                {
                    triggeredHealPlayer = true;
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.HealPlayer(healAmount);
                    }
                }
            }
        }

        string cleaned = Regex.Replace(rawResponse, @"\s*\[ACTION:\s*[A-Za-z0-9_]+\s*\]\s*", " ", RegexOptions.IgnoreCase).Trim();
        cleaned = DialogueSystem.SanitizeDialogueText(cleaned);
        if (string.IsNullOrEmpty(cleaned))
        {
            cleaned = "...";
        }

        // 1B model safeguard: if the Blacksmith mentions giving a sword/blade (or on repeat visit) without emitting the exact tag
        if (
            enableAgenticActions
            && !triggeredGiveSword
            && HasKnowledgeTag("blacksmith")
            && GameManager.Instance != null
            && !GameManager.Instance.hasInitialSword
        )
        {
            bool mentionsSword =
                cleaned.IndexOf("sword", StringComparison.OrdinalIgnoreCase) >= 0
                || cleaned.IndexOf("blade", StringComparison.OrdinalIgnoreCase) >= 0;

            if (mentionsSword || conversationHistory.turns.Count >= 1)
            {
                Debug.Log("[NPCController] 1B agentic safeguard triggered GIVE_SWORD from Blacksmith dialogue.");
                GameManager.Instance.GrantInitialSword(swordDamageBonus);
            }
        }

        // 1B model safeguard: Priest (primary) or Merchant (fallback when no Priest is in the scene) heals a wounded player or responds to an explicit heal request
        bool isPriestHealer = HasKnowledgeTag("priest") || HasKnowledgeTag("healing");
        bool isMerchantFallbackHealer = !isPriestHealer && HasKnowledgeTag("merchant") && !HasActivePriestInScene();

        if (
            enableAgenticActions
            && !triggeredHealPlayer
            && (isPriestHealer || isMerchantFallbackHealer)
            && GameManager.Instance != null
        )
        {
            bool isWounded = GameManager.Instance.playerCurrentHP < GameManager.Instance.playerMaxHP;
            bool playerRequestedHeal = ContainsAnyKeyword(
                playerInput,
                "heal",
                "potion",
                "hurt",
                "wounded",
                "injured",
                "hp",
                "health",
                "bless",
                "tonic",
                "elixir"
            );
            bool npcMentionsHeal = ContainsAnyKeyword(
                cleaned,
                "heal",
                "potion",
                "restore",
                "mend",
                "vitality",
                "remedy",
                "drink",
                "tonic",
                "elixir"
            );

            if ((isWounded && (npcMentionsHeal || playerRequestedHeal)) || playerRequestedHeal)
            {
                string healerRole = isPriestHealer ? "Priest" : "Merchant (fallback)";
                Debug.Log($"[NPCController] 1B agentic safeguard triggered HEAL_PLAYER from {healerRole} dialogue.");
                GameManager.Instance.HealPlayer(healAmount);
            }
        }

        return cleaned;
    }

    private static bool ContainsAnyKeyword(string source, params string[] keywords)
    {
        if (string.IsNullOrEmpty(source) || keywords == null)
            return false;

        foreach (string keyword in keywords)
        {
            if (source.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    public static bool HasActivePriestInScene()
    {
        NPCController[] npcs = FindObjectsOfType<NPCController>();
        foreach (NPCController npc in npcs)
        {
            if (npc != null && npc.isActiveAndEnabled && npc.HasKnowledgeTag("priest"))
            {
                return true;
            }
        }
        return false;
    }

    private bool HasKnowledgeTag(string targetTag)
    {
        if (npcKnowledgeTags == null || string.IsNullOrEmpty(targetTag))
            return false;

        foreach (string tag in npcKnowledgeTags)
        {
            if (string.Equals(tag, targetTag, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Multi-turn questioning handler: allows player to reply to the NPC question.
    /// Used for advisor's requested interactive feature and Gambar 3.6 ConversationHistory.
    /// </summary>
    public void SubmitPlayerReply(string playerReply)
    {
        if (isGenerating || string.IsNullOrWhiteSpace(playerReply)) return;
        StartCoroutine(ProcessPlayerReply(playerReply));
    }

    private IEnumerator ProcessPlayerReply(string playerReply)
    {
        isGenerating = true;
        string trimmedReply = playerReply.Trim();
        conversationHistory.Append("user", trimmedReply);

        DialogueSystem.Instance.ShowThinking(npcName);

        if (ContextInjector.Instance == null || OllamaAPIClient.Instance == null)
        {
            Debug.LogError("[NPCController] ContextInjector or OllamaAPIClient is missing from the scene.");
            DialogueSystem.Instance.ShowFallback("Error: System middleware missing.");
            isGenerating = false;
            yield break;
        }

        PromptPayload payload = ContextInjector.Instance.AssemblePayload(
            npcName,
            npcRole,
            npcKnowledgeTags,
            $"The adventurer says to you: \"{trimmedReply}\". Respond directly to what they said in-character in 1 or 2 concise sentences.",
            conversationHistory
        );

        yield return StartCoroutine(OllamaAPIClient.Instance.PostAsync(
            payload,
            onComplete: (response, tps) =>
            {
                lastNPCResponse = ProcessAgenticActions(response, trimmedReply);
                conversationHistory.Append("assistant", lastNPCResponse);
                DialogueSystem.Instance.DisplayResponse(lastNPCResponse);
                isGenerating = false;
            },
            onTimeout: () =>
            {
                DialogueSystem.Instance.ShowFallback("Sorry, I'm Busy (Server Timeout)", allowPlayerInput: true);
                isGenerating = false;
            }
        ));

        isGenerating = false;
    }

    private void SubscribeToDialogueInput()
    {
        if (isSubscribedToDialogueInput || DialogueSystem.Instance == null)
            return;

        DialogueSystem.Instance.OnPlayerSubmitted += HandleDialoguePlayerSubmitted;
        isSubscribedToDialogueInput = true;
    }

    private void UnsubscribeFromDialogueInput()
    {
        if (!isSubscribedToDialogueInput)
            return;

        if (DialogueSystem.Instance != null)
        {
            DialogueSystem.Instance.OnPlayerSubmitted -= HandleDialoguePlayerSubmitted;
        }
        isSubscribedToDialogueInput = false;
    }

    private void HandleDialoguePlayerSubmitted(string playerMessage)
    {
        if (activeDialogueNPC != this || isGenerating)
            return;

        SubmitPlayerReply(playerMessage);
    }

    private void CloseDialogue()
    {
        isGenerating = false;
        UnsubscribeFromDialogueInput();

        if (activeDialogueNPC == this)
        {
            activeDialogueNPC = null;
        }

        if (DialogueSystem.Instance != null)
        {
            DialogueSystem.Instance.Hide();
        }

        if (GameManager.Instance != null && GameManager.Instance.gameState == GameState.Dialogue)
        {
            GameManager.Instance.SetGameState(GameState.Playing);
        }

        UnlockPlayer();
    }

    private void UnlockPlayer()
    {
        if (lockedPlayer != null)
        {
            lockedPlayer.SetMovementLock(false);
            lockedPlayer = null;
        }
        else if (nearbyPlayer != null)
        {
            nearbyPlayer.SetMovementLock(false);
        }
        else
        {
            PlayerController player = FindObjectOfType<PlayerController>();
            if (player != null)
            {
                player.SetMovementLock(false);
            }
        }
    }

    private void OnDisable()
    {
        UnsubscribeFromDialogueInput();
        if (DialogueSystem.Instance != null && DialogueSystem.Instance.IsActive && activeDialogueNPC == this)
        {
            CloseDialogue();
        }
        else
        {
            UnlockPlayer();
        }
    }

    private void OnDestroy()
    {
        UnsubscribeFromDialogueInput();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player != null)
        {
            isPlayerInRange = true;
            nearbyPlayer = player;
            player.SetNearbyNPC(this);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player != null && player == nearbyPlayer)
        {
            isPlayerInRange = false;
            player.ClearNearbyNPC(this);
            nearbyPlayer = null;
        }
    }
}
