# Art → Codex handoff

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
## Unchanged (no code impact)
- Placement heights: `PlateTop 0.226`, `TokenFace 0.343`, `PadTop 0.215`, `LaneFloor 0.151`. All pivots are bottom-centre.
- Roads are still about 0.66 long and at most 0.31 wide, which fits the lane.
- No code references the material names `M_HexTerrain` / `M_HexPalette`.

## Known issues
- **`Assets/Resources/Cards/*.png` were committed without Git LFS** (in `fc86ab8`), even though `.gitattributes` routes PNGs through LFS. Git reports "should have been pointers" and shows them as modified. To fix: `git lfs migrate import --include="Assets/Resources/Cards/*.png"`, or `git rm --cached` + re-add them with LFS installed.
- **The painted logo in `T_UI_MenuBackground` is misspelled: it reads "FriendSlcp".** If it isn't regenerated, draw `T_UI_Title` over the sign area (about `(420, 20, 760, 240)` at 1600×900), or ask Claude for a corrected crop.
- The editor flickers black on DX12 (NVIDIA). Launch Unity with `-force-d3d11`, or set Player > Windows Graphics APIs to D3D11 first.
- A duplicate windowless Unity instance was seen running on this project. Close it if it's still there.
