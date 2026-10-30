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

### Rules still missing (not started)

1. **Development cards and Largest Army.** Needs the deck (14 knight, 5 VP, 2 road building, 2 year of plenty, 2 monopoly), buying (wool + grain + ore), "can't play on the turn bought", one play per turn, and Largest Army (3+ knights, +2 VP). The building-costs card already shows a greyed "Soon" Buy button for it.
2. **Player-to-player trading.** Only bank and harbor trades exist.
3. **Bank supply limit** (19 of each resource).
4. **Special build phase** for 5–6 player games.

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
