# Friendslop Hex Game: state of the project (handoff for Codex)

_Written by Claude on 2026-10-30. Everything below is on `main`._

This document describes **what the game is now** and **what Claude changed**, so Codex can pick up without reading the history. The round-by-round log is in `Assets/Art/HANDOFF_CODEX.md`.

> **How we work.** One agent runs at a time, and the user allows pushing straight to `main`. Claude normally does art only, and changes code only when the user asks for it. Every code change Claude made was requested by the user.

---

## 1. Rules engine (`Assets/Scripts/Core`)

`Engine.Apply(seat, action)` is still the only thing that changes `GameState`, and it runs on the host only. Claude made the following rules changes, all at the user's request:

| Rule | Where | Notes |
|---|---|---|
| **Robber steal** | `Phase.StealCard`, `ActionType.Steal`, `Rules.StealVictims` | Moving the robber onto opponents who hold cards makes the mover pick a victim. One random card is taken; `GameAction.Give` is the face-down card that was clicked (cosmetic only). |
| **Discard on 7** | `Phase.Discard`, `ActionType.Discard` (`GameAction.Cards` = int[5]), `GameState.DiscardOwed`, `RulesetConfig.DiscardLimit = 7` | Everyone holding more than 7 cards discards half, rounded down, before the robber moves. **Discard is the only action accepted from a seat that isn't `Current`.** Once every debt is paid, the phase becomes `MoveRobber`. |
| **Longest Road** | `Rules.LongestRoadLength`, `Engine.UpdateLongestRoad`, `PlayerState.RoadLength` / `LongestRoad`, `RulesetConfig.LongestRoadMin = 5`, `LongestRoadPoints = 2` | Recomputed after every road and settlement, since a settlement can cut an opponent's road. The holder keeps it while still tied for longest; otherwise it goes to the single longest player, or to nobody on a tie. Worth +2 VP. **Note:** `PlayerState.VictoryPoints` hard-codes `+2` because `PlayerState` can't see the ruleset. |
| **Win at turn start** | `Engine.EndTurn` → `CheckWin(next player)` | Covers points gained on someone else's turn. |

Enum values were **appended**, so existing numbers didn't change. `TestBot` handles `Discard` (with the new `TestBot.Discard(state, seat)`) and `StealCard`.

**Tests: 15/15 EditMode pass.**
- New: `RobberOnOpponentLetsMoverStealOneCard`, `SevenMakesBigHandsDiscardHalfBeforeTheRobber`, `LongestRoadNeedsFiveAndIsWorthTwoPoints`.
- `TestBotTests` now drives discards through the seat that owes cards; the bots play 10 full games at each player count from 3 to 6.

### Gameplay additions by Codex (2026-10-30)

All four formerly missing systems are now implemented locally, not yet committed or pushed:

- **Development / Largest Army:** `Core/Economy.cs` extends Engine. Seeded 25-card standard / 34-card extended decks; buying costs wool, grain and ore. One non-VP play per action window, never in the purchase window. Knight resumes the prior phase after moving/stealing, including before rolling. Road Building places up to two free legal roads. Plenty takes available bank resources; Monopoly transfers opponents' chosen resource. Largest Army requires three knights and strictly more to take it. Hidden VP cards count automatically to win, including when bought.
- **Domestic trades:** targeted resource bundles with recipient acceptance/decline, inventory revalidation and atomic exchange. No gifts, overlapping resource types, stale replay or domestic trading in extra windows. Offers expire at window end. Bots accept affordable offers receiving at least as many cards as they give.
- **Finite bank:** 19 each standard / 24 extended. Setup, production, building costs, discards, bank trades and Plenty conserve resources. A production shortage cancels that resource unless only one player is owed it, in which case they get the remainder.
- **Extended turns:** Paired Players defaults for 5–6 players: the third seat after the primary receives a bank-trade/build/development window. Host can select legacy Special Building in the extended lobby: all other seats build/buy clockwise, without trading/card play/winning. `Turn` counts action windows for card eligibility; `PrimaryPlayer` and `ExtraWindow` track rotation. Turn mode uses player count; bank/deck size uses board size.
- **UI/bots:** `Game/EconomyUi.cs` adds development and player-trade panels below the player list. Cards can also be bought from the existing costs artwork. Bank stock, free-road targets, extra-window banners and Largest Army are shown. Bots handle the cards and windows.
- **Hidden state:** `GameState.ForSeat` hides opponents' resource types/development cards and deck order. Public resource hand counts remain; end-game snapshots reveal hands. Initial updates, action broadcasts and rejoins use per-seat views. Lobby/start payloads carry turn mode. Enum values are appended; do not mix older clients with this build.
- An explicit roll counter prevents pre-roll card plays from replaying prior dice. Pause disables the underlying HUD.
- Dice placement update: `OnlineGame.Show` uses the primary roller's seat side, so throws happen in front of that player on every screen, replacing the viewer-relative far side. Unity compile passed; Play mode verified both dice in the correct lane for all five seats with a fixed viewer.
- Camera option: Settings > Controls > Top-down view, saved locally as `set.topdown` (default off, reset supported). Applies live per player. Camera stays at 90 degrees while rotating/zooming, frames both board sizes, and Space restores the selected view; turning it off restores seated framing. Unity compile and standard/extended live-switch smoke checks passed; inspected overhead gameplay at 1456x718. No assets or networking changed.

**Validation:** Unity compilation: zero errors/warnings. **36/36 EditMode tests pass**, including 60 bot simulations across 3–6 players and both extended modes, checking legal actions, nonnegative bank/hands and resource conservation. The simulations cap at 2000 actions and do not assert every game ends in victory. Focused tests cover card timing, army ties, free-road limits, VP wins, shortages, trade revalidation/replay, paired order and recipient secrecy.

Play mode: inspected development, Plenty and domestic-trade screens at 1456×718; smoke-tested game action handlers for buying, Plenty, bot acceptance and paired transition with resource conservation. A real private lobby with four bots showed the new selector; switching to Paired Players and starting carried the mode and 24-card bank into a five-player game. Left the temporary session. Helper: workspace `menu-validation/GameplaySmoke.cs`; screenshots: `Assets/Temp/pipeline-screenshots/` (temporary QA artifacts).

**Still to validate:** separate human client trades, delivery of per-seat snapshots and rejoin. An initial hosted-start helper failed after in-Play script changes; a fresh Play session passed. Stopping the initial lobby directly produced Netcode `NetworkSceneManager.Dispose` null-reference errors; clean leave in the fresh session succeeded. Networking teardown was not changed or claimed fixed.

**Edge policies:** Road Building places as many roads as remain legal/available and cannot start with none. Plenty takes two resources, or the remaining bank total if fewer than two exist. VP reveal is automatic when eligible to win. Art, dimensions and existing asset GUIDs were preserved.

---

## 2. Game layer (`Assets/Scripts/Game`)

| File | What it does now |
|---|---|
| `BoardView.cs` | Spawns `SM_Table_*`, `SM_WaterBase_*` and the tiles, tokens, pads and harbors. The harbor chip sits **0.95** along the pier. Exposes `Robber` for dragging. |
| `CameraRig.cs` | Seat view: `SetSeat(seat, players, extended)` gives yaw 60×side, **pitch 27**, distance 16 / 18.5, and `Focus` 0.4 toward the player and 1.4 up. Space eases back to your seat. Orbit, zoom and invert read `GameSettings`. |
| `OnlineGame.cs` | Turn HUD, a bigger playing-card fan pivoting about one point and arching along the bottom, robber drag and drop, the steal picker, the discard panel, the harbor hover readout, the building-costs card with Buy buttons, opponent card-back fans with counts, the dice trigger, bots for hosted games, and the **Esc menu**. All GUI rotation goes through `RotateGui` (see the gotcha below). |
| `TablePlayers.cs` | Seats a Kevin Iglesias Human Character Dummy for each opponent in their piece colour, with a darker URP Lit material and an outline. Arms are posed toward the table, and each holds a fan of card backs matching their hand. |
| `DiceRoller.cs` | Physics dice, pre-simulated in a private `PhysicsScene` and replayed, then turned so the engine's numbers land face up. They land on the side of the table across from the viewer. |
| `MainMenu.cs` | Painted menu background, a lobby modelled on the user's example (name chips, square seat cards, settings list, Add bot), and a **Settings** button. |
| `NetSession.cs` | `AddBot` / `RemoveBot` / `CanAddBot`; `StartInfo.Bots`. The host plays bot seats. |
| `GameSettings.cs` (new) | Settings saved in PlayerPrefs and applied at startup. Graphics: quality preset, display mode, resolution, v-sync, frame cap. Audio: master, music and effects volume (`AudioListener.volume` = master). Controls: orbit sensitivity, zoom speed, invert Y, harbor hover info. `GameSettings.Draw(rect)` is the shared settings screen used by the Esc menu and the main menu. |
| `ModelKit.cs` / `Editor/ModelKitBuilder.cs` | The kit also holds the UI textures, piece and board previews, card back, costs card, room skybox, player models, outline material and grab-hand prefab. **Run Tools > Friendslop Hex Game > Rebuild Model Kit after adding art.** |

### Esc menu (in game)
- Esc toggles it. The game keeps running for the other players; the board ignores clicks while it's open.
- Pages:
  - **Resume**
  - **Settings** (Graphics / Audio / Controls tabs)
  - **Controls** (list of keys)
  - **Leave game / Leave test**
  - **Quit to desktop**
- Display and resolution changes are skipped in the editor, so they don't resize the editor window. They apply in builds.
- Music and effects volume are stored, but **the game has no audio yet**. Route future `AudioSource`s through these values (for example with an AudioMixer).

### Gotchas
- **`GUIUtility.RotateAroundPivot` takes screen pixels.** Our IMGUI is scaled to a 900-px reference height, so pass `GUI.matrix.MultiplyPoint3x4(guiPoint)`. That's what `RotateGui` does. Unconverted pivots look fine at exactly 900 px and skew everywhere else.
- **The Human Character Dummy uses `Unlit/Texture`** with a colour palette texture. Each colour is a texture **offset**, so copy `mainTextureOffset` when swapping materials.
- **Skinned meshes bake their scale in**, so the outline width in `M_OutlineHull` (0.1) is roughly world units.
- **`Assets/Resources/Cards/*.png`** were committed without Git LFS and show as modified locally. It's harmless.

---

## 3. Art and third-party content

- **Original art** (Claude, in `Assets/Art`):
  - terrain, tokens, harbors, pieces, robber, dice, table and water base
  - UI kit: panel, buttons, badges, title, previews
  - outline shader
  - Blender source in `assets_src/blender/hex_forest_poc.blend`
- **User-supplied images:** the menu and lobby backgrounds, building-costs card, card back, card faces (`Resources/Cards`), and the room HDRI (ambientCG, CC0).
- **Asset Store packs, committed for the build:** `Assets/SimpleHands` (Stylized Simple Hands) and `Assets/Kevin Iglesias` (Human Character Dummy). **Keep the repo private while these are in it.**
- **Hands are hidden** (`OnlineGame.ShowHands = false`, at the user's request). The hand code and art are kept behind that switch.

## 4. Testing tips (how Claude verified things)

- **Unity CLI:**
  - `unity command script run --file X.cs --entry Type.Method` runs editor code in the open editor.
  - `unity command test run --mode EditMode` runs the tests.
  - `unity command capture game_view --width 1456 --height 718` takes a screenshot. **Test at a non-900 height.**
- **Driving the mouse in Play mode:**
  - Add a virtual Input System mouse (`InputSystem.AddDevice<Mouse>`) and `MakeCurrent()` it, because the real mouse overrides `Mouse.current`.
  - Set `editor.playmode set_run_in_background`, and let input reach the unfocused Game view.
- **Wait for Play mode before scripting it.** Starting a test game twice stacks two boards.
