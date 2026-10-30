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
Settlements are now 1.2× larger and sit on a cream base. They are 0.27–0.55 tall above `PadTop` (previously 0.16–0.43).
`BoardView.cs:185` puts the vertex marker 0.25 above the pad when the vertex already has a building, so the marker now sits inside most settlements. Suggested value: about 0.6, or the building's renderer `bounds.max.y` + 0.05.

## Unchanged (no code impact)
- Model names, pivots (bottom-centre) and placement heights (`PlateTop 0.226`, `TokenFace 0.343`, `PadTop 0.215`, `LaneFloor 0.151`).
- Pieces still fit their slots. Roads are the same length and at most 0.312 wide, which fits the lane.
- The terrain tiles now use `M_HexTerrain`. Tokens, harbors, pads and docks still use `M_HexPalette`. Nothing in code references these material names.
