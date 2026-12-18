# CLAUDE.md — ArenaPulse Unity Client Rules & Guardrails

## 1. Project & Game Design Overview
`arenapulse-unity` is the standalone **Unity 6.3 LTS (Universal 2D)** WebGL game client for **ArenaPulse**, a single-player 2D top-down **bullet-heaven** (horde-survival) game with persistent meta-progression hosted in the sibling `arenapulse-platform` repository.

- **Core Gameplay Loop (3-Minute / 180s Runs):**
  - The player moves freely across a bounded 2D cyber-arena (WASD / Arrow keys / Left Stick) while equipped weapons **auto-fire** at nearby enemies.
  - Escalating enemy waves spawn around the arena perimeter over 180 seconds, culminating in elite/boss encounters near the final minute.
  - Defeated enemies drop **XP gems** (filling an in-run XP bar that pauses combat to present 3 randomized level-up upgrade cards: weapon fire-rate/damage/projectile boosts or passive stat buffs) and **Coins** (persisted to the player's account at run end for Armory unlocks).
  - A run ends in **Victory** if the player survives the full `180` seconds (`targetDurationSeconds`), or **Defeat** if player HP reaches `0`.
- **Visual Theme:** Tactical Cyber-Arena — dark slate arena floor tiles, high-contrast cyan/amber projectiles, neon enemy silhouettes, and clean sci-fi HUD panels.
- **WebGL Export Target:** Compiles with **Brotli** compression (`1280x720`, Decompression Fallback enabled) directly into `arenapulse-platform/frontend/public/game/`.

---

## 2. Git & Release Workflow
- **Branches:** `development` is the active integration branch; `master` is the stable release branch. Never commit directly to `master` and never delete `development`.
- **Conventional Commits:** Prefix every commit with `feat(unity):`, `fix(unity):`, `chore(unity):`, or `docs(unity):`.

---

## 3. Project Folder & Asset Layout
- **`Assets/Kenney/` (CC0 1.0 Assets):**
  - `Assets/Kenney/Art/`: `BoardGameIcons`, `GameIcons`, `GameIconsExpansion`, `ParticlePack`, `SpaceShooterRedux`, `TopDownShooter`, `UIPackSciFi`
  - `Assets/Kenney/Audio/`: `InterfaceSounds`, `MusicJingles`, `ScifiSounds`, `SpaceShooterRedux`
  - `Assets/Kenney/Fonts/`: `SpaceShooterRedux`, `UIPackSciFi`
  - Use the pre-split individual `.png` sprites directly (already imported as `Sprite (2D and UI)` under Universal 2D). Do not write sprite-sheet slicers.
- **`Assets/Scripts/`:**
  - `Bridge/` — `GameBridge.cs` (`InitPayload`, `RunResultPayload`, JS interop: `SendRunCompleted()` once per finished run, `SendRunRestarted()` on restarting after one).
  - `Core/` — `GameManager.cs` (180s run timer, pause/level-up state machine, score/coin tracking), `GameObjectPool.cs`, `AudioManager.cs` (pooled SFX and jingles, mute setting).
  - `Player/` — `PlayerController.cs`, `PlayerHealth.cs`, `PlayerExperience.cs`, `WeaponController.cs`.
  - `Combat/` — `WeaponData.cs` (`ScriptableObject`), `Projectile.cs`, `EnemyData.cs` (`ScriptableObject`), `EnemySpawner.cs`, `EnemyController.cs`, `BossController.cs`, `PerkData.cs` (`ScriptableObject`), `PickupItem.cs`, `PickupSpawner.cs`, `UpgradeData.cs` (`ScriptableObject`).
  - `UI/` — `HudController.cs`, `LevelUpPanel.cs`, `RunSummaryPanel.cs`, `PauseMenu.cs`.
- **`Assets/Sprites/`:** Project-made sprites that the Kenney packs do not cover (e.g. `WhiteSquare.png`).
- **`Assets/Fonts/`:** TextMesh Pro font assets generated from the Kenney Future fonts.
- **`Assets/Plugins/WebGL/`:** `ArenaPulseBridge.jslib`.
- **`Assets/ScriptableObjects/`:** Weapon, perk, enemy, and upgrade definitions (`Weapons/`, `Perks/`, `Enemies/`, `Upgrades/`).
- **`Assets/Prefabs/` & `Assets/Scenes/`:** Reusable prefabs and the main `ArenaScene.unity`.
- **`docs/`:** `docs/game-bridge-contract.md` (synchronized with `arenapulse-platform`).

---

## 4. Cross-Stack Bridge & Catalog Rules (`JsonUtility`)
- **Serialization Constraints:** Keep `InitPayload` and `RunResultPayload` flat `[Serializable]` classes with public `camelCase` fields—never use `Dictionary`, `record` types, or C# properties, because Unity `JsonUtility` silently skips them.
- **Synced Catalog Codes (must match `DatabaseSeeder.cs`):**
  - **Weapons (1 equipped):** `weapon_pulse_blaster` (starter), `weapon_arc_lance`, `weapon_nova_orb`
  - **Perks (0–2 equipped):** `perk_magnet_core`, `perk_overclock_coil`
- **Standalone Editor Playtesting:** Always provide sensible fallback defaults when `CurrentInitPayload` is null (e.g., `weapon_pulse_blaster`, `180s` duration) so `ArenaScene` is immediately playable in the Unity Editor without requiring the Next.js wrapper.

---

## 5. 2D Gameplay & Performance Guardrails (WebGL)
- **Object Pooling:** Pool all projectiles, enemies, hit particles, and XP/coin pickups. Never `Instantiate` or `Destroy` high-frequency combat objects mid-wave.
- **Zero Per-Frame Allocations:** Never call `GetComponent`, `FindObjectOfType`, `Camera.main`, or LINQ inside `Update()` or `FixedUpdate()`. Cache references in `Awake()`/`Start()`.
- **2D Physics Layers:** Configure and use dedicated layers (`Player`, `Enemy`, `PlayerProjectile`, `Pickup`, `Wall`) with collision matrix filtering so projectiles never collide with pickups or other player projectiles.
- **Data-Driven Design:** Define weapons, enemies, and level-up upgrades as `ScriptableObject` assets so stats can be tuned without modifying code.
- **Run-Scoped Gameplay RNG:** Gameplay randomness (enemy types, spawn points, upgrade cards, coin drops) comes from `GameManager`'s per-`RunStream` `System.Random`s, never `UnityEngine.Random`, which is for cosmetics only. In `"daily"` mode with a non-zero `seed`, the streams are rebuilt from that seed on every run start and restart; otherwise each run gets a new seed. Each stream is separate, so a new random gameplay system needs its own `RunStream` and salt.

---

## 6. Execution & Safety Guardrails
- **Targeted Inspection:** Inspect only files relevant to the current task. Never scan `Library/`, `Temp/`, `Logs/`, `obj/`, or `Build/`.
- **Plan Before Multi-File Edits:** For any task touching **3 or more files**, present a concise bulleted plan and wait for explicit user approval before editing.
- **Ask Before Running Commands:** Never run shell/git commands or modify `ProjectSettings/` and `Packages/manifest.json` without explicit approval.
- **Definition of Done:** Ensure zero C# compiler errors/warnings in Unity Console and provide a concise file-by-file summary of changes.