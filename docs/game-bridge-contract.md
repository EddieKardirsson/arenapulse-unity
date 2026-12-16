# ArenaPulse — Two-Way WebGL Game Bridge Contract

## 1. Overview & Lifecycle Flow

The Next.js frontend (`react-unity-webgl`) and the Unity 6.3 LTS WebGL build communicate exclusively via serialized **camelCase JSON strings** across two decoupled directions:

1. **Boot & Ready Signal (Unity → Web):** Once the WebGL canvas initializes its scene and `GameBridge` object, Unity invokes `NotifyUnityReady()` in `ArenaPulseBridge.jslib`, dispatching a `window` event (`arenapulse:unity-ready`) to React.
2. **Run Initialization (Web → Unity):** React fetches the authenticated player's equipped loadout (`GET /api/profile`) and unlocked items (`GET /api/armory`) from `ArenaPulse.Api`, builds an `InitPayload`, and sends it into Unity via `sendMessage("GameBridge", "InitializeRun", jsonString)`.
3. **Gameplay Loop (Unity Standalone):** Unity runs the 3-minute (180-second) top-down arena survival session locally with zero network calls during combat.
4. **Run Completion (Unity → Web → Backend):** When the boss is defeated, the 3-minute timer expires or player HP reaches `0`, Unity serializes a `RunResultPayload` and calls `NotifyRunCompleted(jsonString)` in `ArenaPulseBridge.jslib`, dispatching `arenapulse:run-completed` to React, which `POST`s the payload to `/api/runs` with the user's JWT Bearer token.
5. **Play Again (Unity → Web → Unity):** When the player starts another run after a finished one, Unity calls `NotifyRunRestarted()`, dispatching `arenapulse:run-restarted`. React mints a new `runSessionId` and answers with `InitializeRun`. See **Restart & Session IDs** below.

---

## 2. Cross-Stack Serialization Rules & File Locations

To guarantee zero parsing mismatches between **ASP.NET Core (`System.Text.Json`)**, **TypeScript**, and **Unity (`JsonUtility`)**:

- **Property Casing:** All JSON keys **must** use `camelCase`. ASP.NET Core uses `camelCase` by default; Unity `JsonUtility` serializes public C# fields verbatim, so Unity DTO fields use `camelCase` names directly.
- **No Dictionaries or Polymorphism:** Unity's `JsonUtility` does not serialize `Dictionary<TKey, TValue>` or C# `record` positional properties. All Unity-facing payloads use flat primitives, arrays/lists (`string[]`), and `[Serializable]` classes.
- **Timestamps:** ISO-8601 UTC strings (`"2026-12-05T10:30:00Z"`).
- **Item References:** Items are identified by their catalog `code` (`unlockables.code`), never by UUID. Fields carrying them end in `Code` or `Codes`.

### Item Catalog
`backend/ArenaPulse.Api/Data/DatabaseSeeder.cs` is the source of truth. A loadout is exactly one `Weapon` and up to two `Perk` items.

| Code | Category |
| :--- | :--- |
| `weapon_pulse_blaster` (starter) | `Weapon` |
| `weapon_arc_lance` | `Weapon` |
| `weapon_nova_orb` | `Weapon` |
| `perk_magnet_core` | `Perk` |
| `perk_overclock_coil` | `Perk` |

### Contract Implementation Files
- **Backend DTOs (`arenapulse-platform`):** `backend/ArenaPulse.Api/Contracts/GameBridgeContracts.cs`
- **Frontend Types (`arenapulse-platform`):** `frontend/src/types/game-bridge.ts`
- **Unity Bridge Models (`arenapulse-unity`):** `Assets/Scripts/Bridge/GameBridge.cs`
- **Unity WebGL Plugin (`arenapulse-unity`):** `Assets/Plugins/WebGL/ArenaPulseBridge.jslib`

---

## 3. Direction 1: Web → Unity (`InitPayload`)

Sent from Next.js to Unity via `sendMessage("GameBridge", "InitializeRun", JSON.stringify(payload))` when starting a run.

### Canonical JSON Example

```json
{
  "runSessionId": "8f3c2e1a-6b4d-4c9a-9e12-3a7b5d8c1f04",
  "playerId": "d290f1ee-6c54-4b01-90e6-d701748f0851",
  "displayName": "Valen",
  "equippedWeaponCode": "weapon_arc_lance",
  "equippedPerkCodes": [
    "perk_magnet_core",
    "perk_overclock_coil"
  ],
  "unlockedItemCodes": [
    "weapon_pulse_blaster",
    "weapon_arc_lance",
    "perk_magnet_core",
    "perk_overclock_coil"
  ],
  "targetDurationSeconds": 180
}
```

### Field Reference (`InitPayload`)

| Field | JSON Type | Description |
| :--- | :--- | :--- |
| `runSessionId` | `string` (UUID) | Unique run identifier generated when launching a run. |
| `playerId` | `string` (UUID) | Authenticated user's ID from `ArenaPulse.Api`. |
| `displayName` | `string` | Player's display name rendered in the HUD. |
| `equippedWeaponCode` | `string` | Code of the equipped weapon (e.g., `weapon_arc_lance`). |
| `equippedPerkCodes` | `string[]` | Codes of the equipped perks (`0`–`2` entries). |
| `unlockedItemCodes` | `string[]` | Codes of all weapons and perks the player has unlocked. |
| `targetDurationSeconds` | `number` | Run survival goal in seconds (`180`). |

---

## 4. Direction 2: Unity → Web → Backend (`RunResultPayload`)

Sent from Unity to React via `NotifyRunCompleted(jsonString)` in `ArenaPulseBridge.jslib`, then submitted to `POST /api/runs`.

### Canonical JSON Example

```json
{
  "runSessionId": "8f3c2e1a-6b4d-4c9a-9e12-3a7b5d8c1f04",
  "survived": true,
  "durationSeconds": 180,
  "enemiesDefeated": 342,
  "coinsEarned": 215,
  "score": 18450,
  "finalLevel": 14,
  "weaponUsedCode": "weapon_arc_lance",
  "completedAtUtc": "2026-12-05T10:33:00Z"
}
```

### Field Reference (`RunResultPayload`)

| Field | JSON Type | Description |
| :--- | :--- | :--- |
| `runSessionId` | `string` (UUID) | Must match the `runSessionId` passed in `InitPayload`. |
| `survived` | `boolean` | `true` on victory: the player survived the full `180` seconds or defeated the boss earlier; `false` on defeat. |
| `durationSeconds` | `number` | Elapsed survival duration in seconds (`1`–`180`). |
| `enemiesDefeated` | `number` | Total enemies eliminated during the run. |
| `coinsEarned` | `number` | Coins collected, to credit to `player_profiles.coin_balance`. |
| `score` | `number` | Final run score used for leaderboard ranking. |
| `finalLevel` | `number` | In-run character level reached before run end. |
| `weaponUsedCode` | `string` | Code of the primary weapon used during the run. |
| `completedAtUtc` | `string` (ISO-8601) | UTC timestamp when the run ended. |

### Server-Side Validation Bounds (`POST /api/runs`)
Before crediting `CoinsEarned` or persisting a `GameRun` row, `RunService` enforces:
- `RunSessionId` is non-empty and no `game_runs` row has it as its `id` (prevents duplicate replay submissions).
- `DurationSeconds` is between `1` and `185` (180s run cap + 5s clock tolerance); if `Survived == true`, `DurationSeconds >= 180`.
- `EnemiesDefeated`, `CoinsEarned`, and `Score` are `>= 0` and within plausible upper bounds (`EnemiesDefeated <= 5000`, `CoinsEarned <= 5000`, `Score <= 500000`).
- `FinalLevel` is between `1` and `100`, and `WeaponUsedCode` is a `Weapon` item owned by the authenticated player.

### Persistence Mapping (`game_runs`)

| Payload Field | Column | Notes |
| :--- | :--- | :--- |
| `runSessionId` | `id` | The primary key blocks duplicate submissions. |
| `survived` | `victory` | |
| `durationSeconds` | `survival_seconds` | |
| `enemiesDefeated` | `kills` | |
| `coinsEarned` | `coins_earned` | |
| `score` | `score` | |
| `completedAtUtc` | `completed_at` | |
| `finalLevel` | — | Validation only; not stored. |
| `weaponUsedCode` | — | Validation only; not stored. |

`user_id` comes from the JWT, never from the payload, and `is_validated` is set by the server after the checks above.

**Known gap (daily challenge):** `game_runs` also has `mode`, `seed_used`, `daily_seed_id`, and `started_at`, but neither payload carries a mode or seed. They stay outside this contract until the server defines how a run is started and trusted.

---

## 5. Restart & Session IDs

`runSessionId` is used for one result only, so every run after the first needs a new one.

- `arenapulse:run-restarted` carries no data. It is sent for **Play Again** after Victory or Defeat, not for a restart from the pause menu (that run sent no result, so its ID is still unused).
- React must answer **every** `run-restarted` event with one `InitializeRun` carrying a new, non-empty `runSessionId` and the current loadout.
- Unity does not wait: the new run is already being played. While Unity is waiting for an ID, `InitializeRun` updates the session ID, loadout, pilot name and duration **without** resetting the run. At any other time it starts a new run.
- A run that ends before its ID arrives is held in Unity and sent once the ID arrives, so `run-completed` can fire late. Held results are lost if the page is closed first.
- A repeated or empty `runSessionId` is not accepted as the new ID.

**Server validation still to change:** `POST /api/runs` requires `DurationSeconds >= 180` when `Survived == true` (see section 4), which rejects boss-kill victories. It has to accept a shorter duration for them.

---

## 6. Error & Recovery Handling

- **Invalid JSON from Unity:** If `JSON.parse(event.detail)` throws in React, log the malformed payload and display a non-blocking retry/return-to-hub banner without crashing the page.
- **Transient API Failure on `POST /api/runs`:** Cache the serialized `RunResultPayload` in `sessionStorage` until `POST /api/runs` returns HTTP `200`/`201` (or `409 Conflict` if already recorded), allowing the player to retry submission if Render is waking from cold start.