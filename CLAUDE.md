# ArenaPulse: Unity Client (`arenapulse-unity`)

Unity 6.3 LTS, Universal 2D.

## Architecture & Repo Boundary

- Standalone Unity WebGL client for ArenaPulse, a 3-minute top-down arena survival game.
- WebGL builds use Brotli compression and are output to the sibling repository at `arenapulse-platform/frontend/public/game/`.

## Git & Branching

- `development` is the active integration branch. `master` is the stable release branch.
- Never commit directly to `master` once it is initialized.
- Prefix commits with `feat(unity):`, `fix(unity):`, `chore(unity):`, or `docs(unity):`.

## Asset Layout (`Assets/Kenney/`)

All assets are CC0.

- `Assets/Kenney/Art/`: `BoardGameIcons`, `GameIcons`, `GameIconsExpansion`, `ParticlePack`, `SpaceShooterRedux`, `TopDownShooter`, `UIPackSciFi`
- `Assets/Kenney/Audio/`: `SpaceShooterRedux`
- `Assets/Kenney/Fonts/`: `SpaceShooterRedux`, `UIPackSciFi`

Use the pre-split individual `.png` sprites directly. They are already imported as `Sprite (2D and UI)`. Do not write sprite-sheet slicers.

## Cross-Stack Bridge Rules (`JsonUtility`)

- Keep `InitPayload` and `RunResultPayload` as flat `[Serializable]` classes with public `camelCase` fields, such as `equippedWeaponCode`, `equippedPerkCodes`, `unlockedItemCodes`, `coinsEarned`, `weaponUsedCode`.
- No `Dictionary` or C# `record` types in these payloads.

## 2D Gameplay & Performance Guardrails

- Pool projectiles, enemies, and coin/XP pickups.
- No per-frame allocations or repeated lookups (`GetComponent`, `Camera.main`, LINQ) inside `Update()` or `FixedUpdate()`. Cache references instead.
- Standard 2D physics layers: `Player`, `Enemy`, `PlayerProjectile`, `Pickup`, `Wall`.

## Execution Guardrails

- Present a concise plan before multi-file edits (3+ files).
- Ask before running shell or git commands.
- Ask before modifying `ProjectSettings/` or `Packages/manifest.json`.
