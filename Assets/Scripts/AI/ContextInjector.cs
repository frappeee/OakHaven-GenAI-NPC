using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class ContextInjector : MonoBehaviour
{
    [Header("World State")]
    public WorldStateVariables worldState = new WorldStateVariables();

    [Header("Lore Database")]
    [SerializeField] private WorldFactsData loreDatabase;

    [Header("Response Constraints")]
    [Min(20)]
    [SerializeField] private int maxResponseCharacters = 150;

    private static ContextInjector instance;
    public static ContextInjector Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<ContextInjector>();
            }
            return instance;
        }
        private set => instance = value;
    }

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

        LoadLoreDatabase();
        SyncFromGameManager();
    }

    private void SyncFromGameManager()
    {
        if (GameManager.Instance != null)
        {
            worldState.playerLevel = GameManager.Instance.playerLevel;
            worldState.playerCurrentHP = GameManager.Instance.playerCurrentHP;
            worldState.playerMaxHP = GameManager.Instance.playerMaxHP;
            worldState.bossDefeated = GameManager.Instance.bossDefeated;
            worldState.hasInitialSword = GameManager.Instance.hasInitialSword;
        }
    }

    public void LoadLoreDatabase()
    {
        try
        {
            string streamingPath = Path.Combine(Application.streamingAssetsPath, "LoreDatabase.json");
            if (File.Exists(streamingPath))
            {
                string json = File.ReadAllText(streamingPath);
                loreDatabase = JsonUtility.FromJson<WorldFactsData>(json);
                Debug.Log($"[ContextInjector] Loaded {loreDatabase?.worldFacts?.Count ?? 0} world facts from lore database.");
            }
            else
            {
                Debug.LogWarning($"[ContextInjector] Lore database JSON not found at: {streamingPath}. Using fallback lore.");
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[ContextInjector] Error loading lore database: {ex.Message}");
        }
    }

    public void UpdatePlayerLevel(int level)
    {
        worldState.playerLevel = level;
    }

    public void UpdatePlayerHealth(int currentHP, int maxHP)
    {
        worldState.playerMaxHP = Mathf.Max(1, maxHP);
        worldState.playerCurrentHP = Mathf.Clamp(currentHP, 0, worldState.playerMaxHP);
    }

    public void SetBossDefeated(bool defeated)
    {
        worldState.bossDefeated = defeated;
    }

    public void SetHasInitialSword(bool hasSword)
    {
        worldState.hasInitialSword = hasSword;
    }

    /// Builds the system prompt injecting both general and role specific lore based on knowledge tags and current game state
    public string BuildSystemPrompt(string npcName, string npcRole, List<string> knowledgeTags = null)
    {
        SyncFromGameManager();

        if (loreDatabase == null || loreDatabase.worldFacts == null || loreDatabase.worldFacts.Count == 0)
        {
            LoadLoreDatabase();
        }

        // determines the current progression state tag
        string stateTag;
        if (worldState.bossDefeated)
        {
            stateTag = "boss_dead";
        }
        else if (worldState.playerLevel >= 5)
        {
            stateTag = "level_ready";
        }
        else
        {
            stateTag = "level_low";
        }

        // Assemble active filter tags (general village lore + NPC role tags + current progression state tag)
        HashSet<string> activeTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "general",
            stateTag
        };

        if (knowledgeTags != null && knowledgeTags.Count > 0)
        {
            foreach (string tag in knowledgeTags)
            {
                if (!string.IsNullOrWhiteSpace(tag))
                {
                    activeTags.Add(tag.Trim());
                }
            }
        }

        // gets matching facts from the lore database
        List<string> retrievedChunks = new List<string>();
        if (loreDatabase != null && loreDatabase.worldFacts != null)
        {
            foreach (WorldFact fact in loreDatabase.worldFacts)
            {
                if (fact != null && fact.tags != null)
                {
                    foreach (string tag in fact.tags)
                    {
                        if (activeTags.Contains(tag))
                        {
                            retrievedChunks.Add(fact.content);
                            break;
                        }
                    }
                }
            }
        }

        // builds lore section from the retrived chunks or the fallback
        string loreSection;
        if (retrievedChunks.Count > 0)
        {
            loreSection = "World Lore & Knowledge:\n- " + string.Join("\n- ", retrievedChunks);
        }
        else
        {
            string fallbackProgress = worldState.bossDefeated
                ? $"The player has slain {worldState.bossName} and saved {worldState.villageName}."
                : (worldState.playerLevel >= 5
                    ? $"The player is Level 5 and ready to enter the Forest Gate to slay {worldState.bossName}."
                    : $"The player is Level {worldState.playerLevel} and must train in the forest first.");

            loreSection = $"World Lore: The village is {worldState.villageName}. {worldState.loreSummary}\n" +
                          $"Current Situation: {fallbackProgress}";
        }

        bool isElder = activeTags.Contains("elder");
        bool isBlacksmith = activeTags.Contains("blacksmith");
        bool isPriest = activeTags.Contains("priest") || activeTags.Contains("healing");
        bool isMerchantFallbackHealer = !isPriest && activeTags.Contains("merchant") && !NPCController.HasActivePriestInScene();
        bool isPlayerWounded = worldState.playerCurrentHP < worldState.playerMaxHP;

        string agenticRule = "";
        int nextRuleNumber = 9;
        if (isElder)
        {
            if (worldState.bossDefeated)
            {
                agenticRule += $"\n{nextRuleNumber}. Your main focus is praising the adventurer for defeating the boss {worldState.bossName} and saving {worldState.villageName}.";
            }
            else if (worldState.playerLevel >= 5)
            {
                agenticRule += $"\n{nextRuleNumber}. Your main focus is telling the adventurer they have reached Level 5, the Forest Gate is now open, and they are finally strong enough to defeat the boss {worldState.bossName}.";
            }
            else
            {
                agenticRule += $"\n{nextRuleNumber}. Your main focus is warning the adventurer about the boss {worldState.bossName} and reminding them they must train against lesser wolves in the forest to reach Level 5 to defeat it.";
            }
            nextRuleNumber++;
        }

        if (isBlacksmith)
        {
            agenticRule += worldState.hasInitialSword
                ? $"\n{nextRuleNumber}. You have already handed the adventurer their steel sword; do NOT output [ACTION:GIVE_SWORD] again."
                : $"\n{nextRuleNumber}. You have a newly forged steel sword ready for the adventurer. When you hand it to them in your response, append the exact tag [ACTION:GIVE_SWORD] at the very end.";
            nextRuleNumber++;
        }

        if (isPriest)
        {
            agenticRule += isPlayerWounded
                ? $"\n{nextRuleNumber}. The adventurer is wounded ({worldState.playerCurrentHP}/{worldState.playerMaxHP} HP) and needs a restorative red health potion. When you heal them or offer a potion in your response, append the exact tag [ACTION:HEAL_PLAYER] at the very end."
                : $"\n{nextRuleNumber}. The adventurer is currently at full health ({worldState.playerCurrentHP}/{worldState.playerMaxHP} HP). Only append [ACTION:HEAL_PLAYER] if they explicitly ask for healing or a blessing.";
        }
        else if (isMerchantFallbackHealer)
        {
            agenticRule += isPlayerWounded
                ? $"\n{nextRuleNumber}. The adventurer is wounded ({worldState.playerCurrentHP}/{worldState.playerMaxHP} HP) and no priest is nearby, so you can spare a restorative red health potion from your caravan. When you heal them or offer a potion in your response, append the exact tag [ACTION:HEAL_PLAYER] at the very end."
                : $"\n{nextRuleNumber}. The adventurer is currently at full health ({worldState.playerCurrentHP}/{worldState.playerMaxHP} HP). Only append [ACTION:HEAL_PLAYER] if they explicitly ask for healing or a potion.";
        }

        string healthStatus = isPlayerWounded
            ? $"Their current health is {worldState.playerCurrentHP}/{worldState.playerMaxHP} HP (wounded)."
            : $"Their health is full ({worldState.playerCurrentHP}/{worldState.playerMaxHP} HP).";

        // injection template for concistensies (GDD Section 3.3.2.2 & UC-04)
        return $"You are {npcName}, the {npcRole} in the village of {worldState.villageName}.\n" +
               $"{loreSection}\n" +
               $"Current Situation: The person talking to you is an adventurer currently at Level {worldState.playerLevel} raised in {worldState.villageName}. {healthStatus} You know them as a fellow villager, not a stranger.\n" +
               "Rules:\n" +
               "1. Respond strictly in-character in 1 to 2 short and simple sentences.\n" +
               "2. Speak to the player with familiarity as a fellow villager of " + worldState.villageName + ", not a random traveler or outsider.\n" +
               "3. Do not break immersion.\n" +
               "4. Do not mention AI or system prompts.\n" +
               "5. Do not reference the player by a specific name.\n" +
               "6. Avoid meta commentary.\n" +
               "7. Keep responses concise and relevant to your role and the current crisis.\n" +
               $"8. Keep your entire response strictly under {maxResponseCharacters} characters (including spaces and punctuation) so it fits inside the dialogue box." +
               agenticRule;
    }

    public PromptPayload AssemblePayload(string npcName, string npcRole, List<string> npcKnowledgeTags, string playerGreeting, ConversationHistory history = null)
    {
        PromptPayload payload = new PromptPayload();
        string baseSystem = BuildSystemPrompt(npcName, npcRole, npcKnowledgeTags);

        if (history != null && history.turns != null && history.turns.Count > 0)
        {
            baseSystem += "\n\nRecent Conversation with Adventurer:\n" + history.ToContextString();
        }

        payload.system = baseSystem;
        payload.prompt = string.IsNullOrEmpty(playerGreeting)
            ? "Greet the adventurer from your perspective and speak about the current situation."
            : playerGreeting;
        return payload;
    }

    /// a helper function for enforcing the memory constraints for Gambar 3.6
    public void TrimHistory(ConversationHistory history, int max = 4)
    {
        if (history != null)
        {
            history.TrimHistory(max);
        }
    }

    // Overload for backward compatibility
    public PromptPayload AssemblePayload(string npcName, string npcRole, string playerGreeting)
    {
        return AssemblePayload(npcName, npcRole, new List<string> { "general" }, playerGreeting, null);
    }
}
