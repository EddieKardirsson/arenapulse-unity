# arenapulse-unity

The Unity WebGL game client for **ArenaPulse**, a browser-first 2D top-down arena survival ("bullet-heaven") game built as a degree project (*Examensarbete*). Survive a 3-minute auto-fire run, level up, collect coins and take down the boss.

The game lives apart from the web platform to separate concerns and to keep the main repository lightweight: [`arenapulse-platform`](https://github.com/EddieKardirsson/arenapulse-platform) holds the web frontend, API and database, and only the compiled WebGL build of this project.

**[Play the live demo](https://arenapulse-platform.vercel.app)** · **[Play as a guest](https://arenapulse-platform.vercel.app/play?mode=guest)** · **[Platform repository](https://github.com/EddieKardirsson/arenapulse-platform)**

> [!NOTE]
> The API runs on Render's free tier, so it can be slow to answer after a period of inactivity (cold start) and is occasionally unavailable. Open the [health check](https://arenapulse-api.onrender.com/api/health) to wake it. Guest Mode needs no account and makes no backend API calls from the game page.

Current version: **v0.1.4**.

---

## Contents

- [Gameplay](#gameplay)
- [Controls](#controls)
- [Tech stack](#tech-stack)
- [Project structure](#project-structure)
- [WebGL bridge](#webgl-bridge)
- [Running in the Unity Editor](#running-in-the-unity-editor)
- [Building and exporting WebGL](#building-and-exporting-webgl)
- [Testing](#testing)
- [Known limitations and accessibility](#known-limitations-and-accessibility)
- [Related documentation](#related-documentation)
- [License and credits](#license-and-credits)

---

## Gameplay

Move around a bounded arena while your weapon fires at nearby enemies on its own. Defeated enemies drop XP gems and sometimes coins. Each level-up pauses the run and offers up to three upgrades.

A run is won by surviving 180 seconds or by defeating the boss, and lost when health reaches zero.

### Weapons and perks

A loadout is one weapon and up to two perks, chosen in the web app's Armory.

| Weapon | Code | Behaviour |
| :--- | :--- | :--- |
| Pulse Blaster | `weapon_pulse_blaster` | Starter; fast single shots |
| Arc Lance | `weapon_arc_lance` | Slower, heavy, long-range shots |
| Nova Orb | `weapon_nova_orb` | Three-shot spread at shorter range |

| Perk | Code | Effect |
| :--- | :--- | :--- |
| Overclock Coil | `perk_overclock_coil` | +15% fire rate |
| Magnet Core | `perk_magnet_core` | +50% pickup magnet radius |

### Level-up upgrades

| Upgrade | Effect |
| :--- | :--- |
| Overcharged Rounds | +20% weapon damage |
| Rapid Cycling | +18% fire rate |
| Split Barrel | +1 projectile per shot |
| Thruster Boots | +15% move speed |
| Nano-Plating | +25 max HP and restore 25 HP |
| Grav-Magnet Core | +35% pickup magnet radius |

### Enemies, waves and boss

- **Enemies:** Swarmer (fast and fragile), Stalker (flanks the player) and Bruiser (slow and tough).
- **Waves:** enemies spawn just outside the camera view, more often as the run goes on. The enemy mix shifts at 45 and 110 seconds, and Bruisers appear from the second phase.
- **Boss:** the **ARENA WARDEN** arrives two thirds into the run (120 seconds by default) and uses a telegraphed charge attack. Defeating it wins the run early.

### Run modes

| Mode | Where it is handled | Behaviour |
| :--- | :--- | :--- |
| `standard` | Unity and web | New random rolls every run |
| `daily` | Unity and web | Gameplay randomness is seeded from the day's UTC challenge seed |
| `guest` | Web wrapper only | Unranked trial with the starter loadout; the result is never submitted |

Unity itself knows only `standard` and `daily`. A guest run reaches the game as a `standard` run.

For daily runs, [`GameManager`](Assets/Scripts/Core/GameManager.cs) mixes the seed into independent `System.Random` streams for enemy types, spawn points, the boss spawn point, upgrade cards and coin drops. Separate streams keep one system's draws from shifting another's. Cosmetic effects use `UnityEngine.Random`.

---

## Controls

| Action | Keyboard / mouse | Gamepad |
| :--- | :--- | :--- |
| Move | `WASD` / arrow keys | Left stick |
| Pause | `P` / `Esc` | `Start` |
| Pick an upgrade | `1`–`3` or click | Navigate, then `A` (Submit) |
| Navigate menus | Mouse, or `WASD` / arrow keys and `Enter` | D-pad / stick and `A` |
| Mute | `M` or the HUD button | — |

Full gamepad navigation works, including in the browser. There are no touch controls.

Movement, pause, mute and the `1`–`3` shortcuts read the keyboard and gamepad directly in the scripts, not through the actions in `Assets/Settings/InputSystem_Actions.inputactions`. Menu navigation uses the Input System's UI input module.

---

## Tech stack

| Area | Version / setting |
| :--- | :--- |
| Engine | Unity `6000.3.29f1` (6.3 LTS), Universal 2D |
| Rendering | Universal Render Pipeline `17.3.0` |
| Input | Input System `1.20.1` |
| UI | uGUI `2.0.0` with TextMesh Pro |
| Tilemaps | 2D Tilemap `1.0.0` |
| Tests | Test Framework `1.6.0` (installed, no tests yet) |

The full list is in [`Packages/manifest.json`](Packages/manifest.json).

### WebGL player settings

| Setting | Value |
| :--- | :--- |
| Resolution | 1280×720 |
| Compression | Brotli |
| Decompression fallback | Enabled (produces `.unityweb` files) |
| Memory | 32 MB initial, 2048 MB maximum |
| Exception support | Explicitly thrown exceptions only |
| Data caching | Enabled |
| Template | Unity Default |

---

## Project structure

```text
arenapulse-unity/
├── Assets/
│   ├── Fonts/                  # TextMesh Pro font assets (Kenney Future)
│   ├── Kenney/                 # CC0 art, audio and fonts
│   ├── Plugins/WebGL/          # ArenaPulseBridge.jslib
│   ├── Prefabs/                # Player, projectile, enemies, boss, pickups
│   ├── Scenes/
│   │   ├── ArenaScene.unity    # The game
│   │   └── SampleScene.unity   # Disabled in the build
│   ├── ScriptableObjects/      # Weapons, perks, enemies, upgrades
│   ├── Scripts/
│   │   ├── Bridge/             # Web ↔ Unity payloads and events
│   │   ├── Combat/             # Enemies, boss, spawning, projectiles, pickups
│   │   ├── Core/               # Run state, RNG, pooling, audio, camera
│   │   ├── Player/             # Movement, health, XP, weapon
│   │   └── UI/                 # HUD, upgrade picker, pause and summary screens
│   ├── Settings/               # URP and input assets
│   ├── Sprites/                # Project-made sprites
│   ├── TextMesh Pro/           # TextMesh Pro resources
│   └── Tiles/                  # Arena floor and wall tiles
├── docs/
│   ├── game-bridge-contract.md
│   └── game-theme-and-assets.md
├── Packages/
├── ProjectSettings/
└── LICENSE.md
```

Weapons, perks, enemies and upgrades are `ScriptableObject` assets, so their stats can be tuned without changing code. Projectiles, enemies and pickups are pooled.

---

## WebGL bridge

The web app and the game exchange flat camelCase JSON, read and written with `JsonUtility`.

**Web → Unity**

`sendMessage("GameBridge", "InitializeRun", json)` delivers the run session ID, loadout, pilot name, run duration and, for daily runs, the mode and seed.

**Unity → Web**

[`ArenaPulseBridge.jslib`](Assets/Plugins/WebGL/ArenaPulseBridge.jslib) raises these `window` events:

| Event | When |
| :--- | :--- |
| `arenapulse:unity-ready` | The game has booted and can receive `InitializeRun` |
| `arenapulse:run-completed` | A run ends; `detail` holds the result as a JSON string |
| `arenapulse:run-restarted` | The player chooses **Play Again** and a new session ID is needed |

The game does not wait for that new ID. The next run starts at once, the ID is applied without resetting it, and a result that finishes early is held until the ID arrives.

**Without a browser**

In the Unity Editor there is no JavaScript bridge. [`GameBridge`](Assets/Scripts/Bridge/GameBridge.cs) logs each outgoing call to the Console instead, and the game uses defaults: Pulse Blaster, no perks, 180 seconds, `standard` mode. Results get a generated session ID.

Payload fields, validation rules and restart behaviour are described in [`docs/game-bridge-contract.md`](docs/game-bridge-contract.md), which is kept in sync with `arenapulse-platform`.

---

## Running in the Unity Editor

You do **not** need `arenapulse-platform`, an account or an API to play in the Editor.

**Prerequisites:** [Unity Hub](https://unity.com/download) and Unity `6000.3.29f1`. Add the **Web Build Support** module if you want to export.

1. Clone the repository:

   ```powershell
   git clone https://github.com/EddieKardirsson/arenapulse-unity.git
   ```

2. Add the folder as a project in Unity Hub and open it with `6000.3.29f1`.
3. Open `Assets/Scenes/ArenaScene.unity`.
4. Press **Play**.

---

## Building and exporting WebGL

1. In Unity, open **File > Build Profiles**, select **Web** and switch to that platform.
2. Check that `ArenaScene` is the only enabled scene. `SampleScene` stays disabled.
3. Build into an empty folder named **`game`**, for example `Build/game` (`Build/` is gitignored).
4. Copy the contents of that folder into `arenapulse-platform/frontend/public/game/`, replacing the previous build. You can also build straight into that directory.

The folder name matters because Unity names the build files after it. The web app and the header rules in `frontend/vercel.json` expect exactly:

```text
game/Build/game.loader.js
game/Build/game.data.unityweb
game/Build/game.framework.js.unityweb
game/Build/game.wasm.unityweb
```

[`frontend/vercel.json`](https://github.com/EddieKardirsson/arenapulse-platform/blob/master/frontend/vercel.json) serves the three `.unityweb` files with `Content-Encoding: br` and explicit MIME types (`application/wasm`, `application/javascript; charset=utf-8` and `application/octet-stream`), so the browser decompresses them natively instead of using Unity's JavaScript fallback. Files with other names would not match those rules.

When the version changes, update `bundleVersion` in Unity's Player Settings and `productVersion` in the web app's `UnityGameWrapper.tsx`.

---

## Testing

This repository has **no automated Unity test suite yet**. Changes are verified by playing in the Editor and by smoke-testing the exported WebGL build in the browser.

The automated tests for the API and web frontend live in [`arenapulse-platform`](https://github.com/EddieKardirsson/arenapulse-platform).

---

## Known limitations and accessibility

- **The game is not screen-reader accessible.** The HUD, upgrade picker and pause menu are drawn on the WebGL `<canvas>`, so assistive technology cannot read them.
- **`Tab` is intercepted by Unity.** Its WebGL runtime cancels `Tab` at the `window` level. The web wrapper releases unmodified `Tab` and `Shift+Tab` with a document-level listener so keyboard users can leave the canvas (WCAG 2.1.2). A build hosted without that wrapper does not include this fix.
- **No touch controls.**
- **A daily seed does not make runs identical.** Enemy order, spawn rolls and card rolls repeat, but positions follow the camera, spawn timing varies slightly with frame rate, and your choices and kills affect what happens next.
- **Play Again across 00:00 UTC.** The new daily run keeps the seed it started with, while its new session belongs to the next day's challenge.
- **A held result can be lost.** If a run ends before its new session ID arrives and the page is closed first, that result is never sent.

For performance and hosting measurements, see the platform's [`benchmark.md`](https://github.com/EddieKardirsson/arenapulse-platform/blob/master/docs/report-assets/benchmark.md).

---

## Related documentation

- [`arenapulse-platform`](https://github.com/EddieKardirsson/arenapulse-platform): web frontend, API and database
- [Game bridge contract](docs/game-bridge-contract.md)
- [Game theme and assets](docs/game-theme-and-assets.md)

---

## License and credits

The project is released under the [MIT License](LICENSE.md), © 2026 EddieKardirsson. Third-party assets keep their own terms:

- **Art, audio and fonts by [Kenney](https://kenney.nl):** [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Each pack under `Assets/Kenney/` includes its license file.
- **Liberation Sans** (bundled with TextMesh Pro): [SIL Open Font License](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).
- **EmojiOne sample emojis** (bundled with TextMesh Pro): provided by [EmojiOne](https://www.emojione.com/); see the [attribution notice](Assets/TextMesh%20Pro/Sprites/EmojiOne%20Attribution.txt) and review their licensing terms.
