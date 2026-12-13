# The Fenrir: Local GenAI-Powered NPC Interaction Framework

> **Undergraduate Thesis Project (Skripsi)**  
> **Topic:** Multimedia & Game — Computer Science, BINUS University (2026)  
> **Student:** Kevin Khemananado Kan (NIM: 2702344665)  
> **Advisor:** Dr. Hady Pranoto, S.Kom., M.T.I. (D1832)

---

## 📌 Overview

**The Fenrir** is a 2D top-down Action RPG developed in **Unity 2022.3 LTS (`2022.3.62f2`, C#)** featuring an offline, local-first Generative AI dialogue pipeline. Traditional RPG Non-Player Characters (NPCs) rely heavily on static dialogue trees that become repetitive and immersion-breaking. While cloud-based LLM solutions exist, they incur API costs, require persistent internet connections, and can introduce non-deterministic hallucinations.

This project implements a lightweight **C# middleware** that communicates asynchronously via local REST API with a **4-bit quantized Small Language Model (Llama 3.2 1B)** (`llama3.2:1b-instruct-q4_K_M`) hosted on **Ollama**. The system is optimized for **Resource-Constrained Environments (APUs / Integrated Graphics with 16GB Shared RAM)** and combines:
- **Tag-based Context Injection** from a single-source-of-truth lore database (`Assets/StreamingAssets/LoreDatabase.json`), filtering facts by `general`, NPC role/knowledge tags, and dynamic world progression state (`level_low`, `level_ready`, `boss_dead`), with a `150`-character response constraint for dialogue-box readability.
- **Agentic AI Actions** (`ContextInjector` + `NPCController` + `GameManager`), enabling NPCs to trigger real in-game state changes via structured action tags (such as Garrick the Blacksmith awarding the initial Steel Sword via `[ACTION:GIVE_SWORD]` for `+15` Attack Damage, backed by a 1B-model safeguard).
- **Sliding-Window Multi-Turn Memory (`ConversationHistory`)** per NPC (`maxTurns = 4`, `maxTokenWindow = 1024`) to preserve conversation continuity while conserving shared memory.
- **Automatic Local Ollama Startup & Warm-Up** (`OllamaAPIClient` + `MainMenuManager`) so the local LLM server starts in the background and preloads into memory when the player enters the game.

---

## 🎮 Core Game Mechanics & Story

* **Story Synopsis:** For 50 years, the village of **Oakhaven** in the realm of **Aethelgard** lived in peace until the ancient **Ashen Fenrir** woke from slumber, starving, sending feral lesser wolves to raid livestock and block roads. The player must speak with villagers via context-injected dynamic dialogue, cull lesser wolves in the forest to reach **Level 5**, and defeat the Ashen Fenrir.
* **NPC Personas (`Assets/StreamingAssets/LoreDatabase.json`):**
  * **Village Elder** (`elder`, `quest`) — Guards the ancient seal of the Forest Gate and guides adventurers to cull lesser wolves.
  * **Garrick** (`blacksmith`, `weapons`, `combat`) — Gruff village blacksmith whose raw iron supply was cut off by wolf attacks; uses Agentic AI (`[ACTION:GIVE_SWORD]`) to equip the adventurer with a Steel Sword (`+15` Attack Damage) and advises on combat.
  * **Martha** (`baker`, `food_crisis`, `civilians`) — Anxious village baker facing empty pantries and impending starvation.
  * **Father Dennis** (`priest`, `potions`, `healing`) — Village priest who brews restorative red health potions and prays for the adventurer's vitality.
  * **Alphonse** (`merchant`, `trade`, `caravan`) — Affluent city merchant trapped in Oakhaven while wolves block silk, spice, and gem caravans.
* **Core Loop & Scenes (`Assets/Scenes/`):**
  1. **`MainMenu.unity`:** Title screen with **Start Game**, **Options** (Master Volume & Dialogue Text Scroll Speed saved in `PlayerPrefs`), **Exit**, smooth scene fade easing (`MainMenuManager.cs`), and automatic background Ollama launch/model warm-up.
  2. **`Village_Hub.unity`:** Oakhaven hub where the player talks to persona-driven AI NPCs, receives the Steel Sword upgrade from Garrick via Agentic AI, and uses `ScenePortal` transitions (with automatic return-position restoration and cross-scene stat persistence).
  3. **`Forest.unity`:** Real-time melee combat zone with multiple respawning lesser wolves (`EnemyController`: 50 HP, 10 DMG, 30 EXP, 5s respawn, kinematic obstacle sliding & anti-stacking overlap resolution) so the player can level up (`PlayerController`: starts at 100 HP / 25 DMG; each level requires `level * 100` EXP and grants `+20` max HP, full heal, and `+10` attack damage).
  4. **`Forest_Gate.unity` / `LevelGate.cs`:** Gated barrier requiring **Level 5** (`GameManager.REQUIRED_LEVEL_FOR_BOSS = 5`) to enter `Boss_Arena` *(Note: `Forest_Gate.unity` is present in `Assets/Scenes/`, while `MainMenu`, `Village_Hub`, `Forest`, and `Boss_Arena` are currently enabled in `ProjectSettings/EditorBuildSettings.asset`)*.
  5. **`Boss_Arena.unity`:** Two-phase boss battle against the **Ashen Fenrir** (`BossEnemy`: 300 HP, 25 DMG, 500 EXP). At `<= 50%` HP, it enters **Phase Two** (`1.35x` move speed, `1.5x` damage, `0.75x` attack cooldown). Defeating it triggers `GameManager.TriggerVictory()` and updates `ContextInjector.SetBossDefeated(true)` for victory dialogue in the village.
* **Controls:**
  * `W`, `A`, `S`, `D` / Arrow Keys: Top-down 2D character movement.
  * `Left Mouse Button`: Melee sword attack swing (`0.6s` cooldown, coroutine hit/stop timing).
  * `E`: Interact with NPCs within proximity trigger radius / Close finished dialogue.
  * `Esc`: Close finished dialogue.

---

## 🛠️ System Architecture

```
[ MainMenuManager.cs ] ──(Start Game)──▶ [ OllamaAPIClient.EnsureOllamaAndModelRunningRoutine ]
                                                │ (auto-starts `ollama serve`, resolves/pulls model,
                                                ▼  warms up with keep_alive: 30m)
[ Unity Client (C#) ]                    [ Ollama Server (http://localhost:11434) ]
       │                                        ▲
       ▼ (Proximity + 'E' Key)                  │
[ NPCController.cs ] ─── Locks movement, tracks per-NPC ConversationHistory (max 4 turns)
       │
       ▼
[ ContextInjector.cs ] ─── Loads LoreDatabase.json; filters by 'general' + NPC tags
       │                   + world state ('level_low' | 'level_ready' | 'boss_dead')
       │                   + injects Agentic Action rules & 150-char response limit
       ▼ (JSONPayload: PromptPayload)
[ OllamaAPIClient.cs ] ─── UnityWebRequest POST /api/generate (stream: false)
       │                   (5s warm timeout / 15s cold-start timeout; logs TPS & latency)
       ▼
[ Llama 3.2 1B (GGUF 4-bit) ] (num_ctx: 1024, num_predict: 80, temp: 0.7, top_p: 0.9)
       │
       ▼ (APIResponse / Timeout Fallback)
[ NPCController.cs ] ─── ProcessAgenticActions(): parses/strips [ACTION:GIVE_SWORD]
       │                 (+ 1B safeguard) → GameManager.GrantInitialSword() (+15 ATK)
       ▼
[ DialogueSystem.cs ] ─── Thinking indicator & typewriter text stream on Dialogue Canvas
```

### Key Technical Parameters:
* **Inference Engine:** [Ollama](https://ollama.com/) (Local HTTP server on `http://localhost:11434`, endpoint `/api/generate`).
* **Model:** `llama3.2:1b-instruct-q4_K_M` (4-bit GGUF Post-Training Quantization, with automatic model resolution/fallback via `/api/tags` and auto-pull via `/api/pull`).
* **Context Window (`num_ctx`):** `1024` tokens (`Modelfile` & `ConversationHistory.maxTokenWindow`).
* **Predict Token Limit (`num_predict`):** `80` tokens (`temperature: 0.7`, `top_p: 0.9`), paired with a prompt-level `maxResponseCharacters = 150` constraint in `ContextInjector`.
* **Agentic AI Execution:** Structured `[ACTION:<NAME>]` tags (e.g., `[ACTION:GIVE_SWORD]`) parsed and stripped in `NPCController.ProcessAgenticActions()` with a 1B-model dialogue safeguard, invoking `GameManager` state mutations and status banners.
* **Conversation Memory (`ConversationHistory`):** Sliding window of `maxTurns = 4` turns per NPC.
* **Safety Safeguards (UC-03 Exception E-1):** `5.0s` warm HTTP timeout (`15.0s` cold-start timeout) with immediate fallback dialogue (`"Sorry. I'm Busy (Server Timeout)"`) and `30m` model `keep_alive`.

---

## 📂 Repository Structure

```
Binus Thesis AI NPC/
├── Assets/
│   ├── Core/
│   │   ├── Prefabs/
│   │   ├── Sprites/
│   │   │   ├── NPC Sprite/              # Baker, Blacksmith, Merchant animations & character packs
│   │   │   ├── Player Sprite/           # Adventurer sprites, Player Animation, HP/XP bar assets
│   │   │   ├── Tilemap/                 # Village/forest tilesets, Dark_Trees.asset, Decor.prefab
│   │   │   ├── UI/                      # Nature Landscapes Free Pixel Art
│   │   │   ├── dialogueBox.png
│   │   │   └── Player.preset
│   │   ├── GameManager.cs               # Singleton game state, persistent stats, agentic rewards & Level 5 gate check
│   │   └── LevelGate.cs                 # Forest Gate level-5 barrier check before Boss_Arena
│   │
│   ├── Scenes/
│   │   ├── MainMenu.unity               # Title screen, Options panel & Ollama auto-warmup
│   │   ├── Village_Hub.unity            # Oakhaven hub with AI NPCs & scene portals
│   │   ├── Forest.unity                 # Wolf combat & EXP grinding zone
│   │   ├── Forest_Gate.unity            # Level-5 gate scene
│   │   └── Boss_Arena.unity             # Two-phase boss encounter with Ashen Fenrir
│   │
│   ├── Scripts/
│   │   ├── AI/
│   │   │   ├── ContextInjector.cs       # Tag-filtered lore, state prompt builder, char limit & agentic rules
│   │   │   ├── ConversationHistory.cs   # Sliding-window multi-turn dialogue memory
│   │   │   ├── JSONPayload.cs           # REST contracts, TPS calculation & Lore models
│   │   │   └── OllamaAPIClient.cs       # Async UnityWebRequest client, auto-start & warm-up
│   │   ├── Entities/
│   │   │   ├── BossEnemy.cs             # Ashen Fenrir two-phase boss & victory trigger
│   │   │   ├── EnemyController.cs       # Lesser wolf chase/slide/anti-stacking, attack/respawn & EXP reward
│   │   │   └── NPCController.cs         # Proximity trigger, persona tags, agentic action parser & multi-turn handler
│   │   ├── UI/
│   │   │   ├── DialogueSystem.cs        # Thinking UI, typewriter text & timeout fallback
│   │   │   ├── MainMenuManager.cs       # Menu navigation, Options persistence & scene fades
│   │   │   └── UIManager.cs             # Player HUD (HP bar, EXP bar, Level display)
│   │   ├── PlayerController.cs          # Movement, melee combat, HP/EXP/level-up & NPC tracking
│   │   └── ScenePortal.cs               # Portal scene switching & return-position memory
│   │
│   ├── StreamingAssets/
│   │   └── LoreDatabase.json            # Single source of truth for world lore & NPC personas
│   │
│   └── TextMesh Pro/                    # TMP resources & shaders
│
├── local-llm-server/                    # Local LLM configuration & startup script
│   ├── Modelfile                        # Ollama parameters (ctx: 1024, predict: 80, temp: 0.7)
│   ├── system_prompt.txt                # Base lore & persona reference prompt
│   └── start_server.bat                 # Manual convenience script to run the local LLM
│
├── Packages/                            # Unity Package Manager manifest (Cinemachine, 2D, TMP)
├── ProjectSettings/                     # Unity 2022.3.62f2 project, build & input settings
├── UserSettings/                        # Editor user settings
├── .gitignore
└── README.md
```

---

## 🚀 Setup & Installation

### Prerequisites
1. **Unity Engine:** Version **`2022.3 LTS`** (`2022.3.62f2`, with 2D feature set, Cinemachine, and TextMesh Pro).
2. **Ollama:** Installed from [ollama.com](https://ollama.com/).
3. **Hardware Requirement:**
   * **Minimum:** 16 GB Dual-Channel RAM (APU / Integrated Graphics compatible).
   * **Target Architecture:** Windows 10/11 x64.

---

### Step-by-Step Setup

#### 1. Clone the Repository
```bash
git clone https://github.com/frappeee/OakHaven-GenAI-NPC.git
cd OakHaven-GenAI-NPC
```

#### 2. Open the Project in Unity
1. Launch **Unity Hub**.
2. Click **Add > Add project from disk**.
3. Select the repository root folder (`OakHaven-GenAI-NPC` / `Binus Thesis AI NPC`).
4. Open the project using **Unity 2022.3 LTS** (`2022.3.62f2`). *(Unity will automatically restore all sprite slicing, tilemaps, and prefabs via committed `.meta` files).*

#### 3. Local LLM Server (Automatic or Manual)
* **Automatic (Recommended):** Clicking **Start Game** in `MainMenu.unity` (or loading a scene with `OllamaAPIClient` enabled) automatically checks `http://localhost:11434/api/tags`, launches `ollama serve` in the background if needed, pulls `llama3.2:1b-instruct-q4_K_M` if missing, and warms up the model in memory.
* **Manual Startup (Optional):** You can also start the model manually ahead of time via `local-llm-server/start_server.bat` or:
  ```bash
  ollama run llama3.2:1b-instruct-q4_K_M
  ```
  Verify the server is active by opening `http://localhost:11434` in your browser (`Ollama is running`).

#### 4. Play and Test
1. In the `Project` window, open `Assets/Scenes/MainMenu.unity` (or `Assets/Scenes/Village_Hub.unity`).
2. Press **Play** in Unity and click **Start Game**.
3. Walk up to an NPC (such as the **Village Elder**, **Garrick**, **Martha**, **Father Dennis**, or **Alphonse**) using `WASD` and press **`E`**.
4. Observe the `"Thinking..."` indicator before the typewriter dialogue streams in; speaking with **Garrick** grants the Steel Sword (`+15` Attack Damage) via Agentic AI. Press **`E`** or **`Esc`** to close dialogue.
5. Enter the forest portal to fight lesser wolves (`Left Click` to swing), reach **Level 5**, and challenge the **Ashen Fenrir** in `Boss_Arena.unity`.

---

## 📊 Evaluation & Research Metrics

This repository serves as the testing environment for:
1. **Quantitative Performance:** Benchmarking **Tokens Per Second (TPS)** (via `APIResponse.GetTPS()`), **Shared RAM usage (MB)**, **Inference Latency (s)**, and **Client FPS Stability** on integrated graphics hardware.
2. **Qualitative Evaluation:** Measuring narrative adherence and hallucination rates comparing outputs generated **with Context Injection** versus **without Context Injection**.

---

## 📜 References
* Dubey, A., et al. (2024). *The Llama 3 herd of models*. arXiv:2407.21783.
* Frantar, E., et al. (2023). *GPTQ: Accurate Post-Training Quantization for Generative Pre-trained Transformers*. arXiv:2210.17323.
* Fajrianti, E. D., et al. (2023). *INSUS: Indoor Navigation System Using Unity and Smartphone*. Information, 14(7), 359.
* Park, J. S., et al. (2023). *Generative Agents: Interactive Simulacra of Human Behavior*. arXiv:2304.03442.
* Nielsen, J. (1994). *Usability Engineering*. Morgan Kaufmann.
