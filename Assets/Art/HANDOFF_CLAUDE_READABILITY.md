# Claude art handoff: readable board numbers and port conversions

User-approved direction, 2026-10-30. Future art task; do not begin modeling until the user asks Claude to proceed.

The user approved the clearer number/port presentation and wants Claude to model it into the existing board later. The user then explicitly requested the BUILDING COSTS CARD BACK TO THE OLD WAY: keep the original illustrated ModelKit.BuildCosts card and its Buy regions. Do not replace that card with the temporary plain-text panel.

## Approved visual target

- Top-down only, directly over board center. Tight zoom: distance 17.5 standard / 21.5 extended, FOV 40. Rotation/zoom remain; no seated player mannequins.
- Readable, upright tile numbers on cream faces with near-black digits. 6 and 8 use deep red. Keep probability pips: 2/12=1, 3/11=2, 4/10=3, 5/9=4, 6/8=5. No token for the desert. The current screen overlay skips the robber's tile so it does not paint over the robber.
- Ports display a large ratio over a short resource label: 3:1 / ANY for generic ports; 2:1 / LUMBER, BRICK, WOOL, GRAIN or ORE for specific ports. Values currently come from the active ruleset, not hardcoded artwork. Preserve this data-driven mapping when integrating models.
- Port signs use a dark matte face, white lettering, and a narrow resource-colored border (cream border for generic). Ratios/resources must remain easy to read overhead; avoid tiny sideways symbols or shiny embossed lettering. Preserve the docks and their existing placement.
- Keep the existing colorful terrain palette but reduce the pale/washed-out look. Terrain, ocean and palette materials were already matte (smoothness/metallic/specular/reflections off). Current neutral BaseColor/Color tints are M_HexTerrain=0.76, M_Ocean=0.80, M_HexPalette=0.90. Do not apply these tints twice if baking darker textures.

## What is currently temporary presentation

- Assets/Scripts/Game/OnlineGame.cs: DrawBoardNumbers draws native-screen-pixel number and port badges, keeping them upright under camera rotation. This is the approved readability reference, not finished 3D sign geometry.
- Number badges are about 35px square at 720px screen height, cream (1, 0.96, 0.85), dark border (0.10, 0.075, 0.05), dark ink (0.06, 0.045, 0.03), red ink (0.65, 0.025, 0.02). Digits are roughly 24px at this size.
- Port badges are about 70x46px at 720px screen height, dark face (0.055, 0.065, 0.075), white ratio around 21px, resource around 13px. These are screen-space references, not world-unit mesh dimensions.
- Port badge centers use topology edge midpoint + outward direction * 0.95, projection height y=0.45. BoardView currently spawns the existing harbor docks but does NOT spawn SM_HarborToken_* chips; the chip assets remain intact.
- Original SM_Token_* number models still spawn below the new number overlay. Coordinate code integration with Codex so final modeled tokens do not display duplicate numbers. Do not remove the overlays until modeled replacements have passed readability checks.
- Dynamic on-screen labels remain upright from all player seats. A static modeled label will rotate with the board. Plan a camera-facing label solution with Codex, or validate equivalent readability from all six seat orientations; matching one screenshot alone is insufficient.
- Bank/port trade controls now show current per-resource rates and an explicit Give N -> Get 1 summary. These are functional UI; do not bake trade buttons or HUD into board meshes.

## Existing assets and scope

Read CONTEXT.md, CLAUDE.md, CLAUDE_ROLE.md and CODEX_HANDOFF.md first. Reopen the CURRENT workspace Blender source assets_src/blender/hex_forest_poc.blend before editing; avoid stale external duplicates.

Modify the existing tokens/signs/materials incrementally. Preserve both boards (19/30 hexes), mesh scale/pivots, terrain, pads, road lanes, water outlines, harbor edges, piece sets, robber placement, GUIDs and gameplay. Do not remodel the whole board. Source art and token models were retained.

Code ownership remains with Codex under CLAUDE_ROLE.md. Record required model registration or rendering changes in HANDOFF_CODEX.md; this handoff is not blanket authorization to edit gameplay/networking code. Existing uncommitted work must be inspected and preserved. Nothing in this pass was committed or pushed.

## Visual references and verification

Workspace reference: menu-validation/ports-after.png (1280x720) shows the approved upright ports, number badges, darker terrain and clearer HUD. Its plain-text building-cost panel was subsequently REJECTED; use the original illustrated building-cost card instead. menu-validation/text-before.png shows the earlier readability problem.

Once modeled, check actual Unity Game view at 1280x720 and a larger resolution, standard and extended boards, all seat orientations, zoom/rotation, robber coverage, road/settlement placement, and port tooltips. Keep digits and ratios readable without depending on directional light or reflections. Validate the ORIGINAL illustrated building-cost card remains intact.

Current validation: Unity compiled with zero errors/warnings after the port/readability pass; standard-board badges/material colors were visually inspected. Extended framing, tooltip hover and revised bank-trade layout/execution were not freshly verified. The bank-trade layout cannot be opened normally during setup. Building-card restoration validation is recorded in CONTEXT.md.
## Final approved-state reference

Use workspace menu-validation/claude-board-reference-final.png as the latest reference: it includes the ORIGINAL illustrated building-cost card restored alongside the readable number/port badges and darker terrain. Visually checked at 1280x720. Local Unity compilation is up to date with zero errors/warnings, and the test is running in Play mode.


## Later HUD positioning request

User subsequently requested the held-card fan at bottom-left, original illustrated building-cost card lower at bottom-right above action controls, and phase explanation at top-right. Treat these as the current layout target; earlier screenshots predate this positioning update.


- Latest camera request: closer default/Space-reset distances are now 15 standard / 18.5 extended, centered overhead. Earlier screenshot distances are historical.


- Latest verified layout reference: workspace menu-validation/closer-corner-hud.png (1280x720, standard board, distance 15). Phase panel top-right, illustrated costs lower-right, hand caption bottom-left. This zoom crops outer water and some top/bottom port badges; do not treat these crops as changes to board topology or port availability. Nonempty fan and extended appearance still need visual checks.


- Later user request: buildings sideways to read better overhead. Runtime BoardView settlement/city presentation now tilts existing models 55 degrees on X and vertically seats their bounds on PadTop, leaving horizontal vertex positions unchanged. Preserve this side-visible intent when later refining building art; source meshes were not edited.


- Building orientation follow-up: user requested one right rotation after the tilt. Current settlement/city presentation is Euler (55, 90, 0), retaining pad-height alignment.


- IMPORTANT superseding orientation clarification: user wants the PENTAGON house silhouette (walls + roof peak), with a similarly recognizable city profile. Partial tilt and right yaw were rejected. Existing settlement ridge runs along local X, so current runtime rotation is Euler (0,90,90), exposing the end profile directly upward and keeping peak toward board +Z. Keep meshes on pads; do not infer approval for previous (55,90,0).


- City profile correction: houses use Euler (0,90,90) to expose their pentagon gable end; cities use Euler (90,0,0) to expose their broad STEPPED/L-shaped side. Both visually checked in local Unity; screenshots pentagon-buildings.png and city-profile-corrected.png under workspace menu-validation. Do not apply the house rotation to cities: it collapses the stepped silhouette.

