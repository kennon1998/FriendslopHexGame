# Art → Codex handoff

> **New user-approved future art task (2026-10-30):** See [Claude readability handoff](HANDOFF_CLAUDE_READABILITY.md) before modeling number tokens or port signs. Keep the original illustrated building-cost card; the user rejected its temporary text-only replacement.

> **Start with `/CODEX_HANDOFF.md`** (repo root): the current state of the whole project. This file is the round-by-round log.

_Last updated 2026-10-30 by Claude._

Claude owns the art (`Assets/Art`, `assets_src/`) and Codex owns the code. Claude edits code only with the user's explicit permission, and records it here. Everything below is finished, imported and checked in the Unity editor, and the code that turns it on is in place (see "Done by Claude").

---

## Git (read first)

- **Everything is on `main`.** PRs #1 (art) and #2 (scripts) are merged. The old `art/board-visibility-pass` and `code/scripts-sync` branches are history; don't build on them.
- The user runs one agent at a time and allows pushing straight to `main`. Pull before starting work.
- Not committed on purpose: `ProjectSettings/*`. It mixes the real product name and Unity Cloud link with an accidental "My project (1)" Windows Store package name. Review it before committing.

---

## What changed in the art (already done)

| Area | Change |
|---|---|
| **Water base** | New `SM_WaterBase_Standard/Extended`: same outline and size as `SM_Frame_*`, but solid, so hexes can go anywhere. The frames are unchanged. |
| **Terrain** | The six terrain FBX files use the new `M_HexTerrain` / `T_HexTerrain` (2048, bilinear, mips): colours matched to the reference map palette, plus a light grain. Tokens, harbors, pads and docks keep `M_HexPalette`. |
| **Ocean** | `T_Ocean` shifted to the reference water colour `#6CD0F8`. |
| **Number tokens** | Numbers about 1.45× larger. Token size and heights unchanged. |
| **Player pieces** | All 18 `SM_Piece_<Set>_<Kind>` are now simple original shapes: a gabled house, a hall with a wing, a bevelled road. Each has its set's player colour, a cream hex base (roads: a cream strip) and a thick outline. 252–816 tris each (was up to 80k). |
| **Player colours** | `M_Player_*` are more saturated, with Smoothness 0.6 and specular on. |
| **Robber** | `SM_Robber_Sandstorm` is now a smooth pawn (`M_Robber` + `M_Outline`). Same name, so it spawns as before. |
| **Table** | New `SM_Table_Standard/Extended`: a hexagonal walnut table with a felt tray cut to each board's outline. `M_TableWood`, `M_TableFelt`. |
| **UI kit** | `Art/Textures/UI/`: logo, panel, buttons, hex badge, vignette, menu and lobby backgrounds (see section 6). |

The downloaded Printables models (CC BY-NC / personal use only) were used **only** as proportion references in Blender. None of their geometry is in the project.

---

## Done by Claude (code, with the user's permission, 2026-10-30), on `main`
The user approved all six integration steps and asked Claude to make them, merge everything, and push to `main`. Tests: **12/12 EditMode passed**. Checked live in Play mode (menu + 5-player test game).

| File | Change |
|---|---|
| `BoardView.cs` | Spawns `SM_Table_Standard/Extended` and `SM_WaterBase_Standard/Extended` at the origin instead of `SM_Frame_*`. The table's tray holds the board. The upgrade-to-city marker is now 0.45 above the pad (was 0.25), clear of the taller settlements. |
| `CameraRig.cs` | Seats: `SetSeat(seat, players, extended)`, `SeatSide(seat, players)` (3p → sides 0,2,4 · 4p → 0,1,3,4 · 5p → 0–4 · 6p → 0–5), yaw = 60 × side, pitch 55, distance 12.5 / 14.5. **Space** (`ReturnToSeat`) eases back to the seat; right-drag or Q/E cancels the ease. Background colour is now a dark room `(0.07, 0.06, 0.06)`. |
| `OnlineGame.cs` | `Begin` / `BeginTest` call `rig.SetSeat(...)` instead of setting Pitch/Distance. **Merged two versions of the hand:** the uncommitted local fanned hand (`DrawHand`, hover-raise) now draws the `Resources/Cards/*` artwork from `fc86ab8` inside each card, with the old coloured card as a fallback. |
| `ModelKit.cs` | New UI texture slots (`MenuBackground`, `LobbyBackground`, `Title`, `Panel`, `Button*`, `HexBadge`, `Vignette`). `PieceSets.Colours` now match the new player materials. |
| `Editor/ModelKitBuilder.cs` | Rebuild also fills the UI texture slots from `Assets/Art/Textures/UI`. |
| `Ui.cs` | Menu skin: `MenuPanel`, `MenuButton` (wooden 9-slice states, cream text), `MenuBox(rect)`, `Badge(rect, colour)`. Each falls back to the old flat look if a texture is missing. The in-game HUD styles are unchanged. |
| `MainMenu.cs` | Main/Play/Join/Test pages: `T_UI_MenuBackground` (painted logo, no text title), walnut panel under the logo. Lobby: `T_UI_LobbyBackground` + vignette + `T_UI_Title`, with the panel over the water. Hex badges for player swatches, wooden buttons throughout. Built on `main`'s `554d368` version. |
| `Resources/ModelKit.asset` | Rebuilt: 51 models (tables and water bases included) + UI textures. |

Untested live: the lobby screen (it needs a hosted session). Its drawing code is the same as the menu's.
### Round 2 (user request, 2026-10-30): bots in hosted games, new lobby, seated camera, physical dice, room HDRI
| File | Change |
|---|---|
| `NetSession.cs` | `LobbyPlayer.IsBot`, `StartInfo.Bots` + `IsBot(seat)`. Host-only `AddBot()` / `RemoveBot(id)` / `CanAddBot`. Bot ids count down from `ulong.MaxValue - 16`. Bots get no `Info.Seats` entry and no seat key, and a rejoin can't claim a bot seat. |
| `OnlineGame.cs` | The host plays bot seats with `TestBot` (same pacing as local test). Dice roll when the phase leaves `Roll` (tracked via `shownPhase`/`shownCurrent`, because the host's engine mutates one state object). Hand: centred bottom-middle, cards 122×176, wider fan. The action panel moves bottom-right. `Cramped(w)` lifts the panels above the hand in windows narrower than 16:9. The trade panel moved up. |
| `DiceRoller.cs` (new) | Physical dice: each throw is pre-simulated in a private `PhysicsScene` (a lane on the table with invisible walls and a lid), then played back. Each die mesh is pre-turned so the engine's numbers land on top (face normals measured from `SM_Die`: +Y1 +X2 +Z3 −Z4 −X5 −Y6). Every client animates its own throw on the far side of the table from its seat; only the numbers are shared. |
| `CameraRig.cs` | Seated view: pitch 40, distance 15.5 / 18 (tall player sitting at the table edge, eye about 10 above the table), plus `Focus` (look-at point 1 unit toward the player so the board clears the hand). |
| `MainMenu.cs` | New lobby modelled on the user's lobby example: top bar (title, join code, copy), seat cards (colour strip, name, rendered piece preview, ✓ HOST/JOINED/BOT, Add bot / Remove), board preview and settings panel, bottom bar (Leave, status, Add bot, Start game). Adapts to narrow windows. Gameplay camera uses the room skybox. |
| `ModelKit.cs` / `ModelKitBuilder.cs` | `PiecePreviews[]`, `BoardPreviewStandard/Extended`, `RoomSkybox`. |
| Art | `SM_Die` (shown 1.4×), `T_UI_Piece_<Colour>`, `T_UI_Board_<Size>`, `T_RoomHDRI.exr` (ambientCG IndoorEnvironmentHDRI001, CC0, downscaled 8K→2K) + `M_RoomSkybox`. |
| `ProjectSettings.asset` | Windows graphics APIs: **D3D11 first** (auto off), to stop the editor's black flicker under DX12. Also commits the Unity Cloud project link (needed to host) and the product name. Restart Unity to apply. |

Tested: 12/12 EditMode. Live: hosted a real session (join code issued), added 2 bots, started; bots seated at [False,True,True]; 8 dice rolls on all six sides, correct faces, all on the table; seated camera, hand and lobby captured.

### Round 3 (user request, 2026-10-30): terrain tweaks, robber drag & drop with hand, card hand, square lobby, bigger tokens/harbors, closer camera
| File | Change |
|---|---|
| Art | Darker golds/ambers in the wheat and darker mountain greys (`T_HexTerrain`). Black outline shells on the sheep (`SM_Hex_Pasture` now has an `M_Outline` slot). Number tokens 1.45× wider (same thickness, so `TokenFace` is unchanged), with tile centres cleared of scenery under the token. `SM_HarborDock` 1.35×, `SM_HarborToken_*` 1.9×. New `SM_HandGrab` (cartoon hand, `M_Hand` + outline) and `T_UI_HandBack` / `T_UI_HandThumb` (card-holding hand layers). |
| `BoardView.cs` | `Robber` accessor (for drag and drop). Harbor chip sits 0.55 out along the pier (was 0.24) to fit its bigger size. |
| `OnlineGame.cs` | Robber drag and drop: press on the robber during `MoveRobber`, the grab hand picks it up and it follows the cursor, then drops on the hex under the cursor (illegal drop snaps back). Clicking a hex still works. Card fan held by the hand (palm drawn behind, thumb in front). Banner: "drag the robber". |
| `CameraRig.cs` | Closer seat view: pitch 44, distance 12.5 / 14.5, focus 1.3 toward the player. |
| `MainMenu.cs` | Lobby re-laid-out after the user's second example: name chips row, square portrait cards (colour frame + piece render) with a green ✓ ready box below (4 per row, 6 seats wrap 4 + 2), settings list with ◀ ▶ (game size, board, seats, your colour). |
| `ModelKit.cs` / builder | `HandBack`, `HandThumb`. |

Tested: 12/12 EditMode. Live: robber drag driven by Input System mouse events (picked up, hand followed, dropped on hex 9, phase advanced to Main, hand hid). Seat view, hand, tokens, harbors and the hosted lobby (with 2 bots) captured.

### Round 4 (2026-10-30): Asset Store "Stylized - Simple Hands"
- The user imported **Stylized - Simple Hands** (Asset Store) into `Assets/SimpleHands/`. Committed as-is, under the Asset Store EULA; the repo is private, so keep it that way if it ships with the pack.
- `ModelKit.GrabHandPrefab` = `SimpleHands/Prefabs/WhiteHand.prefab` (set by Rebuild Model Kit).
- `OnlineGame.ShowHand` now uses that rigged hand for the robber drag. The Animator is disabled, and `GrabPose` bone deltas curl the fingers into a pinch (fingers curl with −X; the back of the hand is +Y, fingers −Z, wrist +Z). The hand is scaled 0.9, and the fingertip centre is placed on the robber's head. Falls back to `SM_HandGrab` if the pack is missing.
- `T_UI_HandBack` / `T_UI_HandThumb` were re-rendered from the same rigged hand in a card-holding pose (palm forward, thumb folded across). The thumb layer keeps only triangles weighted to the thumb bones. Drawn at 270×270 behind and in front of the fan.

### Round 5 (2026-10-30): three hands, skin tones, two-handed card hold
- `OnlineGame.SkinTones` gives one tint per seat, applied to the card-holding hands and to the third (grab) hand.
- **Three hands.** On a robber turn, pressing on the robber runs this sequence (`cardsDown` / `reach`, 0.25 s and 0.3 s each, frame step capped at 1/30 s):
  1. both card hands and the fan drop below the screen;
  2. the third hand (`PlaceHand`, the Simple Hands rig, scale 1.4) reaches in from below the camera and grips the robber, which only follows the cursor once gripped;
  3. on release the robber is set down;
  4. the third hand pulls back;
  5. the card hands rise again.
- **Card hold.** `DrawHolders` draws the left hand (mirrored, thumb inward) on the leftmost card and the right hand on the rightmost. Each turns with its card and is 1.75× the card-width fit. The fingers line up with the card's outer edge and run behind the neighbouring cards, so none poke past the fan. The fan now sits at `RefHeight - 330`.

### Round 6 (2026-10-30): side-pinch robber grab, thumbs-up card hold
- **Grab hand.** `GrabPose` is now a side pinch: thumb and index pinch, the other fingers curled. `GrabTurn = Euler(30, 75, -100)` is applied after the view yaw, so the hand comes in from the right with the thumbnail toward the camera. The grip point is the midpoint of the extended index and thumb tips.
- **Card layers.** `T_UI_HandBack` / `T_UI_HandThumb` were re-rendered with the thumb pointing up (pressing on the card face) instead of folded across the palm. `FingerTopV` is now 0.27.

### Round 7 (2026-10-30): invisible hands
- User chose invisible hands: `OnlineGame.ShowHands = false` hides the card-holding hands and the grab hand. The cards still dip below the screen while the robber is moved and rise afterward; all hand code and art remain (set `ShowHands = true` to bring them back).

### Round 8 (2026-10-30): building-costs card with Buy, opponent card backs
- **Costs card.** `T_UI_BuildCosts` (the user's art) is drawn on the right under the log (`DrawCostsCard`). The Buy hit areas are `BuyButtons`, fractions of the 1136×1385 image.
  - A Buy button is lit when it's your Main phase and `Rules.Legal*` has a spot (which includes affordability). Pressing it selects the matching `Tool`, so the glowing spots appear and you click to place; the engine charges on placement.
  - The **Development Card** row is greyed "Soon": there are no development cards in the rules yet (`RulesetConfig` / `Engine` would need them).
  - The old Road/Settle/City buttons were removed from the action panel, which now has Trade and End turn only.
- **Card backs.** `T_UI_CardBack` (cut from the user's fanned card-back image) is drawn as a small fan with a count badge next to each opponent in the player list (`DrawCardBacks`). Your own row shows "N cards".
### Round 9 (2026-10-30): robber steal (rules), steal picker, opponents at the table
- **Rules change (user-requested).** These were the first edits to `Core`:
  - Moving the robber onto a hex touching opponents who hold cards now enters the new **`Phase.StealCard`** (appended to the enum). The mover sends **`ActionType.Steal`** with `Target` = the victim's seat, and one random card moves across. `Give` carries the face-down card the thief clicked, which is cosmetic only.
  - **`Rules.StealVictims(s, player)`** lists who can be robbed.
  - `TestBot` steals from the leader.
  - A new test, `RobberOnOpponentLetsMoverStealOneCard`, checks it. 13/13 pass.
- **UI.** `OnlineGame.DrawSteal`: "Who do you steal from?" buttons (skipped when only one player can be robbed), then that player's hand fanned face-down with `T_UI_CardBack`. The hovered card lifts, and clicking it steals. Opponent card-back fans in the player list are now flat offset stacks.
- **Players at the table.** New `TablePlayers.cs` seats a Kevin Iglesias **Human Character Dummy** per opponent. The prefab is picked by piece colour (`ModelKit.PlayerModelsMale/Female`; odd seats use the female model). Each is scaled to about 20 units tall and placed behind their side of the hexagon, arms posed toward the table, holding a fan of card-back quads sized to their hand (up to 7).
- **Seat camera** lowered to pitch 33, distance 16 / 18.5, focus 2.2 high, so you see the players across the table.
### Round 10 (2026-10-30): inked players, playing-card fan
- New `Assets/Art/Shaders/S_OutlineHull.shader` (`Friendslop/Outline Hull`, URP inverted hull) + `M_OutlineHull` (width 0.1; skinned meshes bake scale in) on `ModelKit.OutlineHull`. `TablePlayers.InkBody` swaps each dummy to URP Lit with the pack's palette texture (keeping its per-colour offset) tinted 0.62 darker and adds the outline as an extra material slot.
- Hand fan: cards now rotate about one pivot 430 below the hand (5.5° apart, max 36° spread), overlapping like a held hand of playing cards; the hovered card slides out along its own tilt.

### Round 11 (2026-10-30): fan arch fix, lower hand and camera
- Bug fix: `GUIUtility.RotateAroundPivot` takes screen pixels, but pivots were in scaled GUI units, so rotated cards drifted whenever the window wasn't 900 px tall. All rotations now go through `OnlineGame.RotateGui` (pivot multiplied by `GUI.matrix`).
- Fan: pivot radius 330, 7° apart (max 50°), drawn at `RefHeight - 225` so it arches along the bottom without covering the board. Seat camera pitch 27, focus height 1.4.

### Round 12 (2026-10-30): Esc menu + settings, rules fixes
- `GameSettings.cs` (new) and the Esc menu in `OnlineGame` (Resume / Settings / Controls / Leave / Quit). The main menu has Settings too.
- Rules: discard half on a 7 (`Phase.Discard`), Longest Road (+2 VP), win check at turn start. Details are in `/CODEX_HANDOFF.md` §1. EditMode 15/15.

### Round 13 (2026-11-09): number tokens and port signs are on the models; screen-space badges removed (done by Claude with the user's permission, uncommitted)
- Art: `SM_Token_{02..12}` have a near-black body/rim, white face, larger digits and pips (6/8 red, 6/9 underlined). Footprint, height 0.126, pivot and `TokenFace` unchanged.
- Art: `SM_HarborToken_*` are now rectangular signs (1.22 × 0.80) sitting at water level with no post: resource-coloured rim (cream for Generic), near-black plate, white resource name, plate top y 0.225. New `SM_HarborRate_{2,3,4}` hold the white "N:1" and share the sign's origin. All registered in `ModelKit.asset`.
- Code: `OnlineGame.DrawBoardNumbers` and its call removed. `BoardView.Build(s, viewerYaw)` faces tokens with `Euler(0, viewerYaw, 0)` and signs with `Euler(0, viewerYaw + 90, 0)`, and picks `SM_HarborRate_{rate}` from the ruleset (a rate with no model logs a warning and shows no ratio). `CameraRig.SeatYaw` added; `OnlineGame.Show` passes it. Per-client presentation only, no networking or rules touched.
- Harbor rates outside 2–4 need another `SM_HarborRate_N` model.
- At water level the dock's railings and boat draw over the sign edges (thin lines; text stays readable).
- Checked in Play mode at 1280×720: standard board seats 0 and 1, extended board seat 0, no console errors or warnings.

### Round 14 (2026-11-10 → 11-12): square port signs, separate name label, angled seat camera (done by Claude with the user's permission, uncommitted)
- Art: ports are now a square sign (`SM_HarborToken_*`, 0.79 × 0.79, plate top 0.225) with `SM_HarborDock` as a boardwalk around three sides. The lettering is two models that share the sign's origin: `SM_HarborRate_{2,3,4}` (big "N:1", upper part) and new `SM_HarborLabel_{Brick,Generic,Grain,Lumber,Ore,Wool}` (resource name, or "ANY", underneath).
- Code: `BoardView.Build` spawns the plate and dock along the coast (`AlongX(outward)`, sign at `HarborSignOut` 0.51 out) and the rate + label with `signFacing` (`viewerYaw + 90`), so the lettering reads upright from the seat.
- Fix (11-12): the six `SM_HarborLabel_*.fbx.meta` had been created with different import settings (bakeAxisConversion off, animation on, no M_HexPalette remap), which turned the name 180° so it sat upside down on top of the ratio. They now match the other board FBX metas. A board built before a reimport loses the label material (magenta) until it is rebuilt.
- Code: `CameraRig.TopDownPitch` 74 → 60 → **52** (the user asked for more tilt), distances 15 / 18.5 → **14 / 17.3** so the board fills more of the screen. Standard board checked live; extended framing scaled by the same ratio, not yet checked.
- Art (11-12, HD pass, no code impact): `T_HexTerrain` 4096 (same swatch layout ×2, importer max 4096, aniso 8), `T_Ocean` 4096 source / imported at 2048 aniso 8, `T_TableWood` 4096 (aniso 8), `T_TableFelt` 2048 (aniso 8). Re-exported with bevels/chamfers, same bounds, pivots and heights: `SM_Token_*`, `SM_VertexPad`, `SM_HarborDock`, `SM_HarborToken_*`, `SM_Table_Standard/Extended` (rounded rim edges, rim grain UVs). Terrain tile meshes unchanged.
- Lighting (11-12, matched to the Blender previews): `MainMenu.ShowGameplay` now calls `ApplyBoardLighting()`. It sets ambient to **Flat, linear (0.50, 0.54, 0.61)** because the dim room HDRI is only the backdrop and gave a murky blue fill of about 0.15–0.24. It also makes the directional light **white** (it was Unity's default warm 1/0.957/0.839). `M_HexTerrain`, `M_HexPalette` and `M_Ocean` `_BaseColor` are now **1.0** (were 0.76 / 0.9 / 0.8, which darkened the textures).
- Pieces (11-12): the 12 `SM_Piece_<Set>_{Settlement,City}` now have black ink lines (0.014 square tubes on `M_Outline`) along every hard edge (dihedral > 28°) plus the silhouette shell. That's about 2.5k tris per settlement and 3.8k per city; bounds unchanged. `BoardView.Sync` places them **upright** with `Euler(0, viewYaw + BuildingTurn, 0)` (`BuildingTurn = 60`, `viewYaw` saved in `Build`). It replaces Codex's sideways "profile" rotation, which suited the old top-down camera. Roads are unchanged (no ink lines yet). The lobby renders `T_UI_Piece_*` still show the old pieces.
- Pieces (11-15, art only, no code impact): the six `SM_Piece_<Set>_Road` now have the same black ink lines: 0.014 tubes on `M_Outline` along the body's top and vertical corners, where the body meets the cream strip, and around the strip's top rim. That's 444 tris each. Bounds (0.658 × 0.246 × 0.144), pivot, mesh names and materials are unchanged, so `LaneFloor` placement is unaffected. The six `T_UI_Piece_{Red,Blue,Yellow,White,Orange,Green}` lobby renders were re-rendered at the same 320×320 size and file names (GUIDs kept) from the current inked settlement and city. Checked in Play mode (test game, standard board, seat 0): houses and cities stand upright on their pads, and roads sit in their lanes, all with ink lines.
- Dice (11-12): `DiceRoller` now throws onto the **board**, board-game style. The pre-simulated physics arena is a floor at y 0.36 (just above the number tokens), a 12-wall invisible ring of radius 3.9 standard / 5.0 extended, and a lid. Dice are 1.9× (0.57 across) and are tossed in from the roller's edge toward the middle. They settle in about 2.2–2.9 s near the centre, hold for 1.6 s, then hop over 0.7 s to the table wood on the side to the roller's right (`ParkTurn -60`, inset 1.15) and stay there showing the result. The roller's own side is below the seat camera's view. `Duration` is still the time to rest, so `OnlineGameFeedback` timing is unchanged. The result and face-turn logic are unchanged.
- Settings: `PC_RPAsset` MSAA off → **4×**. The game camera had no anti-aliasing at all (no URP camera data, MSAA 1), which made the board edges jagged and soft.

### Round 15 (2026-11-15): ambient life on the tiles (done by Claude with the user's permission)
- Code: new `Assets/Scripts/Game/BoardAmbience.cs`. `BoardView.Build` calls `BoardAmbience.Attach(tile, model, seed)` on every tile it spawns; that is the only change in `BoardView.cs`. It is visual only and per client: it reads no game state and sends nothing, and it doesn't use `BoardView`'s rng, so tile rotations are unchanged. Every actor is a child of its tile and placed in the tile's own space, so the tile's random 60° turn applies.
  - Pasture: 16 `SM_Amb_Sheep` start where the baked sheep stood. They graze (nodding), turn, then trot to a free spot within 0.22 of home, sometimes toward a neighbour. The 3 sheep in the fence pen stay in it.
  - Fields: a `SM_Amb_Tractor` (×0.85) with a spinning `SM_Amb_TractorReel` drives a harvesting loop on the crop at radius 0.52/0.585, from −28° to +10° in tile space. It puffs chaff and drops a `SM_Amb_HayBale` every ~7 s; bales stay for 30 s, then shrink away.
  - Mountains: a static `SM_Amb_MineYard` (portal, rails, ore heap; origin = tile origin) and a `SM_Amb_MineCart` that rolls out of the tunnel, tips onto the heap with a dust puff, and is pushed back. The cycle is about 16 s.
  - Hills: smoke puffs (`SM_Amb_Smoke`) from the existing kiln chimney at tile (0.682, 0.415, 0.089). A `SM_Amb_Wheelbarrow` (×1.2) worker shuttles between the clay mound and the brick stacks, loaded one way (`SM_Amb_WheelbarrowLoad` shown) and empty on the way back.
  - Desert: two `SM_Amb_Tumbleweed` (×1.5) roll and hop downwind (random wind per tile), steer round cacti, rocks and the token, then fade out and respawn.
- Data: `Assets/Resources/Ambience/SM_Hex_{Pasture,Fields,Mountains,Hills,Desert}.bytes`, a height + walkable grid per tile baked in Blender ("AMB1" header, 91×101 cells, step 0.02, Unity tile space; uint16 = height×20000, bit 15 = blocked). Everything keeps 0.40 clear of the tile centre (number token and robber).
- Art: the 10 `SM_Amb_*` FBXs (registered in `ModelKit.asset` via Rebuild Model Kit). In the tiles, the 16 baked sheep and 4 stray legs were removed from `SM_Hex_Pasture` (now 16.6k faces). Rocks/crystals in the mine corridor were removed from `SM_Hex_Mountains`. Bales and wheat clumps in the tractor's path were removed from `SM_Hex_Fields`. Bounds, pivots and materials are unchanged.
- If a tile mesh changes, re-bake its `.bytes` (Blender script: largest island = ground; other islands more than 0.012 above it = obstacles, padded by 0.03; plus a 0.04 rim margin).
- Checked in Play mode (test game, standard board): all five tile types animate, with no console errors or warnings from the new code. EditMode tests: 36/36. The extended board uses the same tiles but wasn't viewed.

### Round 16 (2026-11-15): UI overhaul, first pass of the user's UI guide (done by Claude with the user's permission)
- The UI stays IMGUI. All screens now build through two files:
  - `UITheme.cs` (new): colours, type scale (Caption 22 / Body 24 / Label 27 / HudNumber 40 / H1 54 / Display 100 at the 900-high reference, i.e. the guide's 1080 values × 0.833), radii, motion timings, the two fonts and `ReduceMotion`.
  - `Ui.cs` (rewritten kit): `PanelBox` (the one chunky rounded panel), `Round`, `InsetBox`, `Chip`, `Text` / `Outlined` / `FitSize`, `Btn(rect, text, enabled, ButtonKind, selected)` and `LayoutBtn` (hover grow, press sink, sounds, gold frame + check when selected), `Slider`, `BeginPop`/`EndPop` (popup scale-in), `Number` (punch + green/red flash on change), `Announce` / `DrawAnnouncer` (big centre banner), and `UiSound` (generated hover, press, confirm, cancel, open, stinger; volume = Effects).
  - **Rule for new UI: use `Ui` + `UITheme` only. No raw `new Color(...)` or literal font sizes in screen code, and no text under `UITheme.Caption`** (a few compact labels still use 18–20; see below).
- Fonts (OFL, licences beside them): `Assets/Resources/Fonts/TitanOne-Regular.ttf` (display) and `Lato-Bold.ttf` (body).
- In-game layout (`OnlineGame.cs`, `EconomyUi.cs`, `OnlineGameFeedback.cs`): players are a top strip in turn order (`PlayerCard(seat)` is the single source for its rects; the flying cards and row flash use it). The active card grows, gets a gold frame and a TURN chip. Development / Player trade and the bank (resource chips with letter + count) sit in a left panel under the strip. The phase panel (top right), costs card, hand (bottom left) and action bar (bottom right) stay where the user asked for them earlier.
- Banners: `OnlineGame.NoteMoments` announces YOUR TURN, ROBBER! (after the dice settle), LONGEST ROAD / LARGEST ARMY changing hands, and the winner.
- Settings: new Interface tab with "Reduce motion" (`GameSettings.ReduceMotion`, key `set.reducemotion`). All buttons, tabs, toggles and sliders use the kit.
- Checked in Play mode at a 1046×528 Game view: main menu, settings, test page, in-game HUD, development and player-trade popups, pause menu, a banner. EditMode 36/36. **Not viewed:** the online lobby, bank trade, steal, discard and game-over popups, banners firing during real play, and the sounds (not listened to).
- Not done from the guide: gamepad navigation and device glyphs, text/HUD scale sliders, a high-contrast mode, uGUI/TextMeshPro, and the camera comfort settings. Some compact labels are still 18–20 (player-strip "road N" and "cards", bank chips, phase explanation).

### Round 17 (2026-11-16): shared robber event, watched steal, development card overhaul (done by Claude with the user's permission, uncommitted)
The user allowed the Game scripts and `NetSession` for this. `Assets/Scripts/Core/` was not touched.
- **New network message `ef.show`** (`NetSession.SendShow` / `ShowReceived`): small cosmetic "cues", never game state. A client sends its own cursor to the host; the host checks that it is that seat's turn, stamps the seat and relays it to everyone. The host also sends "moment" cues right before the state they belong to. Cue kinds (`OnlineGame.ShowCue`): robber hold (board x/z, about 12 per second while dragging), robber let go, steal pick (victim seat + hovered card), stolen (thief, victim, card index, **never the resource**), dev card bought (seat only), dev card played (seat, kind, Monopoly resource + cards taken, Year of Plenty picks).
- **`OnlineGameShow.cs` (new)**: everything all players watch.
  - Robber: red frame round the screen and a ribbon naming who has it during `MoveRobber` / `StealCard`; the piece follows the mover's drag live on every screen with their name over it; on a hex change it flies in an arc and lands with outline, sparks, thud and "BLOCKED". `BoardView.Sync` still sets the rest position; `UpdateRobberShow` owns the transform every frame except during the local drag.
  - Steal: `DrawSteal(w, mine)` is the one picker. The thief's is clickable; everyone else sees the same panel driven by the thief's cues (chosen victim, lifted card, a marker in the thief's colour). Possible victims get a red frame on the player strip, the chosen one a TARGET chip.
  - Reveal (`StealReveal`): the card rises, holds and flies to the thief. Only the thief and the victim see it turn face up (each works the resource out from its own hand change in `ClaimStolenCard`); others see the back and "X stole a card from Y".
  - Bots: `BotSteal` acts the steal out (choose, run along a few cards, take) with the bot's normal victim. `Run` holds bots back for the length of a moment (`MomentPause`).
- **`DevCards.cs` (new)**: card art `Resources/Cards/dev_{knight,victory,roads,plenty,monopoly,back}.png` (512x740, source `assets_src/blender/dev_cards/make_dev_cards.py` + `dev_cards.blend`, original models). Dev cards sit in the hand fan after the resources (NEW tag when bought this turn); clicking one opens the panel. The panel shows the five kinds with counts, the deck and Buy, the selected card's rule, the reason it cannot be played, and the Year of Plenty / Monopoly pickers. The old text list in `EconomyUi.cs` is removed.
- Shared card moments (`DevMoment`): a bought card flies face down from the deck to its owner (the buyer sees it turn over, "You drew ..."); a played card flips up mid-table with the player's name and its effect.
- Other edits: `OnlineGame.cs` (hooks in `Begin`, `Show`, `Run`, `UpdateBots`, `Update`, `OnGUI`, drag release, `DrawHand`), `OnlineGameFeedback.cs` (a stolen card no longer flies in from the bank).
- Tested: EditMode 36/36. Play mode, local test with bots: robber ribbon and frame, thief picker, steal reveal as thief, spectator picker with TARGET, played-card moment, the card panel and hand. **Not tested: two real clients over Relay** (cue relay, live robber drag seen remotely, reveal as victim). Opponents' dev card counts are still hidden; showing them needs a public count in `PlayerState.ForViewer` (Core).

## Unchanged (no code impact)
- Placement heights: `PlateTop 0.226`, `TokenFace 0.343`, `PadTop 0.215`, `LaneFloor 0.151`. All pivots are bottom-centre.
- Roads are still about 0.66 long and at most 0.31 wide, which fits the lane.
- No code references the material names `M_HexTerrain` / `M_HexPalette`.

## Known issues
- **`Assets/Resources/Cards/*.png` were committed without Git LFS** (in `fc86ab8`), even though `.gitattributes` routes PNGs through LFS. Git reports "should have been pointers" and shows them as modified. To fix: `git lfs migrate import --include="Assets/Resources/Cards/*.png"`, or `git rm --cached` + re-add them with LFS installed.
- **The painted logo in `T_UI_MenuBackground` is misspelled: it reads "FriendSlcp".** If it isn't regenerated, draw `T_UI_Title` over the sign area (about `(420, 20, 760, 240)` at 1600×900), or ask Claude for a corrected crop.
- The editor flickers black on DX12 (NVIDIA). Launch Unity with `-force-d3d11`, or set Player > Windows Graphics APIs to D3D11 first.
- A duplicate windowless Unity instance was seen running on this project. Close it if it's still there.

## Round 18 — Done by Claude (2026-11-16, code with the user's permission)

Four small fixes the user asked for. 36/36 EditMode tests pass; not yet looked at in a running game.

- `BoardView.Sync`: roads are spawned at `localScale.x = 0.74` (0.66 → 0.49 long on a 1.0 edge) so their ends stop short of the settlement or city on the corner. The road FBX is unchanged.
- `M_Player_White.mat` and `PieceSets.Colours[3]`: white is now a light grey (0.85, 0.85, 0.84). The lobby render `T_UI_Piece_White` was not re-rendered.
- `OnlineGameFeedback.FlyTime` 0.6 → 0.8 (resource cards flying to players).
- `GameSettings.ShowPhaseHelp` (PlayerPrefs `set.phasehelp`, default on; Settings → Interface → "Turn help panel"). When off, `OnlineGame.OnGUI` skips `DrawPhasePanel`, which also hides the `Banner()` line inside it.

### Round 18b — victory point cards must be played (rules change, asked for by the user by name)

- `PlayerState.VictoryCardsPlayed` (new, public). `PublicVictoryPoints` adds it; `VictoryPoints` is now the same as `PublicVictoryPoints`. A victory point card in hand is worth nothing and stays hidden (`ForViewer` already strips other players' development cards).
- `Engine.PlayDevelopment`: a victory point card can be played in Roll or Main on your turn (not in special building). It ignores the one-card-per-window limit and the bought-this-window wait, then runs `CheckWin`.
- `TestBot.Development`: bots play a victory point card as soon as they hold one.
- `DevCards.cs`: the Victory Point card has a Play button and new text. `OnlineGameShow.PlayedEffect`: "+1 victory point".
- `EconomyTests`: `NewlyBoughtVictoryPointWinsButSpecialBuildingMustWait` became `VictoryPointCountsOnlyWhenPlayedAndNotDuringSpecialBuilding`; the hidden-hand test expects 0 points for a held card.

## Round 19 — Done by Claude (2026-11-20, cleanup with the user's permission)

No behaviour change. Presentation code only (`Assets/Scripts/Game/`). 36/36 EditMode tests pass.

- Removed dead code: `DiceRoller.Hide`, `EconomyUi.DrawQuantity`, `Ui.Lane`, `Ui.Sea`, `Ui.MenuPanel`, and `OnlineGameFeedback.Fade` (a private copy of `Ui.Fade`).
- `EconomyUi.DrawPickCard`: the one shared drawing for a pickable resource card (frame, art, dimming, count badge). Used by the trade sides and by Year of Plenty / Monopoly in `DevCards`.
- Deleted the stray `StealCheck.Pick` / `StealCheck.Steal` files (each held `[]`) in the project root.
- Still unused, not touched because they are in Core or networking: `Topology.EdgeBetween`, `NetSession.BroadcastState`.
