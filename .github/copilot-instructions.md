# TermCity project guidance

## UI conventions

- All menus, submenus, dialog boxes, confirmation prompts, hover tooltips and
  other popup surfaces must use the same terminal treatment: a black background,
  two closed white border lines spaced four logical pixels apart, and the shared
  12-logical-pixel content inset. Apply this automatically to new or changed UI;
  do not wait for an explicit styling request.
- Reuse `TerminalFrame` in `godot/TerminalFrame.cs` for control-based frames and
  its tooltip style for Godot's `TooltipPanel` theme. Do not introduce default
  Godot popup styling or unrelated border implementations.
- Preserve colored text headers and accessible focus states within these frames.
- Maintain the tight terminal look across the whole interface: top-bar sections,
  sidebar, construction rail, map frame, camera controls and popups. Use compact,
  even padding, square corners and clean double-white border joins. Preserve
  existing single-line table/icon exceptions; do not add bulky gutters, rounded
  cards, ornamental medieval frames, gradients or default Godot button chrome.
- Medieval and reference-game styling cues apply to the world,
  not the surrounding UI. New rendering modes and controls must integrate with
  the existing terminal themes and `TerminalFrame`, not replace the interface's
  black background, white borders or established typography.
- Construction icons are an explicit exception: each icon gets one white
  outline. Only the surrounding rail uses the shared double-line border flowing
  from the header. At three-way joins, keep the outer line continuous and the
  inner square corners separate; never bridge the space between branch lines.
- Verify affected popup styling and layout with the Godot integration smoke
  checks, including narrow windows.

See [the developer guide](../docs/DEVELOPMENT.md) for architecture and validation
commands.

## Map and artwork direction

- Terminal styling and terminal-derived layout constraints apply only to the
  intentional UI. World rendering must not inherit glyph aspect ratios, ASCII
  artwork, terminal pixel dimensions or terminal-era resource layouts. Choose
  world-space representations for current and future terrain/building work.
  Existing geometry, gameplay and original artwork goals below remain valid;
  they are not terminal-style restrictions.
- Do not use stippling, scattered dots, squiggles or fine-line textures for map
  artwork or area overlays. Vacant areas use a small, regular checkerboard of
  broad translucent color blocks, with clear zone colors and visible terrain
  between the stronger checks.
- Keep the medieval setting with original, restrained artwork compatible with
  the approved textured building packs. Natural terrain, trees and rocks should
  use detailed organic geometry and textured materials, not voxel cubes or
  pixel-block substitutes. This direction does not restyle other buildings or
  the terminal interface. Classic city builders and medieval strategy games are inspiration for
  perspective, palette and atmosphere only: never import, trace or reproduce
  their sprites, textures, models, screenshots or distinctive artwork.
- The default map is genuinely tilted and rotatable, not merely top-down sprites
  drawn at a different angle. Preserve visible roofs, fronts and sides, the
  right-facing initial camera, and the optional overhead view.
- Larger plots should expand buildings, wings and courtyards horizontally, not
  stretch towers. Center windows between timber posts and floor bands; leave
  readable doorways and evenly spaced, nonoverlapping crenellations. Enlarge
  cramped placement footprints rather than squeeze details together.
- Make the entire visible building clickable, including roofs and overhangs;
  preserve frontmost picking, camera-aware placement and panning, and legacy
  saved footprints when building sizes change.
- Keep normal zoom close enough to read building details. Render the 3D scene at
  native panel resolution with edge antialiasing; do not restore half-resolution
  upscaling that causes small-detail artifacts. Map zoom and time-speed labels
  are distinct; time uses 1x/2x/3x for Slow/Medium/Fast.
- Use coherent textured grass, earth and water with readable surface relief,
  not featureless gradients, dense bright flecks or thin squiggly wave lines.
  Trees need connected trunks/branches and textured clustered foliage; rocks
  need rounded, weathered detail rather than stacked boxes or bare low-poly forms.
  Keep closed bank faces aligned with logical water. Preserve buildability, bridge rules,
  road curves, widths and grades intact.
- Hills should have natural continuous silhouettes and detailed grass/earth/rock
  surfaces. Rendering, support/collision, picking, feature/actor grounding and
  road surroundings must share the authoritative surface; never smooth only the
  picture while retaining invisible stairs. Preserve intended relief and water
  datums, and ground building plots on level foundations across slopes.
  Do not add regular horizontal color bands, recessed strata or plank-like
  striping to natural cliff, riverbank or road-cut faces.
- Roads in perspective use dedicated centerline meshes, with shoulders,
  terrain cutouts and cut/fill walls derived from the same offset edges.
  Preserve disjoint junction surfaces, shared grades, actual-triangle picking,
  cached chunks and original pixel materials; do not restore painted terrain
  roads or grid-mask cutting heuristics. Measure actual minimap click-to-render latency on
  large random maps and populated cities, not only buffered camera pans.
- Road types meet as ordinary intersections, never automatically generated
  highway on-ramps. Poorly angled minor-road approaches may delay travel.
  Keep traffic-circle placement atomic, previewed and undoable as ordinary roads.
- Knock down thin terrace/cut-wall remnants into supported road grade; keep
  substantial hilltops. Water must not inherit hill levels. Rivers need
  consistent downstream flow and gentle gradients; waterfalls are exceptional,
  not a default repeated terrain effect. Render bridges over water and short
  steep valleys with decks, parapets and supports, retaining terrain underneath.
- Generate water as a drainage system, not independent wet tiles: a channel
  must remain connected to its receiving basin or map-edge outlet, and a
  confluence must join upstream branches into one downstream course. Lakes and
  seas are level basins; only the connected channel should carry a downstream
  grade. For example, shoreline smoothing may round a narrow river bend but
  must not leave two pools joined only at a point or add a dry sill across it.
  Verify narrow bends, mouths and lake shallows in both the logical map and the
  rendered surface across multiple seeds.
- Road inspection and selection must match the actual mesh, with no "drawn
  nearby" status fallback. Retired painted-road, ASCII-map and glyph-animation
  tests should remain explicitly skipped; keep current geometry/gameplay tests.
- Perspective service-range guides must remain screen-space circles at every
  tilt and zoom, not projected ellipses or terminal-aspect-stretched rings.
- Allow perspective panning beyond boundaries so every map edge can reach the
  viewport center. Preserve off-map picking/placement rejection and clip minimap
  viewport outlines to the real map. Dragging must continue over off-map space.
- Slow perspective drags must move continuously in screen space, not zigzag from
  cell snapping or terrain-height changes. Use planar drag anchors and retain
  fractional camera movement; keep terrain-aware picking separate.

For imported house work, also follow the focused
[building asset learnings](instructions/building-assets.instructions.md).

## Enemy artwork and animation

- Before changing any enemy or defender artwork, rig, weapon animation, combat
  timing or attack approach, follow the
  [enemy-animation instructions](instructions/enemy-animation.instructions.md)
  and read the [verbal animation brief and lessons](../docs/ENEMY_ANIMATION.md).
  They preserve the approved orc choreography and the reusable anatomy, grip,
  timing, spacing, corner-retreat and native-validation patterns for other enemies.
- Keep each species distinct. Reuse these constraints and workflow, not an
  identical orc body or combo for goblins, trolls or other combatants.

## Simulation decisions to preserve

- Fresh normal settlements enable the founder and approved full-size Stone Home
  housing by default; only the Stone Home tier is integrated so far. Apply new
  interactive defaults at fresh-game/New City boundaries, not serialized config
  field initializers. Loads, restarts, geographic scenarios and diagnostic
  fixtures retain their established rules.
- Roads are optional travel-speed boosts, not settlement/connectivity gates.
  Sims walk over land; repeated journeys gradually form persistent paths toward
  reachable roads and between nearby buildings, including roadless settlements.
  Render paths as connected turns/junctions reaching building edges, not detached
  dashes. Water crossings still need bridges.
- Services have travel delays and capacity limits, not hard radius cutoffs.
  Petitions and reports should distinguish missing dispatch, awaiting arrival,
  slow response, and near/full capacity. Keep the expanded service ranges.
- Residents must not expect or petition for locked services. Growing Hamlet at
  250 souls unlocks entry-level fire, watch/sheriff, healing and learning.
  Village at 500 unlocks grain management, Market Cross and Granary; do not
  impose grain costs, hunger or famine before that permanent milestone.
- Treat multi-cell buildings as one building for population, jobs, income,
  upkeep and service output. Single-click zoning must reserve a complete plot;
  explain cramped plots or stalled growth instead of reporting them as ready.
- See [population rules](../docs/POPULATION.md) and the developer guide for
  formulas, tier gates, persistence and rendering details.

## Verification and completion

- Coordinate shared source edits, builds and native windows with fresh explicit
  handoffs; a delayed old grant must not override the active owner's slot.
  Yield at coherent, compilable checkpoints for bounded UI review turns and
  release the slot while waiting for image feedback.
- **Night mode**: when the user says "night mode" or asks for quiet overnight
  work, disable all spoken/audio notifications and automatic interactive game
  launches/relaunches until the user explicitly turns night mode off. Continue
  implementation, bug checks, tests and performance analytics quietly. Prefer
  headless validation; do not open graphical smoke windows overnight. Preserve
  existing user game windows. Suppress already-scheduled audio alerts as well.
  Night mode is currently **OFF** (disabled October 12, 2026). The normal
  completion/preview rules below are active.

- For renderer changes, inspect a graphical capture and test rotation, zoom,
  picking and previews, not just compilation. Preserve batching, cached terrain,
  buffered panning and separate indicator updates; selection must not rebuild
  the entire city. Check large random maps and populated scenarios using the
  existing perspective performance smoke test and its frame/interaction budgets.
- When performance is close to a budget and requested functionality and correctness
  checks pass, finish the work instead of repeatedly chasing incremental gains.
  Note the measured result, budget and overrun in the final chat summary; do not
  hide the finding or weaken the benchmark. Near-limit performance findings alone
  do not block completion. Crashes, correctness failures and substantial
  regressions still require fixes. Continue deeper optimization only when asked.
- Keep intermediate builds and tests quiet. Use the local herald voice only after
  the final game build and requested functional validation are finished.
  Do not use audio to announce test results.
  If a game window is already open, preserve it and do not open another one.
  Otherwise, launch that exact latest Debug build while validation runs; confirm
  the owned process stays alive and startup reports no errors. Do not launch
  stale binaries or rebuild files underneath an already-running preview.
- Monitor only whether the mouse has moved since launching the preview, not
  keystrokes or other user activity. If tests fail before any mouse movement,
  close only the preview process launched for that validation attempt, fix the
  failure, rebuild and relaunch quietly while rerunning relevant tests.
  Once the mouse has moved, do not automatically close the user's preview;
  report the failure and obtain permission before interrupting it. If pointer
  monitoring is unavailable, do not assume the user has not interacted.
- Report validation outcomes in the final chat summary, explicitly distinguishing
  passed checks from failed checks and near-limit performance findings.
  Test results must be silent, not spoken.
  Reserve "All is ready, sire" for fully verified completion.
- Announce completion with a brief generic medieval-soldier/herald-style
  synthesized line, not a chime, only when requested work is fully finished and
  verified, just before the completion summary. On this macOS workstation use
  `say -v Samantha -r 175 "All is ready, sire."`; vary with similar short lines such
  as "The work is done, my lord." or "All is in order, sire." Use original wording
  and a stock local synthetic voice, not copied game voice clips or impersonation
  of a specific actor. Prefer natural speech and pacing: completion announcements
  need not sound 16-bit, and should not use robotic/retro voice effects or Daniel's
  previous slow delivery. Do not claim stock local speech has neural-voice quality.
  Do not announce completion during intermediate progress,
  unfinished background tests or unresolved functional validation failures.
  Disclosed near-limit performance findings follow the completion policy above.
  If local speech is unavailable
  or fails, report that briefly rather than claim it played; do not install voice
  tooling or download audio solely for this notification.
