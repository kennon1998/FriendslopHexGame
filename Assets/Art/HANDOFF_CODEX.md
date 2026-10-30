# Art → Codex handoff

_Last updated 2026-10-30 by Claude (art only, no gameplay code touched)._

Claude owns the art (`Assets/Art`, `assets_src/`) and Codex owns the code. Everything below is finished, imported and checked in the Unity editor. The "To do" items are the code changes needed to turn it on. File names, pivots and placement heights have not changed, so nothing existing breaks before these changes are made.

---

## Branches and PRs (read first)

| Branch | PR | Contents |
|---|---|---|
| `art/board-visibility-pass` | #1 | All of `Assets/Art` + `ArtDocs/` (layout mockups) |
| `code/scripts-sync` | #2 | Your `Assets/Scripts`, `Tests`, `Resources/ModelKit.asset`, package manifest. Committed as-is, unedited. |

- The two PRs touch no files in common, so merge them in either order. Then `git switch main && git pull`.
- ⚠️ Until both are merged, **don't switch branches inside the Unity project folder.** `Assets/Art` is untracked on the other branches, and git deletes it from disk on switch.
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

## To do (code)

### 1. Solid water base, `BoardView.cs:54`
```csharp
Spawn(s.Board.Rows.Length > 5 ? "SM_WaterBase_Extended" : "SM_WaterBase_Standard", Vector3.zero, Quaternion.identity, boardRoot);
```

### 2. Table under the board, `BoardView.Build` (next to #1)
The tabletop surface is at **y = 0**, where the board already sits. The felt tray fits the board outline with 5 cm clearance, and the rim rises to y = 0.17. Spawning at the origin anchors the board; no offset is needed.
```csharp
Spawn(s.Board.Rows.Length > 5 ? "SM_Table_Extended" : "SM_Table_Standard", Vector3.zero, Quaternion.identity, boardRoot);
```
The table's six sides line up with the board's six flat sides, and the legs go down to y = −12. Suggested camera clear colour: dark room `(0.07, 0.06, 0.06)`.

**After 1 and 2, run Tools > Friendslop Hex Game > Rebuild Model Kit** (it registers `SM_WaterBase_*` and `SM_Table_*`).

### 3. UI swatch colours, `PieceSets.Colours` in `ModelKit.cs`
| Set | Material | Colour (r, g, b) |
|---|---|---|
| Frontier | M_Player_Red | 0.92, 0.09, 0.07 |
| Medieval | M_Player_Blue | 0.08, 0.33, 0.95 |
| Aztec | M_Player_Yellow | 1.00, 0.85, 0.04 |
| Castle | M_Player_White | 0.97, 0.97, 0.95 |
| Village | M_Player_Orange | 1.00, 0.46, 0.04 |
| Round | M_Player_Green | 0.10, 0.72, 0.26 |

### 4. "Upgrade to city" marker, `BoardView.cs:185`
Settlements are now 0.39 tall above `PadTop`. Raise the marker from 0.25 to **0.45**, or use the building's `bounds.max.y + 0.05`.

### 5. Seat cameras, `CameraRig.cs` (tilted down from each side, free look kept)
Tested in Blender at Unity's 40° vertical FOV. Camera rotation = `Euler(Pitch, Yaw, 0)`, position = `rot * (0, 0, -Distance)`.

| Board | Pitch | Distance |
|---|---|---|
| Standard | 55 | 12.5 |
| Extended | 55 | 14.5 |

- **Yaw = 60 × seat.** Seat 0 is yaw 0, the side facing −Z. The six seats face the six flat sides.

| Players | Seats |
|---|---|
| 3 | 0, 2, 4 |
| 4 | 0, 1, 3, 4 |
| 5 | 0, 1, 2, 3, 4 |
| 6 | 0–5 |

- Each client starts at its own seat. Keep right-drag orbit and scroll zoom. **Space** (or a "My seat" button) eases back over about 0.4 s. Keep the pitch clamp at 25–89.

### 6. Main menu and lobby, `MainMenu.cs` / `Ui.cs`
Layout mockups at the 1600×900 reference size: `ArtDocs/mock_main_menu.png`, `ArtDocs/mock_lobby.png`. They show layout only; labels are listed below.

**Textures (`Assets/Art/Textures/UI/`)**

| Texture | Size | Use |
|---|---|---|
| `T_UI_MenuBackground` | 1672×941 | Main menu full-screen background. **The logo is painted into the image.** |
| `T_UI_LobbyBackground` | 1536×1024 | Lobby full-screen background (island board around open water) |
| `T_UI_Title` | 1600×480 | Clean rendered logo for the lobby header (draw at 480×144) |
| `T_UI_Panel` | 512×512 | Walnut panel, 9-slice `border = 40` |
| `T_UI_Button_Normal/Hover/Pressed/Disabled` | 512×128 | Button states, 9-slice `border = 26`, text colour `(0.97, 0.92, 0.80)` |
| `T_UI_HexBadge` | 128×128 | White hex. Tint with the player colour for lobby swatches (replaces the square boxes) |
| `T_UI_Vignette` | 512×512 | Dark edge overlay; draw stretched at about 60% over the lobby background |

**Drawing (IMGUI, inside `BeginScaled()`; GUI units, reference height 900)**
```csharp
// Full-screen background, cropped to fill like the mockups
GUI.DrawTexture(new Rect(0, 0, w, Ui.RefHeight), bg, ScaleMode.ScaleAndCrop);

// Styles (load once, e.g. Resources or a serialized field)
panelStyle  = new GUIStyle { normal = { background = T_UI_Panel }, border = new RectOffset(40, 40, 40, 40) };
buttonStyle = new GUIStyle(GUI.skin.button) {
    normal = { background = T_UI_Button_Normal,  textColor = cream },
    hover  = { background = T_UI_Button_Hover,   textColor = cream },
    active = { background = T_UI_Button_Pressed, textColor = cream },
    border = new RectOffset(26, 26, 26, 26), fontSize = 22, fontStyle = FontStyle.Bold };
```

| Screen | Layout (1600-wide reference; centre horizontally as `w/2 - width/2` on other aspects) |
|---|---|
| **Main menu** | Background `T_UI_MenuBackground`. **No title label** (it's painted in). Panel `(600, 330, 400, 300)`. Buttons 344 wide, 28 px inset: **Play** (64 h), **Test** (64 h), **Quit** (48 h), 18 px apart. The sub-pages (Play / Join / Test) reuse the same panel, grown downward as needed; keep below y = 330 so the logo stays visible. |
| **Lobby** | Background `T_UI_LobbyBackground` + `T_UI_Vignette` at 60%. `T_UI_Title` at `(560, 8, 480, 144)`. Panel `(470, 160, 660, 640)`. Join code row at top, player list with `T_UI_HexBadge` tinted swatches (34 px), six piece-set buttons in a 3×2 grid (190×44), then **Start game** (420×56) and **Leave** (150×56) along the bottom. |

The camera can stay at `cullingMask = 0` behind these screens, because the backgrounds are full-screen images.

---

## Unchanged (no code impact)
- Placement heights: `PlateTop 0.226`, `TokenFace 0.343`, `PadTop 0.215`, `LaneFloor 0.151`. All pivots are bottom-centre.
- Roads are still about 0.66 long and at most 0.31 wide, which fits the lane.
- No code references the material names `M_HexTerrain` / `M_HexPalette`.

## Known issues
- **The painted logo in `T_UI_MenuBackground` is misspelled: it reads "FriendSlcp".** If it isn't regenerated, draw `T_UI_Title` over the sign area (about `(420, 20, 760, 240)` at 1600×900), or ask Claude for a corrected crop.
- The editor flickers black on DX12 (NVIDIA). Launch Unity with `-force-d3d11`, or set Player > Windows Graphics APIs to D3D11 first.
- A duplicate windowless Unity instance was seen running on this project. Close it if it's still there.
