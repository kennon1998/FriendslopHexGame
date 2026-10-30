# Art → Codex handoff (2026-10-30)

Art changes are done and verified in the Unity editor. Three small code changes are needed. Claude does not edit gameplay code, so these are for Codex.

## 1. Swap the water frame for the solid water base
`Assets/Scripts/Game/BoardView.cs:54` currently spawns `SM_Frame_Standard` / `SM_Frame_Extended`.
New models `SM_WaterBase_Standard` / `SM_WaterBase_Extended` (`Art/Tiles/`) have the same outline and size, but no hole, so hexes can be placed anywhere.

```csharp
Spawn(s.Board.Rows.Length > 5 ? "SM_WaterBase_Extended" : "SM_WaterBase_Standard", Vector3.zero, Quaternion.identity, boardRoot);
```
Then run **Tools > Friendslop Hex Game > Rebuild Model Kit** so `ModelKit.asset` registers the two new FBX files.

## 2. Match the UI swatch colours to the new player materials
`PieceSets.Colours` in `Assets/Scripts/Game/ModelKit.cs` drives the lobby and HUD swatches. The player materials now use:

| Set | Material | New colour (r, g, b) |
|---|---|---|
| Frontier | M_Player_Red | 0.92, 0.09, 0.07 |
| Medieval | M_Player_Blue | 0.08, 0.33, 0.95 |
| Aztec | M_Player_Yellow | 1.00, 0.85, 0.04 |
| Castle | M_Player_White | 0.97, 0.97, 0.95 |
| Village | M_Player_Orange | 1.00, 0.46, 0.04 |
| Round | M_Player_Green | 0.10, 0.72, 0.26 |

## 3. Raise the "upgrade to city" marker
Every settlement now uses the same simple house on a cream base and is 0.39 tall above `PadTop`.
`BoardView.cs:185` puts the vertex marker 0.25 above the pad when the vertex already has a building, so the marker sits inside the house. Suggested value: 0.45, or the building's renderer `bounds.max.y` + 0.05.

## 4. Put the board on the wooden table
New models: `SM_Table_Standard` / `SM_Table_Extended` (`Art/Tiles/`, materials `M_TableWood`, `M_TableFelt`).
- The tabletop surface is at **y = 0**, the same height the board already sits at. A felt tray is cut to the exact board outline (5 cm clearance), with a wooden rim up to y = 0.17. **Spawning the table at the origin anchors the board in the tray; no offset is needed.**
- The table's six sides line up with the board's six flat sides. Legs go down to y = −12.
- In `BoardView.Build`, next to the water base spawn:

```csharp
Spawn(s.Board.Rows.Length > 5 ? "SM_Table_Extended" : "SM_Table_Standard", Vector3.zero, Quaternion.identity, boardRoot);
```
Then run **Rebuild Model Kit**. Optionally set the camera background (`CameraRig.Ensure`) to a dark room colour such as `(0.07, 0.06, 0.06)`, so the table edge doesn't sit on blue-grey.

## 5. Seat cameras (tilted down from each side of the hexagon, free look kept)
These values were tested in Blender with Unity's vertical FOV of 40°. They frame the whole board, the rim and a strip of tabletop. In `CameraRig` terms (rotation = `Euler(Pitch, Yaw, 0)`, position = `rot * (0, 0, -Distance)`):

| Board | Pitch | Distance |
|---|---|---|
| Standard | 55 | 12.5 |
| Extended | 55 | 14.5 |

- The six seats face the six flat sides: **Yaw = 60 × seat** (seat 0 = yaw 0, the side facing −Z).
- Spread players evenly around the table:

| Players | Seats |
|---|---|
| 3 | 0, 2, 4 |
| 4 | 0, 1, 3, 4 |
| 5 | 0, 1, 2, 3, 4 |
| 6 | 0–5 |

- Each client starts at its own seat. Right-drag orbit and scroll zoom stay as they are. **Space** (or a "My seat" button) eases back to the seat, for example by lerping Yaw/Pitch/Distance over about 0.4 s.
- Keep the pitch clamp at 25–89 so the camera can't drop below the rim.

## 6. Main menu and lobby art (`Assets/Art/Textures/UI/`)
All UI textures are uncompressed, with no mipmaps, clamped, and alpha set as transparency.

| Texture | Size | Use |
|---|---|---|
| `T_UI_Title` | 1600×480 | Logo (3D lettering + tile emblem). Replaces the "Friendslop Hex Game" text label. Draw at about 640×192 GUI units. |
| `T_UI_Panel` | 512×512 | Walnut panel. `GUIStyle.normal.background`, `border = new RectOffset(40,40,40,40)` |
| `T_UI_Button_Normal/Hover/Pressed/Disabled` | 512×128 | Button states → `normal` / `hover` / `active` / disabled. `border = 26` on all sides. Text colour cream `(0.97, 0.92, 0.80)` |
| `T_UI_HexBadge` | 128×128 | White hex with a dark outline. Tint with `GUI.color = PieceSets.Colours[set]` for lobby player swatches (replaces the square boxes). |
| `T_UI_Vignette` | 512×512 | Full-screen dark edge overlay behind the menu panels. |

**Menu backdrop:** instead of `cullingMask = 0`, show the table with a standard board on it, using `CameraRig.AutoSpin = true`, `Pitch 32`, `Distance 24` for a slow cinematic orbit. Then draw `T_UI_Vignette` stretched over the screen, followed by the logo and panels. The lobby can use the same backdrop.

## Unchanged (no code impact)
- Model names, pivots (bottom-centre) and placement heights (`PlateTop 0.226`, `TokenFace 0.343`, `PadTop 0.215`, `LaneFloor 0.151`).
- Pieces still fit their slots. Roads are the same length and at most 0.312 wide, which fits the lane.
- The terrain tiles now use `M_HexTerrain`. Tokens, harbors, pads and docks still use `M_HexPalette`. Nothing in code references these material names.
