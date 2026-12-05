# TermCity developer guide

TermCity is a **Godot .NET** desktop game with a UI-independent C# gameplay core.
The [README](../README.md) covers installation, controls, rules and player-facing behavior.

## Natural environment artwork

Natural map artwork follows the textured, detailed style of the approved building
packs rather than voxel cubes: grass/earth/water surface materials, connected
tree trunks and foliage, weathered rocks, and continuous hill silhouettes.
Other buildings and the terminal interface are outside this art revision.
Original procedural material artwork is identified as such; it must not be
represented as imported pack artwork.
Ambient woodland retains its existing hashed positions, broad-leaf appearances
and conifer frequency. An independent deterministic hash balances original narrow
spruce, broad fir and open-crowned pine silhouettes within the existing conifer
sites. Spruce and fir have staggered clustered boughs on connected branches;
pine has a higher, open crown. Garden/building trees retain their previous
appearances; no placeable-tree gameplay is added. Detailed and overview foliage
share crown placements and heights, with cached mesh resources across palettes.
Rendering, native picking and captured collision use the same emitted triangles;
scout sight selects the corresponding ambient part descriptors.
The Unity conifer listing is silhouette inspiration only: no pack meshes or
textures are imported or reproduced. Focused `TreeAppearanceTests` and
`OverviewTreeTests` cover distribution, silhouette differences, bounded geometry,
closed surfaces and LODs. Native verification uses the perspective smoke's natural
environment fixture across four rotations and two zooms, plus the existing
large-random/populated perspective performance checks. The fixture also covers
maximum zoom-out, centers each conifer for actual foliage-triangle picking,
and runs before the bank fixtures so unrelated bank failures do not mask it.
The 13 focused tests and Debug build pass. Native variation/picking passed all
12 heading/zoom combinations; close and rotated captures were inspected.
Shared native meshes retain exact render-array vertices, finite normals,
mipmapped materials and zero-upload resource-identity remounts. Validate against
the indexed render arrays, not `GetFaces()`'s snapped intermediate TriangleMesh.
The broader smoke still fails the unchanged natural incline bank gap near
`18.957018,136.68005`, heading 1, pixel `341,45`. Native opt-in overview-LOD
transitions and large-random/populated performance remain for the final
integrated run; these results are not an overall renderer-smoke pass.
Ground and cave turf share the same low-contrast meadow variation at every zoom,
including 0.75x and closer: deterministic, domain-warped world-space noise, with
differently oriented broad/medium fields and subtle hue variation. There is no
zoom-dependent return to the former blade-color/normal stamps or grass-band overlay.
It must not turn into a uniform green sheet or repeat sinusoidal bands, texture
stamps or a visible patch grid. Terrain lighting, shadows and shore materials
remain intact. Nearby grass adds smaller irregular clumps and fine variation,
with shallow surface relief from their analytic height gradients, not embossed
blade marks. Fine noise uses wider, continuous edge transitions and restrained
color/relief contrast, blending definition with the softer meadow underneath.
Nearby clumps are gently elongated and domain-warped into connected irregular
shapes, not separate dots or thin strokes. Their analytic normals include the
warp's Jacobian, and restrained roughness variation follows the same clump field,
keeping lighting coherent and matte without adding glitter or embossed marks.
Only this small-scale detail fades as its projected footprint
becomes too small, compensating for internal supersampling; the approved broad
meadow variation stays visible at every zoom.
The grass map supplies its average palette/roughness with one color-map read;
bounded noise arithmetic supplies the visible variation.
Grass-to-earth, sand and cave-clearing transitions use broad, world-anchored
irregular feathering, preserving completely grass-covered and completely bare
areas. A restrained slope/height tint warms and dries upland turf without
changing flat lowland meadow. Grass-only refinements add no geometry/textures.
Shorelines use shared original granular-mud albedo/roughness and normal maps,
not the cracked/clod earth map. Soil coverage has restrained fine irregularity;
wetness changes color, roughness and normal strength together. Closed bank
faces borrow the same mud map, and sandy coasts use its uncracked grain with
their own palette. Geometry, native resolution and antialiasing are preserved.
The mouth's upper ceiling edge descends toward the entrance, rather than
reshaping the hillside roof; deeper passage geometry and six-lane clearance remain intact.
The entrance rock band has broad irregular relief framed by asymmetrical
projecting shoulders, softened into the side walls, with a continuous mouth
ceiling rather than abrupt downward notches. Shared edge vertices blend the
rock face into gently weathered shoulder surfaces. An uneven high vault and a few
integrated stalactites vary the opening while preserving largest-body clearance.
Its ceiling and floor meet the same physical entrance boundary used by
rendering, picking and collision. The feathered cave clearing uses its own
dark, gently textured damp-mud maps rather than the dry cracked-earth surface.
Cliff, riverbank and road-cut faces remain closed at their supported heights,
but do not emit regular horizontal color bands, recessed strata or artificial turf stripes.

Global hill surfaces and cave-local hills have separate source ownership.
Their seams, reservations and support datums must agree. Visible geometry,
hero support/collision, frontmost picking, feature/actor grounding and road
surroundings must use the same surface. Logical water, buildability, bridge
rules, road centerlines/grades and saved footprints remain authoritative.
Shared cached meshes/materials, chunk residency, configured rendering quality
and existing input/frame budgets are retained. Native rotation/zoom, picking,
movement and real minimap click-to-render checks are required before claiming
the new artwork is verified.

Natural chunks reuse a temporary half-cell height grid, including the normal
halo, rather than evaluating each overlapping height five times. Flat regions
skip hill interpolation only after checking the full kernel/normal footprint;
beach, foundation and cave datums still apply. Road-support cache byte totals
are reference-counted on insertion/eviction and published without taking the
geometry-construction lock, including cells shared by raw and conformed caches.
Camera and object-support terrain misses use up to two worker-local road caches
over an immutable natural surface and simulation snapshot. Initialize shared
lazy map data before starting these workers; keep native uploads/publication on
the main thread and yield object streaming while its supporting ground is pending.
Original environment maps use up to four workers for independent pixel rows;
overlapping leaf/grass stamps remain ordered. These are preparation changes,
not reduced terrain detail, texture resolution, antialiasing or readiness checks.

Road-support remnant contours use Clipper2's non-zero integer polygon union on
the existing cell-local snap grid. Rounded fragments can overlap or acquire
same-direction duplicate edges; reverse-edge set cancellation is not a valid
union and can leave an open boundary. Retain hole partitioning, disjoint
triangulation and the shared render/picking/support facets.
Natural-facet clipping can move shoulder nodes a few float-coordinate ULPs off
an otherwise shared edge. Facet stitching uses the same four-ULP bound as support
queries and retains the shared vertex, including its height; exact collinearity
can leave visible height-discontinuous T-junctions. Native terrain expectations
sample emitted surfaces rather than obsolete flat logical hill elevations.

## Selected building inspection

The right sidebar shows the building name as a terminal-framed heading beneath
CITY when the inspected cell belongs to a building, including non-anchor cells
of multi-cell plots. Its label/value table begins with Type, using the existing
zone/service display names, and reuses CITY's single-white grid and alternating
black rows. `BuildingReport` supplies the concise colored status, actual
location/footprint, funded upkeep and applicable staffing, workload and capacity.
Building key cells use CITY's measured column boundary, including after resizing;
building values wrap within the remaining column.
Descriptions remain in the full Building Status report, not this compact table.
Garrisons show their defender roster as capacity; unfinished homes retain pending
capacity rather than active output. Building Status tables use short conditions
such as `No fuel`, `Fuel pending` and `Unfunded`, retaining severity colors,
arrival/slow-response distinctions and capacity percentages. Staffing is the
maximum residents served at full funding, not an employee count; workload is a
percentage without explanatory prose. Other inspector text retains detailed
conditions and journey information through `CellInspector.Status`'s default mode.
Values wrap rather than truncate, with the existing sidebar scroll exposing
longer details without reducing the minimap's unselected size.
Let the ScrollContainer size its content within the scrollbar gutter; forcing
the outer panel width mismeasures wrapped rows and can hide the final row.
Selecting empty ground or an actor clears this section; the
bottom-left footer remains coordinates and terrain only. The interface smoke
checks shared grid styling, wrapping, color, placement and scroll accessibility
at 960/640 widths and all font scales.

## Scout-driven normal-play settlements

Fresh normal/New City defaults seed world caves, disable automatic road
generation and require the player to place utilities. `GenerateRoads` keeps its
legacy true default in serialized configurations; `ManualStarterUtilities`
and `CaveScouting` keep false defaults. Interactive defaults change only the
fresh-normal boundary, not loaded cities, restarts or geographic/diagnostic
fixtures. Manually built roads retain their optional speed bonuses.

On scouting-enabled maps, scouts plan upcoming survey routes while moving.
After a scout reports and a cave raid is due, attackers emerge in batches
and immediately rush the walls at their own speeds. Near the walls, raiders
look for open frontage before joining a lane claimed by a closer attacker.
Raid routes and movement check body clearance against visible trees and rocks,
including between waypoints, so raiders plan around them before contact.
Raiders blocked at a shared waypoint can detour around each other. A blocked
cave exit still delays emergence. In-progress raids saved under the old rules
can finish their existing rally; new raids never create one.

World caves are seeded independently of enclosure placement. The initial
small/medium/large density guides are one, two-to-three and four-or-more caves,
subject to suitable sites and measured reachability. Founding respects cave
exclusion/reservation rather than creating an entrance beside the new wall.
Scout missions persist cave/actor identity, exploration/return progress,
discovery/report state, preparation and replacement timing. Only a physical
return reports a discovery; killing the scout delays reporting. Knowledge is
permanent once reported. A global raid allocation prevents cave count from
multiplying enemy budgets. New scouting cities may introduce Orcs and armored
goblins at the first reported 100-person raid; legacy Orc progression stays250.
Only scouts receive the 1.5x goblin movement multiplier. Structure sight is
40 map cells with physical occlusion, not a change to combat ranges or global
knowledge. Exploration uses bounded settlement-unaware coverage frontiers
rather than a straight-biased DFS that repeatedly fills local holes.
The sidebar's Cave Activity section distinguishes pending launch/replacement
from searching and physical return using live scout actors, not unreported
missions alone. Reported-but-below-100, preparation and initial pending-route
states retain their priority. After the first raid, an expired countdown with
no unfinished assault shows `Raid pending`, not `Raid N in 0:00`; it does not
guess which launch gate is waiting. The legacy non-scouting wave labels are
unchanged. The countdown bar stays hidden until the first raid rather than
implying exploration progress. Validate these labels and shared terminal
tooltips at both 960- and 640-pixel window widths with the scouting smoke.
The native fixture also captures wall collision before the renderer's first
map sync, waits for resize layout before recentering, and dismisses the actual
milestone announcement before advancing preparation. Its existing posed
armor review uses clear ground outside cave reservations, centers elevated
climbing poses through perspective panning, and checks that every posed part
is inside the rendered panel. Goblin picking uses the exact emitted part
transforms, preserving local-axis scale order rather than rebuilding boxes.

Fresh cave descriptors use `GeometryVersion=2`: immutable cached world triangles
form an original hollow rock entrance and its reserved hillside. Versions0/1
retain their former reservations and legacy box/rock-shell geometry. Current
stone maps are original material artwork shared with ordinary rocks, not
RockTrim maps or an imported cave model. Core body and segment queries, renderer
triangles, frontmost natural picking and hero collision share the geometry;
the mouth is not a painted opening. Shoulder-side rock blends into the hillside
without sharp folds along the join; curved shared jambs and a gently eased rear
slope remain part of the same collision mesh. The open vault has asymmetric
physical stalactites. The verified building archive contains no
authored cave/rock mesh modules.

Only approved `StandardHousePilot` residences participate in normal automatic
infill, zoned growth and redevelopment. Construction and placement previews use
the shared pack meshes/materials in every comparison mode; no procedural house
is used as a fallback for an approved home. Existing saved homes are retained.
The normal founding transaction purchases the hall and fortifications only;
the well and woodlot remain ordinary player purchases. Actual starter/door/
repair/step access and the complete future-home fit proof remain authoritative.

New founding layouts use persisted `SpacedFoundingTowers` and the shared
corner/gate-aware tower candidates. Legacy missing flags reconstruct their
original layout. Cave threats feed distinct archer firing-post assignments;
active attacks take precedence over known cave staging. Directer raid movement
still preserves physical separation and species-specific attack stand-off.
Scout presentation follows mission waypoints without inventing combat poses.

The normal footer uses `CellInspector.Location`: coordinates plus terrain,
without growth advice, selection dimensions, petitions or appended notices.
Critical placement/errors remain in the existing framed map notice, including
before a founder exists. Pause is indicated in the header only. First-corner
Escape resets enclosure anchoring; a second Escape or explicit Cancel exits.
Hero mode draws enemy-only health bars at visible interpolated head positions,
rejecting behind-camera and occluded anchors while retaining the hero's own HUD.

## Human-scale well

Town Wells retain their original public-space footprints, water capacity and
costs. Their structure uses a fitted world-space scale of one rather than the
five-times architectural scale: the rim is 0.8 units high and the roof is about
2.6 units high, compared with the founder's 1.35-unit height. Low grass and
small flower beds occupy the sides of full-size plots; the front approach and
trough remain clear. Legacy small plots still fit the structure to their bounds
and omit the flower beds. Entrance metadata, picking and worker collision use
the same fitted placement. The civic artwork smoke checks the roof height and
body-clear service approach in the actual emitted model.

## Founder hall steps and shoreline movement

`HallEntranceLayout` shares the actual hall dimensions, fitted scale, rotation
and terrain datum between founding, stone-step rendering, rally positions and
placement clearance. The preferred front is the authored +X doorway, not the
hall's solid +Z side wall. Two 0.72-world-unit treads descend from the floor;
the courtyard paving leaves their approach open instead of burying the steps.
Manual placement and organic development retain the same cached reservation.

Hero walking/sprinting are 3.2/5.2 units per second; roll, climb and combat
timings are unchanged. Bank-adjacent water cells permit hero-only wading at 55%
walking speed without sprint/roll. Interior water starts a persisted, nonlethal
rescue to a supported, body-clear last safe bank, with explicit warnings while
waiting. This does not introduce physical water depth or resident swimming.
Walking presentation remains authoritative during wading/rescue and does not
predict across a water contact. Collision preparation follows the pending safe
bank; incapacitated recovery retains priority.

Hero artwork prism faces use clockwise front-face winding with outward normals
for front/back caps and edges;
back-face culling and depth tests remain enabled. Command selection outlines,
tints and weapon-range guides are suppressed in first person, including
camera-only transitions, without rebuilding the city or siege geometry.

Initial validation: 80 focused controller/recovery/presentation/access tests,
warning-free Debug build, full native hero smoke and the 38-building civic
gallery pass. Native hero acknowledgement p95/worst is 21.48/106.87ms against
100/250ms budgets. Four hall rotations, three zooms, actual step/roof support,
worker-driven entry/exit, saves, selection suppression and narrow-window hero
checks pass. Shield look samples show intact surfaces through repeated yaw
changes; this is not a guarantee against every possible lighting artifact.
The well access smoke seats feet on actual collision ground, not an arbitrary
height beneath the relief surface.

Ground/road/bank collision now retains its own immutable indexed packet rather
than rebuilding with wall/bridge/feature updates. The key compares actual road
paths and widths, not replacement Network object identity; map, terrain,
bounds, rendering treatment and building occupancy remain dependencies.
Occupancy is necessary for supported thin-remnant road cut grading. Completed
house collision contexts do not inherit unrelated ground-resource identity.
Native retained-versus-rebuilt support/movement/geometry checks and old-packet
independence pass, preserving the original box-first query ordering.

The unchanged populated Standard Housing smoke passes after this retention
fix: acknowledgement p95/worst 70.79/228.65ms versus 100/250ms, rendered response
p95 92.71ms versus 100ms, frame/look p95 29.85/28.08ms versus 33.3ms.
Response and worst acknowledgement are near limit; no budgets were weakened
and no further incremental tuning was pursued. Capture-thread allocation fell
from 1.553GB to 535MB in the measured workload, with 17 captures, 15 static
updates, two ground rebuilds and zero completed-house rebuilds. Wall-only
capture ground preparation fell from roughly 70ms to 1ms. The 27 focused
collision/bridge/presentation tests and warning-free Debug build pass.

The normal footer is terrain-only; rich cell inspection and petitions remain
available to reports rather than being appended to the footer. Important
action/placement warnings use the existing framed notice surface. Explicit
input-debug mode and save dialogs retain their diagnostic/path displays.

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore --filter 'FullyQualifiedName~HeroRecoveryTests|FullyQualifiedName~HeroMovementTests|FullyQualifiedName~HeroLadderTests|FullyQualifiedName~HeroPrototypeTests|FullyQualifiedName~HeroBridgeRouteTests|FullyQualifiedName~HeroPresentationTests|FullyQualifiedName~HeroWaterTests|FullyQualifiedName~BuildingEntranceTests'
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --hero-smoke-test --capture /tmp/termcity-hero.png
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --civic-art-smoke-test --seed 42 --capture /tmp/termcity-civic.png
```

## Compact founding and housing pressure

Full-size founding uses a cached joint proof of two complete 10x10 Stone Home
plots with actual entrance, gate, hall-step and repair access. The proof does
not mutate zoning, construction, population, treasury or RNG state. Starter
selection uses the same entrance test; a well doorway may not point into the
hall merely because another side of its footprint has access. The 64-cell
enclosure and 68-cell map-side admission thresholds are removed. Suitable
40x40/48x48 layouts pass all four gate orientations; a 24x80 case confirms
there is no replacement 40-cell hard minimum. A cramped layout fails atomically.

The focused founding/access/cache suite passes 51 tests without warnings.
Six 84-day pressure traces distinguish completed capacity from construction:

| Enclosure | Seed | Residents | Completed homes | Total spare | Usable spare | Pending homes |
| --- | --- | --- | --- | --- | --- | --- |
| 40x40 | 1 | 34 | 4 | 2 | 0 | 0 |
| 40x40 | 42 | 33 | 4 | 4 | 0 | 0 |
| 48x48 | 1 | 48 | 6 | 8 | 0 | 0 |
| 48x48 | 42 | 58 | 7 | 6 | 0 | 0 |
| 64x64 | 1 | 104 | 12 | 5 | 0 | 3 |
| 64x64 | 42 | 100 | 13 | 18 | 0 | 4 |

Usable spare requires room for a family in an eligible operating home; fragmented
one/two-person gaps are not family vacancies. Pending sites are unblocked in
these samples. Transient construction alongside spare rooms is not evidence
of sustained overcommissioning: the traces refill completed vacancies before
later commissioning. Capacities, family admissions and automatic quotas remain
unchanged; no population is added for larger plots or unfinished sites.

## Contextual entrances

First-person E targets actual hall doors, approved Stone Home doors and gates
using aim, reach and occlusion, with a compact `TerminalFrame` prompt. Sparse
per-owner/per-entrance overrides and gate state survive saves and independent
worker snapshots. Missing fields preserve the existing open hall leaves,
closed imported home leaf and unmanaged legacy civilian gate passage.
Explicitly managed gates use matching leaf geometry and physical navigation
without removing their structural enclosure.

Leaf poses commit immediately, not through a temporal swing animation. Body
obstruction and resident-access checks explain refused changes. Changed doors
invalidate their own building/house collision entries; gate leaves update
separately from retained static terrain instead of calling whole-cache `Touch`.
The actual siege route passes through opened managed gates without attacking
their leaves; snapshot and saved-route formats remain consistent.

Broader hills exposed a seed-42 stalemate: terrain screened a goblin's torso
from the nearby tower while continuous repairs prevented a breach. Tower
targeting keeps the original torso aim first, then tries an actual upper-body
point only when needed. Both paths retain terrain, wall and allied-body
occlusion; fully screened targets remain blocked. No counts, damage or firing
intervals change. The original starter completion tests pass at 51.4/25.7/8.6
seconds for Slow/Medium/Fast; seed-1 Medium remains 30.4 seconds.

The restrained world lighting uses ambient energy 0.34/0.62 and directional
energy 1.0/0.8 for lit/unlit treatments. Hero sky and cloud haze share the
muted gray-blue color; imported materials and terminal UI are untouched.

## Imported hero bow

The approved default is the CC0 Quaternius `Bow_Wooden2` with CURRENT
first-person framing. Original OBJ/MTL/license bytes and source-derived
grip/string anchors are retained in the bow-trial asset directory; provenance
records their hashes. The body bow rotates both basis and translation around
the chest pivot, preserving fixed arm lengths at full draw and extreme pitch.
Cached authored string halves move through transforms rather than per-frame
mesh reconstruction. Projectile timing, damage and flight geometry are unchanged.

Mesh compression is disabled for this small bow because quantization moved
the authored midpoint across its string-split plane. The MTL importer reports
three ambient-material/PBR warnings; the original material palette is retained.
This does not change house texture compression, scene resolution or antialiasing.
The isolated trial retains separate saves and rejects incompatible `--load`.
Roomier framing remains a native diagnostic comparison, not the default.

Native full draw at -1.45/0/+1.45 pitch, bones, string/hand endpoints, forward
arrow tip, shared resources, four picking rotations, three zooms, narrow HUD
and flagless default ranged/save/load checks pass.

## Original natural cave artwork

Version-one world caves use an original asymmetric faceted outcrop with unequal
shoulders and a broken, offset ridge. Two shared-vertex subdivision passes round
the exterior into a denser weathered surface, with smooth exterior normals.
Passage and ground vertices stay fixed so refinement cannot narrow the mouth.
The detailed physical mesh retains per-cell triangle columns for body queries.
The material is independent of the building
asset pack: three shared 256x256 original albedo, normal and roughness maps use
broad low-contrast gray patches, full mip chains and standard PBR lighting.
There are no masonry bands, atlas crops, fine flecks or imported cave materials.
Meshes and textures are shared; scene nodes still reset with their owning world.
Rendering, picking, projectile impacts and body queries retain the same actual
open-mouth triangle shell. Version-zero saved box geometry is unchanged.

The revised artwork has not yet passed native review. `--cave-smoke-test`
checks original material maps, all rendered triangle coordinates, twelve camera
views, six largest-troll lanes, founder traversal and world-replacement cleanup.
Run it with a graphical capture before claiming clearance or visual approval.

## Legacy cave assaults and baseline validation

Non-scouting cave configurations plan and validate a known cave before committing costs
or feature clearing. Shared original block-built outcrop geometry supplies
rendering, frontmost picking, missile occlusion and physical collision, with a
real open mouth and a reserved approach. The cave appears on the minimap and
hero chart before the permanent 100-person attack milestone. Temporary
`SettlementState` validation layouts never create caves. Serialized defaults
remain legacy-compatible; only the normal fresh-game boundary enables caves.

The exact roster retains existing species, tiers, warnings, IDs and stats.
Queued plus active attackers respect the 120 cap. Finite groups release from
the same physical cave; blocked exits defer explicitly without relocating or
discarding members. The queue is unfinished combat for next-assault and repair
staging purposes. Save/load, snapshots, undo, pause and speed preserve release
progress. Requested-count debug waves remain instant and atomic.

The final focused core run passes 24 cases, including 20 cave cases and four
unchanged legacy starter-duration checks. Fresh-normal founder and joint
two-full-home founding proofs pass for seeds 42/1/7. The related regression
run passes 372/374. The two Chicago scenario population/rank failures reproduce
identically on untouched HEAD `839adfdf93adfd69816ed0b03fd8dbe9afdf93fc`:
seed 5 starts with 9,984 souls rather than the tests' expected City population.
They are pre-existing, out of scope and not claimed fixed; their assertions
and the scenario population formulas are unchanged.

Matched-count measurements at 24/40/56/72/120 across seeds 42/1/7 release in
16.0-19.7 simulation seconds. First assaults take 54.2-56.0 seconds from caves
versus 25.7-40.4 seconds from legacy origins, with no breaches and full recovery.
Higher-tier damage changes materially: seed 1/count 40 incoming damage rises
3,718 to 7,941 and the 20-second recovery deficit rises 76 to 1,613; seed
42/count 120 damage falls 7,661 to 2,762 and recovery deficit falls 6,071 to zero.
Higher-tier fixtures have one breach in both modes and no defender losses.
These measurements do not certify equal difficulty; no hidden stat rebalance
or weaker benchmark was used to force equivalence.
The user chose to retain original counts and stats for this version and flag
the terrain-dependent damage/recovery variation for playtesting.

`--cave-smoke-test` uses an isolated Debug fixture. Native validation must cover
four rotations, three zooms, whole-model picking, the open mouth and solid
pillars, visible emergence, early markers and existing performance budgets.

Final clean cave validation passes all 12 actual on-screen views, six lanes
with the largest 11-foot stone-troll body, worker-driven founder entry/exit and
pillar blocking, both early markers, reservation preview/commit rejection,
normal immigration to 102 residents, exact 24-goblin roster and a measured
16.0-second release. Detached disk-save replay preserves releases and actor
positions. HUD captures wait for normal deferred wrapping/layout; restoring
the founder also restores a collision packet at the original position, avoiding
a stale diagnostic-only blocked-geometry notice.

Large random seed 42 passes at 861.6ms cold, 135.8ms minimap click-to-render,
21.2ms frame p90 and 479 final nodes. The unchanged Standard Housing control
passes at acknowledgement p95/worst 71.29/224.06ms, frame p95 32.88/33.3ms
and response p95 99.92/100ms. These last two metrics are near limit.
Loaded ranged-city bounds refreshes are validated separately from these
small/standard fixtures.

Completed-house packets now contain the full roof, overhang, current door,
foundation and entrance geometry under stable local bounds, independent of
the current hero capture window. Local ground samples cover the entire
foundation. Bounded composition shares their indexes while preserving the
caller's prepared bounds, existing public query behavior, box-first ordering
and old-packet independence. Window shifts retain unchanged overlapping houses;
door/rotation/type/yard/terrain/road changes still invalidate the relevant data.
The native shift checks retain five Standard Housing and ten loaded-city
houses with zero overlap rebuilds, matching cold rebuilt geometry.
The focused collision/bridge/presentation suite passes 28 cases.
Ground/road/bank packets are also retained per prepared chunk across overlapping
windows. Native checks preserve 57 overlapping chunk-index identities while
matching the original clipped monolithic geometry, cold rebuilds and public
outside-window query behavior. Bounds remain a query/preparation constraint,
not a reason to discard unchanged interior chunk geometry.
Wall packets reuse existing geometry snapshots/comparisons; wall-only changes
retain ground and unchanged procedural/yard indexes. Static composition falls
from roughly 49-56ms to 1-3ms without changing collider geometry or query order.

The retained-cache matched runs pass: loaded cave acknowledgement p95/worst
26.34/226.90ms, frame 22.94ms and rendered response 48.44ms; matched no-cave
27.05/228.90ms, frame 22.56ms and response 47.82ms. The original large-map
legacy ranged fixture passes at 55.80/170.11ms acknowledgement, 31.24ms frame
and 81.59ms response. A final Standard Housing reference run passes at
44.16/183.10ms acknowledgement, 30.69ms frame and 78.82ms response, including
independent cold ground/wall rebuild comparisons. The loaded worst
acknowledgements remain near the unchanged 250ms limit.

Rig reuse classifies camera-plane/behind-camera points before screen projection;
native plane, behind and finite forward probes pass without Godot projection
errors. The separate default-size 320x320 ranged fixture exposed service route
fields being discarded on every incomplete-footbridge progress day, even
though traversal changes only at completion. Moving travel invalidation into
the completion branch retains progress rendering and physical plank collision;
completion still opens the crossing and refreshes routes/topology/path costs.

The 93 focused collision/service/bridge tests pass, including retained
incomplete-stage route identity, forced-fresh completed-stage service results,
continued rejection of unfinished crossings and prior-snapshot independence.
Measured nested service analysis falls from 89-94ms to roughly 0.1ms with zero
route misses in the affected worker samples. The final unchanged default-size ranged run passes acknowledgement p95/worst
at 34.57/164.63ms and rendered response at 57.48ms. Frame p95 is 33.55ms against
33.3ms, a 0.25ms near-limit overrun; look p95 passes at 32.69ms. This is not a
fully green frame budget. No benchmark was weakened and no additional
incremental tuning was pursued for this small overrun.

Final integration validation: 150 focused regressions pass with zero failures
or skips; the latest Debug build has zero warnings/errors. Hero, clean cave,
Standard Housing and large-map interaction smokes pass without Godot engine
warnings/errors. The zero-argument `GameMap.InvalidateTravel` API is preserved
for existing native reflection helpers; profiling uses a separately named
private helper instead of changing that API.

| Final workload | Ack p95 / worst (ms) | Frame p95 (ms) | Response p95 (ms) |
| --- | --- | --- | --- |
| Standard Housing | 36.45 / 143.19 | 28.00 | 60.02 |
| Loaded cave | 27.15 / 223.01 | 22.53 | 48.17 |
| Matched no-cave | 27.20 / 227.16 | 22.61 | 53.93 |
| Large legacy ranged | 58.63 / 173.29 | 31.85 | 82.75 |
| Default-size legacy ranged | 34.57 / 164.63 | 33.55 | 57.48 |

Budgets remain 100/250ms acknowledgement, 33.3ms frame/look p95 and 100ms
rendered response. Loaded worst acknowledgement remains near limit. Final
large random-map validation passes at 870.0ms cold, 130.1ms actual minimap
click-to-render and 23.8ms frame p90; selection/preview actions do not rebuild
the existing city. The only final performance failure is the default-size
0.25ms frame-p95 overrun reported above.

## Sustained hero walking: camera hitch correction

The reported whole-camera hitch was reproduced on clear, flat ground with
both the existing Cottage and the Quaternius house. It was not surface
z-fighting or an imported mesh moving. The previous asset sample exercised
mouse look, not sustained walking, so its frame p95 did not establish smooth
translation.

Two shared-path costs were measured:

- A construction update rebuilt the entire bounded collision neighborhood on
  the main thread: about 33ms terrain preparation, 12ms parts and 34ms indexing,
  including over 5000 mostly unchanged boxes.
- The camera read worker-published positions directly. Delayed/batched updates
  held the camera still, then jumped it forward; acceptable frame p95 did not
  prevent this.

`HeroCollisionWorld` can now share immutable static geometry and its spatial
index leaves with a new dynamic packet. Query ordering within each cell,
oriented boxes, support/ground queries, penetration resolution, projectile
impacts and occlusion remain equivalent to a fully rebuilt packet. New packets
never mutate previously published packets. The renderer retains terrain,
natural features, walls, bridges and road layout under an exact static key;
terrain/roads/features/wall damage/bridge geometry/bounds still invalidate it.
Registered buildings/yards are emitted and indexed separately, so construction
does not rebuild unrelated static geometry. Walking-time collision preparation
fell to roughly 8-13ms in the matched fixtures.

`GameSession.HeroPresentationPosition` replays queued walking input through the
same immutable collision packet for the first-person view only. It includes
the fixed-step remainder and bounded current-frame time, with a 200ms horizon.
It does not advance game state, move the authoritative hero or predict combat.
Pause, climbing, airborne/action states and nearby actor contact use the
authoritative pose. Camera and held view arms/weapons share the presented
walking origin; committed weapon endpoints, damage, ranged trajectories and
collision authority remain unchanged. Mouse-look yaw remains immediate.

The native `--hero-walking-smoke-test` now holds real A/D input for 600 frames,
sampling 405 steady walking frames across repeated reversals and the first
construction update. `--quaternius-house-mode Current` provides the same clear
playground route without importing the new house; default Merged uses it.
The test asserts actual travel, at most one held camera sample, maximum
camera step <0.15 world units, frame p95 <33.3ms and exact held-weapon/shoulder
alignment. These checks fail on the original camera path.

| Native sustained walking metric | Before | Final Current | Final Merged |
| --- | ---: | ---: | ---: |
| Held camera frames / 405 | 10-20 | 0 / 0 | 0 / 0 |
| Largest camera step | 0.333-0.500 | 0.0762-0.0766 | 0.1199-0.1235 |
| Frame p95 | 19.6-19.8ms | 19.93-20.53ms | 19.34-21.06ms |
| Worst sampled frame | 105.7-109.6ms | 40.61-42.32ms | 46.59-52.41ms |
| Walking-time collision rebuild worst | 71.7-77.7ms | 9.89-10.06ms | 12.08-13.24ms |

Worker pose batches still occur; they are not erased from simulation or hidden
by changing its clock. The bounded view replay bridges normal delivery delays.
Required construction geometry changes still produce one static rebuild in
this workload, and occasional 40-52ms frames remain; no claim of zero stalls in
every scenario is made. The diagnostic's over-nominal-step counter is a
frame-phase/submission statistic, not the held-frame or maximum-step assertion.
No building artwork, textures, native resolution, supersampling, MSAA, simulation
speed, combat timings or performance budgets were reduced.

Validation: clean Debug build; 83 focused collision, presentation, combat,
bridge, ranged, Chart and option tests; four paired native walking runs; full
native hero/paused-look/committed-sword loop; ranged/save-load; ladder/top
descent/roof traversal; civic/hall/Chart/gallery; imported-house picking,
projectile/door/roof/rotation/zoom/minimap checks all pass. Final large-map RTS
passes at 1023.4ms cold, 24.1ms frame p90 and 176.0ms minimap. Populated
100-resident/24-attacker hero frame/look p95 is 30.65/30.62ms versus 33.3ms
(near limit), acknowledgement p95/worst 37.23/151.58ms versus 100/250ms and
rendered response 62.66ms versus 100ms. Passing captured runs are clean.
The previously documented regional cold-start and forced-shutdown findings
are not claimed fixed.

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore --filter 'FullyQualifiedName~HeroPresentationTests|FullyQualifiedName~HeroCollisionTests|FullyQualifiedName~HeroBridgeRouteTests|FullyQualifiedName~HeroCombatTests|FullyQualifiedName~HeroRangedTests|FullyQualifiedName~HeroChartTests|FullyQualifiedName~QuaterniusHouseTrialTests'
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --hero-walking-smoke-test --quaternius-house-mode Current --seed 42
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --hero-walking-smoke-test --quaternius-house-mode Merged --seed 42
```

Logs use `/tmp/termcity-walk-before-*`, `termcity-walk-final-*` and
`termcity-walk-*-regression.log`. Verbose runs include
`TERMCITY_HERO_COLLISION_BUILD` phase timings.

## Reference house trial (opt-in, Debug only)

The user-approved asset trial now assembles three household-scale houses using
the free CC0 Standard edition of Quaternius's Medieval Village MegaKit, its
authored roofs/gables/dormer and original PBR maps. Small architectural
penetration/closure/support meshes retain the pack's materials. It is not a normal-building
replacement or a production performance rollout. No Pro/Source-tier assets or
custom wear shaders are included. The selected original glTF files, buffers,
textures, license and download/archive provenance are in
`godot/Assets/quaternius/medieval-village-trial`.

```bash
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
# Required on a fresh checkout before running imported assets:
godot --headless --editor --path godot --import --quit
godot --resolution 1440x900 --path godot -- --quaternius-house-trial --seed 42
```

The trial opens directly in first person facing the timber hall-house. Mouse looks,
WASD moves, Space jumps and F4 returns to command view. The isolated playground
retains the normal playground's terrain, accessible hall, practice platforms,
founder and Scout's Field Chart. Only this disposable fixture replaces the
practice Cottage with three logical Cottage owners: `(32,32)` on 15x15,
`(27,50)` on 11x11 and `(38,48)` on 11x11. Larger, separated plots preserve
human-scale doorways and roof overhangs without covering roads, water or practice
obstacles. Normal cities, the ordinary playground and existing saves are not
migrated or changed. The initial enemy is removed and the normal valid
wave countdown is refreshed near expiry only in this trial, keeping inspection
quiet without changing ordinary combat. Saves use
`user://quaternius-house-trial/quicksave.json`, not normal/hero playground saves.
CLI `--load` is intentionally rejected for this first trial.

The normal source/build/native slot must be coordinated first. Never rebuild
under a live inspection preview without the user's permission. The trial does
not force a maximized window; the 1440x900 test size preserves the validated
native 1030x813 panel, 2060x1626 scene and 8x MSAA. Existing user typography and
other display preferences remain in effect.

### Rendering and gameplay integration

The current hall-house, stone/thatch house and deep merchant house total
232 component placements / 36,949 triangles and twenty-seven shared material
instances. Existing licensed modules form their walls, windows, doors and
floors; authored pack geometry provides the roofs, gables, dormer and wooden
awnings. Runtime edits preserve attributes while cutting architectural flue
and vent openings; small closure/support and shop-counter meshes use pack PBR maps.
Both renderer comparison modes use identical actual geometry:

- `Merged` (default): prepare material-grouped meshes once and publish them
  through the existing spatial MultiMesh pools.
- `Modules`: retain the imported modular node hierarchy with shared material
  overrides, for comparison using `--quaternius-house-mode Modules`.

Imported source geometry, UVs, tangents, materials and interior faces are retained.
Only the selected assets/dependencies are included; there is no hidden
alternate building. Per-asset import metadata enables real mipmaps and disables
generated LODs in both modes so their source-detail level matches. Project
texture imports use BC1 for color/mask maps, BC5 for normals and BC3 for the
vine's alpha map, preserving source dimensions and full mip chains. Imported
PBR materials use anisotropic linear/mipmapped sampling; existing TermCity
palette filters remain nearest/mipmapped and are not modified.

The renderer's custom-material pool binding preserves imported material and
mesh identity on a no-upload scene-node remount. Full imported triangles feed
frontmost picking/highlights, roof support, projectile/occlusion queries and
the independent immutable Numerics worker collision packet. The enclosing
AABB is inspector/broad-phase metadata only, never a solid-box collider or
nearby-picking fallback. The actual closed door blocks movement. The hall and
ordinary construction/preview paths remain unchanged; this is one preplaced
trial house, not a new construction-catalog building or a legacy-save migration.

### Initial validation and measured tradeoffs (before texture compression)

Clean Debug build; 70 focused trial/options, Chart, access, hall, collision and
Timber artwork tests pass. Four fresh-process native Merged/Modules/Modules/
Merged samples at identical 1440x900 quality pass door movement, actual-triangle
projectile/occlusion impacts, usable roof contact, four building/camera
rotations, three zooms, full-model picking, material/resource remount identity,
actual authoritative hero input/look and real minimap out/back interaction.
Returning preserves the prepared imported-asset identity.

| Metric | Merged | Modules |
| --- | ---: | ---: |
| Total retained render nodes | 180 | 197 |
| Captured RTS destination draw calls | 256 | 330 |
| Hero frame p95 | 18.06-18.16ms | 18.76-19.70ms |
| Hero look p95 | 18.13-18.36ms | 18.74-19.69ms |
| Input acknowledgement p95 | 18.37-26.18ms | 18.15-18.35ms |
| Worst input acknowledgement | 99.72-117.11ms | 93.70-97.35ms |
| Worst picking | 9.63-9.84ms | 9.40-9.80ms |
| Real minimap outbound | 54.8-59.2ms | 53.6-57.1ms |
| Real minimap return | 50.3-51.1ms | 50.3-51.5ms |
| Estimated mesh storage | 0.421MB | 0.294MB |
| Driver-reported video memory, entire scene | 429.79MB | 429.66MB |

These are small, single-house samples, not proof of an FPS improvement,
whole-village scalability or cold-game-entry performance. Earlier exploratory
samples varied more. Primitive-submission counters differ between retained
MultiMesh slots and imported nodes; they are not a canonical-geometry reduction.

The initial limitation was texture cost: sixteen source textures (mostly
2048x2048) have a conservative uncompressed/mipmapped estimate of 321.3MiB.
This was visible in cache accounting: the trial's pinned
estimate exceeded the normal 128MiB GPU-cache target by about 195MiB. The
estimate is not a measured per-house driver allocation. No budget or quality
setting was weakened to hide it. Instrumented asset loading/preparation alone
took 1443.7-1544.4ms; that is not total cold-game startup, and this trial does
not certify the normal 1500ms cold-scene budget. Do not adopt it widely without
a separate texture/residency and matched populated-map assessment.

The normal, no-trial native civic/hall/Chart/gallery regression also passes
with no errors, warnings or shutdown leak diagnostics. Final captured asset
runs are clean. The final no-trial large-map regression also passes: cold
1046.4ms, frame p90 20.3ms and minimap 161.0ms. The normal populated
100-resident/24-attacker hero regression passes with frame/look p95
29.94/29.90ms against 33.3ms and acknowledgement p95/worst 40.11/196.84ms
against 100/250ms. Automatic first-person entry also reached its READY marker
headlessly. A forced-quit headless normal-playground control reported one
ObjectDB leak; the final equivalent trial run was clean. Neither this nor the
clean captured runs establish a fix for the previously documented shutdown
leaks or the unrelated settlement construction-sample assertion.

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore --filter 'FullyQualifiedName~QuaterniusHouseTrialTests|FullyQualifiedName~HeroChartTests|FullyQualifiedName~HeroCollisionTests|FullyQualifiedName~BuildingEntranceTests|FullyQualifiedName~HallArtworkTests|FullyQualifiedName~BuildingMeshOptionsTests|FullyQualifiedName~TimberHomeArtworkTests'
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --quaternius-house-smoke-test --seed 42 --capture /tmp/quaternius.png
# Same geometry/quality using imported module nodes:
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --quaternius-house-smoke-test --quaternius-house-mode Modules --seed 42 --capture /tmp/quaternius-modules.png
```

Logs use `/tmp/termcity-quaternius-final-{Merged1,Modules1,Modules2,Merged2}.log`.
Captures have `.hero.png` and `.rts.png` suffixes. Initial focus-dependent native
repeats were blocked by macOS focus, then completed after the user explicitly
made foreground testing available; the focus check was not bypassed or relaxed.

### Initial texture-memory pass (original 16-texture subset)

The one-house trial now uses GPU block compression rather than uncompressed
imports. All sixteen original PNGs, twelve glTF modules and buffers remain
unmodified. Fifteen maps remain 2048x2048 and the vine remains 512x512;
full mip chains, anisotropic sampling, native resolution, supersampling and
8x MSAA are unchanged. Compression is lossy, not pixel-identical.

Unique imported-texture accounting now uses `Image.GetDataSize()`, including
mips and actual formats, rather than the historical 321.3MiB RGBA upper bound.
This measures image payload, not total process or universal driver allocation.
The matched Merged native scene independently reports the same byte reduction:

| Metric | Uncompressed | Compressed |
| --- | ---: | ---: |
| Unique texture payload | 264,241,135 bytes (252.00MiB) | 56,273,872 bytes (53.67MiB) |
| Entire-scene driver texture memory | 421,160,592 bytes | 213,193,329 bytes |
| Entire-scene driver video memory | 429,791,338 bytes | 221,824,075 bytes |

The reduction is 207,967,263 bytes, about 78.7% of imported texture payload.
There were already sixteen shared unique textures; this is compression, not
deduplication. The unchanged 128MiB destination GPU-cache target now has zero
overage. Asset loading/preparation measured 64-101ms in compressed samples
versus 1496.9ms in the instrumented uncompressed baseline. These are preparation
samples, not whole-game cold-start measurements or a guaranteed startup ratio.
No FPS improvement or whole-village scalability is claimed.

The native asset smoke checks both Merged and Modules modes, including
rotation, zoom, full-model picking, collision/roof/projectile behavior,
resource reuse and real minimap return. It also checks actual GPU formats,
dimensions and mipmaps, and compares decompressed samples against original PNG
bytes in the Debug checkout. Coprime stride-17 sampling measured RGB RMSE at
most 4.28/255 (limit 6), normal angular error p95 at most 3 degrees (limit 5),
and zero sampled vine alpha-silhouette changes (limit 0.1%). Hero and RTS
captures were inspected; wood grain, roof tiles, masonry and silhouettes remain
readable. Both final asset runs are clean, with 180/197 nodes and identical
5262-triangle geometry.

The Debug build and 83 focused camera/collision/combat/Chart/trial tests pass.
Three sustained-walking runs (Current, Merged, Merged) retain zero held camera
frames; imported max camera step is 0.102-0.103 against the unchanged 0.15 limit,
with frame p95 20.67-20.80ms. Occasional 47ms construction frames remain; this
does not claim every frame is below 33.3ms. Normal civic/hall/Chart/material
checks pass. The no-trial large-map pass records cold 1024.8ms, frame p90
21.9ms and real minimap 183.8ms. The populated 100-resident/24-attacker pass
records frame/look p95 29.93/29.89ms against 33.3ms (near the limit), with
acknowledgement p95/worst 38.76/151.74ms against 100/250ms.

Evidence: `/tmp/termcity-texture-baseline.log`,
`/tmp/termcity-texture-final-{Merged,Modules}.log`,
`/tmp/termcity-texture-walk-{Current,Merged1,Merged2}.log` and
`/tmp/termcity-texture-normal-{civic,large,hero}.log`.

### Initial three-layout trial (superseded layouts)

The first variety iteration included the original cottage at `(41,32)`, a
longhouse southwest at `(28,44)` and an open-courtyard pair south at `(38,48)`.
All are reachable on foot from the initial hero position; F4 returns to command
view for minimap navigation. The new plots reserve 9x9 and 11x11 cells so
rotations preserve human-scale doors and courtyard clearance instead of
squeezing buildings into narrow footprints. Each plot remains one logical
Cottage for simulation and save bookkeeping; the original footprint is unchanged.
These are preplaced opt-in fixtures, not a construction/catalog or save migration.

There is one cached merged template per layout, with shared material/texture
resources across all three. No additional assets, source edits, reduced quality,
new shaders or lowered budgets were needed. Texture payload remains
56,273,872 bytes (53.67MiB), not three times that amount. Merged geometry uses
1,940,616 estimated bytes; module-node mode shares 293,856 estimated mesh bytes.
Courtyard space is genuinely open and walkable, not a solid broad-phase box.

The smoke now permits `Current` for a matched stock-building baseline, verifies
visible-panel picking at four rotations / three zooms for each layout, and
checks door/projectile/occlusion/roof support plus courtyard passage. Rotated
exterior collision checks isolate actual rendered triangles from nearby
practice obstacles; initial-placement checks additionally use the unchanged
authoritative worker packet for every house. Return visits reuse all three
prepared templates. Final hero and layout captures were inspected.

```bash
# Peaceful hero inspection; add residents only when wanted:
godot --path godot -- --quaternius-house-trial --seed 42
godot --path godot -- --quaternius-house-trial --quaternius-house-populated --seed 42
# Matched empty/populated diagnostics; use Current, Merged or Modules:
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --quaternius-house-smoke-test --quaternius-house-mode Current --seed 42 --capture /tmp/houses-current.png
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --quaternius-house-smoke-test --quaternius-house-populated --quaternius-house-mode Merged --seed 42 --capture /tmp/houses-populated.png
```

Fresh-process samples at identical native panel / 2x scene / 8x MSAA:

| Workload / metric | Current | Merged | Modules |
| --- | ---: | ---: | ---: |
| Empty: retained render nodes | 178 | 196 | 288 |
| Empty: RTS destination draw calls | 267 | 308 | 586 |
| Empty: hero frame p95 | 17.58ms | 19.67-24.66ms | 17.81ms |
| Empty: real minimap out / return | 60.9 / 56.4ms | 61.7 / 55.6ms | 53.2 / 52.1ms |
| Empty: entire-scene driver video | 165.72MB | 223.34MB | 222.08MB |
| 100 residents: retained render nodes | 191 | 214 | not sampled |
| 100 residents: RTS destination draw calls | 288 | 344 | not sampled |
| 100 residents: real minimap out / return | 54.3 / 51.8ms | 61.6 / 62.6ms | not sampled |
| 100 residents: sustained hero frame / look p95 | 21.53 / 20.72ms | 20.30 / 20.27ms | not sampled |
| 100 residents: entire-scene driver video | 166.10MB | 223.69MB | not sampled |

These are small, matched three-layout samples, not proof of an FPS improvement
or a town-wide conversion benefit. Imported asset preparation was 117-123ms,
not total cold-game entry. All samples have zero GPU-cache overage. Populated
comparison is peaceful (100 residents / zero attackers), distinct from the
normal 100-resident / 24-attacker regression. Populated worst acknowledgements
196.66/225.06ms pass the 250ms limit; occasional 116-123ms frames remain.

Debug and 83 focused tests pass. Sustained imported walking retains zero held
camera frames, max step 0.12350 against 0.15 and frame p95 21.21ms against 33.3;
occasional 53ms frames remain. Normal civic/hall/Chart checks and the no-trial
large-map pass remain clean (cold 1024.5ms, minimap 170.2ms). The normal siege
regression passes frame/look p95 30.22/30.18ms against 33.3ms, near the limit.
Evidence: `/tmp/termcity-variety-{empty,populated}-{Current,Merged}.log`,
`/tmp/termcity-variety-empty-Modules.log`, and
`/tmp/termcity-variety-{walk,civic,large,normal-hero}.log`.

### Earlier architectural variety, roof colors and artwork review

The initial three assemblies were too similar. The opt-in trial now keeps
the original timber/plaster cottage and replaces the other two appearances:

- Southwest `(28,44)`: a narrow, single-bay stone cottage with a lower 2x4
  roof, rounded masonry doorway, arched thin windows and a different chimney.
- South `(38,48)`: a two-story merchant house with a stone ground floor,
  timber/plaster upper story, a genuine projecting jetty, arched upper windows
  and a single 4x6 roof. The upper story is assembled from separate modules,
  not a vertically stretched one-story building.

The existing logical owners and 5x5 / 9x9 / 11x11 reserved footprints remain.
All three use the original cottage's uniform world scale (at most 5/6), so
extra reserved space does not enlarge doors or shrink overhang headroom when
rotating. The worker packet, actual-triangle picking, closed doors, roof support
and projectile/occlusion geometry remain authoritative. Native checks verify
walkable headroom beneath the merchant's jetty at every rotation, including
the full initial-placement worker packet.

Roof colors are ordinary, roof-surface-only PBR albedo multipliers:
terracotta, weathered brown and deep red. Wood trim, windows, walls, normal maps
and roughness maps are not recolored. The three roof material instances share
one original tile albedo texture; no custom wear shader, paid-tier shader or
duplicate texture set is used. Multiplicative tinting preserves source texture
detail but is not arbitrary hue replacement. The three new stone maps increase
total imported payload from 53.67 to 64.33MiB (67,458,736 bytes), still with zero
overage against the unchanged 128MiB destination-cache target. All 19 maps retain
source dimensions, full mip chains and BC1/BC3/BC5 imports.

The additional 17 modules and dependencies came from the same verified free
Standard archive. All 77 original glTF/bin/PNG files and the license remain
byte-identical to the archive. No Pro/Source-tier assets were used.

For iterative artwork review, the existing capture command now also writes
`.eye-0.png`, `.eye-1.png` and `.eye-2.png`: paused native eye-level study-camera
views, independent of hero possession. Combined with `.layout-0.png` through
`.layout-2.png`, these support side-by-side contact sheets without repeatedly
opening hero mode for the user. Hero mode remains the physical scale/traversal
validation step; the capture command still performs its full gameplay smoke.
The three roof palettes, different bounds, shared texture identity and source
texture fidelity are checked automatically in both imported modes.

Final Debug build and 83 focused tests pass. Empty Current/Merged/Modules and
populated Current/Merged native checks pass at unchanged quality. Empty Merged
retains 195 nodes, Modules 254; imported preparation sampled 140-164ms, not
whole-game cold entry. At 100 residents / zero attackers, Current/Merged record
191/213 nodes, 288/341 destination draw calls, 19.04/23.98ms sustained frame p95
and 55.5/50.3ms real minimap return. Entire-scene driver video is
166.10/234.50MB. These results do not establish an FPS improvement; the imported
artwork adds detail and memory. Occasional 116-126ms frames remain.

Sustained imported walking passes with zero held camera frames and max step
0.10661 against 0.15. Normal civic/hall/Chart and large-map regressions pass
(cold 1046.7ms, real minimap 155.3ms). Normal 100-resident/24-attacker frame/look
p95 is 28.46/28.38ms against 33.3ms, with acknowledgement p95/worst
41.73/175.38ms against 100/250ms. No renderer quality or budget was lowered.
Evidence: `/tmp/termcity-architecture-{gallery,empty-Modules,empty-Current}.log`,
`/tmp/termcity-architecture-populated-{Current,Merged}.log`, and
`/tmp/termcity-architecture-{walk,civic,large,normal-hero}.log`.

### Initial approved historical-reference implementation

The user reviewed actual buildings before approving this iteration:

- [Bayleaf hall-house](https://www.wealddown.co.uk/buildings/bayleaf-farmstead-chiddingstone/):
  broad timber/plaster body, recessed central hall, projecting end chambers and
  a long hipped tiled roof. The trial's central hall has no intermediate floor;
  end chambers do. It does not get a generic tall chimney.
- [Priest's House, Muchelney](https://www.nationaltrust.org.uk/visit/somerset/priests-house-muchelney):
  a broad, lower stone body, asymmetrically placed openings and a substantial
  thatch roof with thick, rolled eaves.
- [Southampton Medieval Merchant's House](https://www.english-heritage.org.uk/visit/places/medieval-merchants-house/):
  narrow street frontage with real depth, a modest front jetty, mixed
  timber/stone walls and a shop window/counter beneath one long gabled roof.

These are original interpretations of construction types and proportions,
not traced facades, photo textures or exact reconstructions of the starting year.
The reference photos stay outside the repository. No new pack assets were
needed. `PerspectiveCity.ReferenceHouses.cs` authors the assemblies and cached
roof/closure triangles; original shared pixel palettes provide clay, thatch and
slate-like roof colors instead of forcing the same curved-tile kit roof onto
every house. Native resolution, supersampling, MSAA and source-map dimensions,
mips and compression remain unchanged.

The original trial's 5x5 plot could not accommodate the hall-house faithfully.
The replacement fixture moves/enlarges that owner rather than shrinking doors,
overlapping the river/road or altering ordinary saved footprints. Its remaining
plots are separated from the enclosure towers. Tests verify dry, road-free
reserved areas, consistent logical ownership and exact 100-resident save/load
accounting. This is still a preplaced trial, not a catalog rollout.

All geometry, including the original roof skins, is in the actual picking and
immutable worker collision packets. Checks exercise every model at four
rotations and three zooms, plus closed doors, projectile/occlusion impacts,
walkable pitched-roof support and headroom beneath the merchant's small jetty.
Vertical roof-skin probes are deliberately away from ridge caps and wall tops:
they detect a missing roof that a bounds or ridge-only check would miss.
Procedural surfaces emit boxes and roof faces in one unindexed format; mixing
an indexed cube append with unindexed roof vertices hid the early roof skin
during development. The final captures and skin probes pass.

Merged mode releases temporary original source meshes after baking while
retaining the cached final meshes/materials. Module mode retains its individual
source meshes for comparison. Generated original palette textures are
deduplicated and included in GPU-cache accounting, while source-PNG fidelity
checks remain specific to imported maps. The 15 loaded source maps and six tiny
original palettes total 55,952,984 bytes (53.36MiB), including 28,664 bytes of
original palette data. The unchanged 128MiB destination-cache target has zero
overage. The previous pack files remain unmodified; fewer are needed at runtime.

Final Debug build and 83 focused tests pass. Empty Merged/Modules/Current and
populated Current/Merged native runs pass. At identical 1030x813 native panel,
2060x1626 scene and 8x MSAA:

| Metric | Current | Reference Merged | Reference Modules |
| --- | ---: | ---: | ---: |
| Empty retained render nodes | 175 | 193 | 357 |
| Empty hero frame p95 | 17.89ms | 18.29ms | 20.99ms |
| Empty real minimap return | 51.4ms | 53.3ms | 53.3ms |
| 100 residents / zero attackers: nodes | 186 | 209 | not sampled |
| Populated destination draw calls | 287 | 344 | not sampled |
| Populated sustained frame / look p95 | 19.17 / 18.94ms | 20.59 / 20.18ms | not sampled |
| Populated real minimap return | 50.3ms | 49.2ms | not sampled |
| Populated entire-scene driver video | 166.39MB | 223.35MB | not sampled |

Original/imported preparation sampled 123-131ms; this is not total cold-game
startup and no FPS improvement or town-wide scalability is claimed. Populated
worst frames remain about 117-122ms. Sustained imported walking retains zero held
camera frames, max step 0.09847 against 0.15 and frame p95 19.62ms against 33.3ms.
Normal civic/hall/Chart checks and the no-trial large-map pass remain clean
(cold 1114.7ms, real minimap 177.0ms). Normal 100-resident/24-attacker frame/look
p95 is 30.35/30.32ms against 33.3ms, near the limit; acknowledgements are
37.69/148.58ms against 100/250ms. No budgets were weakened.

Review uses a reference/model contact sheet and the existing `.layout-N.png`
and `.eye-N.png` captures first, rather than automatically leaving another
interactive hero window open. Imported modes frame the study camera from each
actual model's bounds; `Current` skips imported-only eye-camera metadata.
Evidence: `/tmp/termcity-reference-{final-Merged,empty-Modules,empty-Current}.log`,
`/tmp/termcity-reference-populated-{Current,Merged}.log`,
`/tmp/termcity-reference-{tests,walk,civic,large,normal-hero}.log`.

### Earlier household scale, fireplace alignment and muted roofs

The user requested a minimum family of four in the stone house and twelve or
more in larger designs, plus credible chimney/fireplace/window relationships,
support and muted roofs. These are architectural design targets, not new
simulation population formulas or a catalog rollout.

The stone house's local ground footprint increases from 8x4 to 10x6, an 87.5%
increase, and its reserved plot grows to 11x11 at `(27,50)` to retain clearance.
The merchant house widens from 4x10 to 6x10 across two stories. The hall retains
its broad plan and end-chamber lofts. Door and window widths/heights are not
stretched to make houses appear larger. Stone panels alone gain wall-normal
depth, giving about 0.45m masonry at the established world scale.

`ReferenceUsableSquareMeters` converts actual local dimensions through the
5/6 placement scale and `WorldScale.UnitsPerFoot` (0.225) to metres. It deducts
wall and hearth/stair/shop allowances rather than using the roof bounding box:

| Design | Household design target | Approximate usable-area budget |
| --- | ---: | ---: |
| Timber hall-house | 12 | 113.4m2 |
| Stone family house | 4 | 55.9m2 |
| Merchant house | 12 | 104.5m2 |

These are conservative design-envelope estimates, not detailed enterable-room
layouts, legal occupancy limits or engineering certification. Existing logical
building capacities and population/save behavior remain unchanged.

The earlier decorative chimney props are removed. Original masonry fireplaces
now start on grounded hearth foundations and continue as hollow flues. The
stone house's fireplace is in its solid service/gable bay; the merchant's is
in the blank rear service bay, with no window directly beneath the flue.
Both upper and lower window placements are checked against the fireplace bay.
The hall instead uses an open hearth and an actual covered ridge vent.

Flue channels remain genuinely open through floors and roof skins. The shared
convex-polygon subtraction helper in `ZoneSurfaceLayout.Subtract` is reused for
roof penetrations; its algorithm is unchanged and now callable by the renderer.
Replacement floor strips leave openings rather than putting wood through the
flue. Flashing follows each roof-profile segment, including ridge transitions,
and overlaps the cutout without becoming a flat plate through the pitched roof.
Doorways, fireplaces, roof vents and flue bores all remain actual geometry in
the immutable worker collision/picking/projectile packet.

The roof/gable profiles now meet their wall bearing plates instead of leaving
air gaps. Tie beams, rafters and cantilever brackets have explicit load paths;
hip-end rafters follow the hip height rather than poking through the roof.
Generated structural vertices are checked against the actual roof profile.
These checks establish basic geometric coherence, not simulated structural
stress, fire safety or computational airflow certification.

Clay, thatch and slate-like roofs have darker, less saturated original palette
multipliers. No exposure, lighting, texture resolution, filtering, mipmap,
supersampling or MSAA setting was lowered to obtain the muted appearance.
The imported source files remain unchanged and total loaded texture/palette
payload stays 55,952,984 bytes (53.36MiB), with zero unchanged-cache-budget
overage. Cached merging, resource reuse and no-upload remount behavior remain.

Debug and 104 focused tests pass, including the shared clipping tests. Native
checks cover all houses at four rotations / three zooms, floor-area budgets,
window/flue clearance, a clear room-facing firebox, continuous masonry, open
vertical draft paths through floor/roof penetrations, the hall vent, roof
support, headroom and full-model picking. Graphical capture initially could not
receive macOS focus; checks passed after the user made the desktop available,
without bypassing the focus gate.

Empty Current/Merged/Modules and 100-resident Current/Merged comparisons pass
at unchanged quality. Empty Merged/Modules retain 205/393 render nodes.
Populated Current/Merged record 186/221 nodes, 289/376 destination draw calls,
19.03/20.34ms sustained frame p95 and 50.5/52.1ms real minimap return.
Merged acknowledgement worst is 241.40ms against 250ms: passing but near-limit.
Its occasional worst frame is 116.77ms; no all-frames-under-budget or FPS-gain
claim is made. Original/imported preparation sampled 121-166ms, not total
cold-game entry.

Sustained imported walking retains zero held camera frames, max step 0.12601
against 0.15 and frame p95 19.95ms against 33.3ms. Normal civic/hall/Chart checks
and no-trial large-map checks pass (cold 1023.8ms, minimap 188.5ms).
Normal 100-resident/24-attacker frame/look p95 is 30.26/30.22ms against 33.3ms,
also near-limit; acknowledgement p95/worst is 41.63/156.62ms against 100/250ms.
No budgets were weakened and no further tuning was pursued after passing.

Review captures include `.service-1.png` and `.service-2.png` so the masonry
service bays and chimney/window separation can be inspected without entering
hero mode. Evidence: `/tmp/termcity-household-{tests,final-Merged}.log`,
`/tmp/termcity-household-empty-{Current,Modules}.log`,
`/tmp/termcity-household-populated-{Current,Merged}.log`,
`/tmp/termcity-household-{walk,civic,large,normal-hero}.log`.

### Standard housing and founder defaults

```bash
godot --path godot -- --seed 42
godot --resolution 1440x900 --audio-driver Dummy --path godot -- \
  --standard-housing-smoke-test --seed 42 --capture /tmp/housing-pilot.png
```

This is normal fresh random-settlement gameplay, not the artwork playground:
found a bailey whose actual layout fits the starters and two complete future
home plots, then let ordinary immigration commission homes. A 64x64 enclosure
remains comfortable guidance, not an admission threshold.
The approved Stone Home retains its 5/6 source scale on a complete 10x10 plot.
Only the Stone Home tier is integrated. It replaces Cottage/Timber Home
candidates in normal settlement growth; courtyard/dense grades, trades and
civic buildings retain current artwork. Capacity remains eight; economics,
family generation, service rules, roads, founder scale and fortifications are
unchanged. Full-size housing and the founder are now standard for fresh normal
settlements; no scenario conversion or legacy-save migration is introduced.
The configuration is retained in worker/undo snapshots so they
reconstruct the same registered plot dimensions.

`GameConfig.WithSettlementDefaults` is called at normal interactive startup
and New City boundaries, not in serialized record field initializers.
Loads/restarts retain stored rules, scenarios and diagnostic fixtures keep
their established configurations, and isolated trials remain explicit.
The old `--standard-housing-pilot`/`--hero-prototype` flags remain aliases;
`--legacy-housing`/`--no-hero` opt out independently for a fresh normal game.
Full-size housing rejects custom maps smaller than 68 cells on either side
with an actionable message, rather than starting an unfoundable city; a failed
New City request preserves the existing session.

Default-promotion validation passed 191 focused tests with six existing skipped
legacy glyph/animation checks; Debug built with zero warnings/errors. Native
normal-rule founding, seven construction phases, rotated roof picking, founder
control, terrace foundations and occupied first expansion pass at 102 residents
in week 12. The latest 115-resident/23-enemy live sample passed at frame p95
31.79ms versus 33.3ms (near the limit), acknowledgement p95/worst
35.96/145.63ms versus 100/250ms, and minimap draw 166.6/97.9ms versus 250ms.
Geometry, quality and budgets were not changed during promotion.

The renderer loads only the stone-house assembly, then reuses seven
material-grouped construction templates through the existing MultiMesh pools.
Grounded wall runs rise progressively, followed by gables/roof framing, tile
covering and doors/windows. Source PBR maps, UVs and quality settings remain.
Terrain foundations use pack stone and cover the protruding quoin bases,
not just the wall planes. Their collision matches the actual support boxes
below the floor. Service dispatch, door approaches and worn paths share the
real rotated imported entrance through `StandardHouseLayout`.

Completed houses retain independent immutable collision packets keyed by
footprint, rotation, type and yard, within the map/terrain/geometry/roads/bounds
context. A balanced `HeroCollisionWorld.Combine` composes their retained
indices with static terrain; only changing construction is rebuilt. Composition
does not alter movement, sweep, roof support, projectile or penetration rules.
Focused equivalence tests compare rebuilt versus composed geometry and retain
old published packets across removal, including concurrent reads.

Native seed 42 validates seven construction phases, ordinary arrivals into a
completed full-size Stone Home, four rotations/three zooms with actual roof
picking, door impacts/entrance alignment, a temporary one-cell terrace-edit
probe with supported stone corners and exact terrain restoration, a connected
first wall extension and an occupied Stone Home there. The settlement reaches
102 people in week 12 without stamping houses or households. Combat is cleared
only during the accelerated growth diagnostic; the subsequent live performance
sample naturally reaches 115 people and 23 enemies.

Pre-promotion pilot measurements are retained below for comparison.
That sample retained 479 nodes against 512 and zero GPU destination
overage. Real minimap click-to-visible-city-render measured 165.7/80.5ms
out/return against 250ms. Timing waits for actual destination geometry/path
publication and draw, not a modal-blocked click or complete background halo
drain. A preliminary all-halo wait measured 1.1-1.2 seconds; it included
non-visible preparation and is not reported as the visible interaction metric.
The last pre-promotion 115-person/23-enemy live performance check **failed narrowly**:
frame/look p95 34.02/33.83ms exceed 33.3ms by 0.72/0.53ms.
Acknowledgement p95/worst 36.88/139.15ms pass 100/250ms; entry readiness
was 414.50ms. Earlier samples passed at frame p95 30.50 and 32.32ms.
The near-limit result is disclosed, not hidden by changing the benchmark or
retrying for a green run. Occasional 134.15ms worst frames remain.
All gameplay assertions passed, as did 162 focused core/options/persistence
tests and the warning-free Debug build. Default large-map preparation/minimap
passed at 1108.9/165.2ms against 1500/250ms; default 100-resident/24-enemy
hero performance passed at 28.28ms against 33.3ms. The original three-house
trial and sustained walking also pass; walking retains zero held frames
and maximum camera step 0.12369 against 0.15.

An earlier combined-house index invalidated all finished meshes when one house
completed: refresh reached 136.93ms and acknowledgement worst 308.75ms failed.
Independent index reuse resolved that failure without changing authority,
visual quality or budgets; that sample's worst collision refresh was 87.31ms
(an earlier passing sample measured 77.01ms).
No general FPS or large-city scalability gain is claimed.

### Pack-native roof/material retry (isolated artwork trial)

The user explicitly wanted the asset pack's look, not a mixture with original
flat roof skins or TermCity pixel materials. The current trial therefore uses:

| House | Standard roof and gable pieces |
| --- | --- |
| Timber hall-house | `Roof_RoundTiles_6x14`, rotated across the broad body; `Roof_Front_Brick6` ends |
| Stone family house | `Roof_RoundTiles_6x10`, rotated across the enlarged body; `Roof_Front_Brick6` ends |
| Merchant house | `Roof_RoundTiles_6x12`, `Roof_Front_Brick6`, plus `Roof_Dormer_RoundTile` |
| Merchant awning | `Roof_Wooden_2x1` |

These are nominal pack dimensions, not game-footprint or metre labels.
There is no authored Standard thatch roof in the inspected archive; the
homegrown thatch/hip/gable skins are removed rather than substituted again.
Roof trim, curved tiles, gable timberwork, albedo/normal/roughness maps and
original UV mapping remain the pack's artwork. Restrained brown material
multipliers keep its texture detail. The smaller closure, bracket, hearth,
flue and flashing meshes now also use loaded pack PBR maps, not pixel palettes.
An automated guard requires zero generated-texture bytes and shared original
tile maps with normal/roughness mapping and anisotropic mip sampling.

The current subset contains 40 Standard modules and 19 source PNGs; all 99
retained glTF/bin/PNG files and the license remain byte-identical to the
existing local `Downloads/Medieval Village MegaKit[Standard].zip`. Retain and
reuse that verified archive rather than downloading it again.
No Pro/Source-tier shaders, extra texture images, lower quality or new shader
pipeline were introduced. The current 18 source maps total 67,109,184 bytes
(64.00MiB), zero generated palette bytes and zero overage against the unchanged
128MiB destination-cache target. These payload figures describe the earlier
roof retry; the wall/corner revision's native diagnostics report its actual
loaded subset separately.

`PerspectiveCity.PackRoofs.cs` prepares the authored roofs once, preserving
source UV/UV2, normals and tangents while cutting the masonry houses'
flue openings. The hall retains its complete authored roof: the rooftop
vent/hood and its now-unvented open hearth were removed at the user's request,
and its central ground-floor panel is restored.
Three-dimensional clipping handles vertical authored trim
as well as slopes; interpolation retains the source material coordinates.
Both renderer modes consume identical cut geometry. Untouched triangles bypass
clipping, roof peaks are cached, and source roof-height queries fit flashing,
and chimney clearance to the actual authored mesh.
Temporary source meshes are released after a merged bake; final meshes,
materials and original source-height data are retained and accounted for.

Edited roof surfaces are indexed before mixing with indexed imported parts.
A merged-triangle-count guard detects a dropped roof even if a separate
collision packet still contains it. This caught an indexed/unindexed assembly
issue during development. Final merged/module captures show complete roofs.

The roughly 56m2 / four-person stone house and 113m2 / twelve-person hall
remain; the merchant's supported front/back upper-storey jetty expands its
twelve-person design budget to roughly 118m2. Continuous
grounded hollow masonry flues, open floor/roof passages, window-free fireplace
bays and actual triangle picking/support remain. Normal
cities, population formulas, camera presentation and the accessible civic hall
are unchanged. Native resolution, 2x scene, 8x MSAA, full source dimensions,
compression and mipmaps are unchanged.

Wall runs meet at their actual corner planes. Hall timber/plaster panels have
no masonry patches; the merchant has a coherent stone lower shell and timber
upper storey, supported by perimeter beams, projecting joists and brackets.
Authored wood/stone corner modules close the joins. Stone corner modules use
95% height (about 2.858 local units), below the authored timber header's
2.877-unit underside, so quoins no longer interrupt its continuous beam.
Source module bytes, horizontal dimensions and pack PBR maps remain unchanged;
merged and module-node modes share the same transformed collision triangles.
Native regressions check corner closure, wall tails, stone-cap clearance,
the closed hall ridge and absence of its unvented hearth.

Complete opt-in trial houses now join the existing immutable static collision
packet, using their full rendered triangles, not proxy boxes. The cache key
includes completion, exact footprint and rotation; terrain, bounds and geometry
epoch remain part of the static key. Unrelated construction still rebuilds its
dynamic packet without re-emitting/re-indexing the complete imported houses.
Normal cities and in-progress trial houses retain the existing dynamic path.
Native rotation checks require invalidation and unchanged captures require reuse.

Current wall/roof/sill revision: Debug has zero warnings/errors and all 104
focused tests pass. Merged (100 residents), Modules, four rotations/three
zooms, picking, roof support, flues, closed corners, texture fidelity and resource
reuse pass. Merged retained 210 nodes, frame/look p95 21.41/19.67ms,
real minimap outbound/return 54.7/50.3ms, and 55,924,320 texture bytes
(53.33MiB), with zero destination-cache overage. Modules retained 417 nodes.

Before the collision-cache correction, imported walking twice failed the
unchanged 0.15 maximum camera-step limit (0.15665/0.16053; stock comparison
0.08232 passed). After retaining the static house index, imported walking
passes at 0.10220, zero held camera frames, frame p95 20.79ms and worst collision
refresh 10.95ms versus the earlier roughly 43ms. No camera/simulation authority,
visual quality or test budget was changed. Normal civic/hall checks pass;
large random-map cold preparation is 1171.7ms versus 1500ms, with real minimap
click-to-render 199.7ms versus 250ms. Normal 100-resident/24-enemy hero performance
passes at frame p95 29.73ms versus 33.3ms, still near the limit. Occasional
114-153ms worst frames remain in the populated samples; no general FPS gain
or town-wide scalability improvement is claimed.

Earlier pack-native roof retry evidence (before the wall/corner revision):
Debug and 104 focused tests passed. Native checks passed for every house at four
rotations / three zooms, including architecture/draft paths, source texture
fidelity, real rendered roof completeness and no-upload resource reuse.
Empty Current/Merged/Modules and 100-resident Current/Merged runs pass:

| Metric | Current | Pack-native Merged | Pack-native Modules |
| --- | ---: | ---: | ---: |
| Empty retained render nodes | 175 | 205 | 401 |
| Empty frame p95 | 25.30ms | 20.24ms | 24.66ms |
| Empty real minimap return | 50.3ms | 49.9ms | 51.4ms |
| Populated render nodes | 186 | 221 | not sampled |
| Populated destination draw calls | 289 | 375 | not sampled |
| Populated sustained frame / look p95 | 18.64 / 21.83ms | 20.69 / 20.41ms | not sampled |
| Populated real minimap return | 52.3ms | 63.5ms | not sampled |
| Populated entire-scene driver video | 166.47MB | 235.66MB | not sampled |

These are small scene samples, not an FPS improvement or town-wide scalability
claim. Preparation sampled 333-371ms, not total cold-game startup. Occasional
115-116ms populated frames remain.

Sustained imported walking retains zero held camera frames, max step 0.13131
against 0.15 and frame p95 20.96ms against 33.3ms. Normal civic/hall/Chart and
large-map checks pass (cold 1048.5ms, real minimap 171.7ms). Normal
100-resident/24-attacker frame/look p95 is 29.93/29.90ms against 33.3ms,
near-limit, and acknowledgement p95/worst is 40.06/152.43ms against 100/250ms.
One graphical run was blocked by macOS focus; the user explicitly made the
desktop available and all remaining checks passed without relaxing the gate.
No persistent game window is left open; review is via contact sheet/gallery.

Evidence: `/tmp/termcity-pack-roofs-{tests,final-Merged}.log`,
`/tmp/termcity-pack-roofs-empty-{Current,Modules}.log`,
`/tmp/termcity-pack-roofs-populated-{Current,Merged}.log`,
`/tmp/termcity-pack-roofs-{walk,civic,large,normal-hero}.log`.

## Civic artwork and accessible bailey hall

The settlement center is the registered **Motte and Bailey** starter building,
not the settlement's outer wall network. Its existing plot and inner timber
enclosure are retained. The center now contains a hollow, roofed timber hall
with a supported floor, open door leaves, lintels and roof ties. Two opposite
gable-end doorways line up with real openings in the inner palisade and shared
entrance approaches. They face the clear sides of the founded plot: the starter
well and woodlot occupy its other two sides. No existing save's buildings are
relocated, no founding rules or building statistics change, and no new interior
furnishing/gameplay system is introduced.

`HallArtwork` supplies the floor/wall/door parts. Normal `Box`/`Roof` emission
feeds rendering, frontmost full-model picking, highlights, previews, cached
geometry and immutable worker collision packets. There is no enclosing solid
collision box or render-only doorway exception. Legacy-scale halls retain their
saved footprint but gain minimum human-clear door height/width, interior depth
and eaves; the small palisade's side openings retain matching clearance.

The rest of the pass targets generic civic/utility details: stone tower bands
and arrow slits, church buttresses, shared civic roof fascias/ridge caps,
service signboards, herb planters, fire buckets, granary vents, the well's
windlass/trough, a terraced charcoal kiln/log stack and green benches/maypole.
The approved residences, founder/equipment/sky, authored workplace kit, natural
tree/rock materials, terrain/roads, terminal UI and cache lifecycles are unchanged.
Charcoal trees are separated from the kiln rather than embedded in its center.

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore --filter 'FullyQualifiedName~HallArtworkTests|FullyQualifiedName~BuildingEntranceTests|FullyQualifiedName~PalisadeArtworkTests|FullyQualifiedName~CompactBuildingArtworkTests|FullyQualifiedName~DepthStudyTests'
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
godot --verbose --audio-driver Dummy --path godot -- --civic-art-smoke-test --seed 42 --capture /absolute/civic.png
```

The civic smoke starts with real settlement founding and validates approach
steps, gateway/door entry, supported interior walking, blocked walls/roof,
roof support, exit, interior save/load, four camera rotations, three zooms and
ridge picking. Founder entry/interior/exit also runs through the authoritative
simulation worker. Its 38-building non-residential gallery checks cached
selection and canonical rendered thumbnails, with exterior/interior captures.
Core hall checks cover current/legacy scale and rotated physical geometry.

### Detailed Timber Home pilot (normal rendering)

Timber Homes now select one of three deterministic original flower/placement
variants. Reusable window-planter and coursed, open-topped chimney kits are
baked lazily into material-grouped meshes; only the selected kit is instanced.
The existing house body/roof batching and coordinate-derived architectural
variety remain intact. There is no imported scene per house, hidden upside-down
alternative, third-party artwork or new texture/filter treatment.

`TimberHomeArtwork` owns the shared immutable parts and attachments. Planters
use actual facade bays, keep the central entrance clear and leave the upper
window readable. Chimneys intersect the actual supporting roof course.
Attachments preserve existing plot scale/rotation, wings and legacy layouts.
The same parts feed full-model picking/highlights, previews and independent
immutable worker collision. Decorations appear at construction step 9, not
during foundation/framing work. Non-Timber residences and the accessible hall
are unchanged. Native resolution, 2x supersampling, 8x MSAA, per-palette nearest
sampling/mipmaps and geometric hall-floor nonoverlap are preserved.

`TimberDetailMode.Mesh` is the normal default. Debug renderer diagnostics
accept `--timber-detail-mode Off|Procedural|Mesh`: Off retains the previous
undecorated treatment, Procedural emits the identical new kit as individual
boxes, and Mesh uses the selected shared kit meshes. This is separate from
the older, still-disabled `--baked-building-meshes` whole-house experiment.

To keep richer cached destinations within the existing node budget, inactive
object-pool scene nodes can now be released independently of their retained
MultiMesh/model resources and instance buffers. Requested pages recreate only
the scene instance; native checks verify resource identity and zero uploads.
Empty pool resources/free ranges remain reusable within CPU/GPU byte budgets,
but their nodes are not remounted or drawn. Memory pressure still reclaims
those resources. The persistent terrain assertion now checks retained GPU
resources rather than incorrectly requiring an offscreen scene node to remain.
The subsequent repeated-edit check exposed empty pools being discarded between
alternating house types; retaining their reusable ranges fixes that allocation
churn without relaxing the check.

Comparisons were serialized under explicit source/build/native handoffs.
Two seed-42 samples per mode used the same 1515-home fixture and
960x800 window, 550x719 native / 1100x1438 scene / 8x MSAA:

| Metric | Old details Off | New Procedural | New shared Mesh |
| --- | ---: | ---: | ---: |
| Cold scene | 1301.4-1314.3ms | 1293.6-1306.2ms | 1308.4-1310.9ms |
| Frame p90 | 37.7-39.3ms | 36.0-36.4ms | 37.4-37.5ms |
| Worst real minimap click-to-render | 175.2-176.9ms | 170.8-172.7ms | 178.1-185.2ms |
| Final retained render nodes | 479 | 479 | 479 |
| Captured-destination draw calls | 240 | 240 | 315 |
| Cumulative instance-buffer uploads | 46.80MB | 71.73MB | 50.80MB |
| Resident instance buffers | 2.65MB | 3.39MB | 3.30MB |
| Additional cached kit geometry | 0 | 0 | 0.110MB |

All six fixture runs pass unchanged <1500ms cold, <60ms frame, <250ms
minimap and <512 retained-node limits. Mesh saves about 29% instance-upload
traffic versus the same new detail emitted as boxes, but increases draw calls;
no FPS, cold-start or minimap improvement is claimed. Resource-preserving
returns take 28.2-28.6ms in Mesh mode with zero object/terrain uploads.
Primitive submission counters differ slightly between the two detailed paths;
they are not evidence of fewer canonical parts or pixel-identical visibility.

Two populated 100-resident/24-attacker samples per mode also pass. Mesh
frame/look p95 is 27.47-28.36/27.45-28.33ms against 33.3ms; acknowledgement
p95/worst is 36.84-41.55/199.02-203.55ms against 100/250ms, and rendered
response is 57.01-65.11ms against 100ms. Off frame p95 is 28.32-29.81ms and
Procedural is 28.42-29.69ms: these samples do not establish an FPS gain.
Mesh adds 15 active nodes and raises the end-of-run draw count from 290 to
335 in that workload, while remaining within the existing budgets.

Final default large-map validation passes (cold 1012.1ms, frame p90 19.9ms,
minimap 173.5ms). CHI/SF still fail their pre-existing cold-start budget:
1714.2/2041.7ms versus 1500ms. Their frame p90 40.6/36.2ms, minimap
236.4/175.0ms and retained nodes 478/479 pass. These cold failures are not
claimed fixed, nor attributed to house details without a controlled comparison.

Validation: clean Debug build; 85 focused core/options/artwork/access/collision
tests; final-default native detail gallery, actual planter/chimney picking,
canonical mesh vertices/payloads, roof support/projectile impacts, three
zooms/four rotations, legacy/rectangular plots, bounded local edits,
construction-stage detail regression, all ten native residence stages, full
perspective smoke, civic/hall entry/interior/exit and persistent residency
lifecycle checks pass. Native captures were inspected; final passing runs have
no errors, warnings or shutdown leak diagnostics. The unrelated settlement
combat-only fixture conflict and historical no-capture leak are not fixed.

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore --filter 'FullyQualifiedName~TimberHomeArtworkTests|FullyQualifiedName~BuildingMeshOptionsTests|FullyQualifiedName~CompactBuildingArtworkTests|FullyQualifiedName~HeroCollisionTests|FullyQualifiedName~BuildingEntranceTests|FullyQualifiedName~HallArtworkTests|FullyQualifiedName~RenderQualityOptionsTests'
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
godot --resolution 960x800 --audio-driver Dummy --path godot -- --building-mesh-smoke-test --size large --seed 42 --capture /tmp/timber.png
# Repeat with --timber-detail-mode Procedural or Off for matched controls.
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --hero-performance-test --seed 42 --capture /tmp/timber-hero.png
godot --resolution 960x800 --audio-driver Dummy --path godot -- --persistent-residency-test --seed 42
```

Logs/captures use `/tmp/termcity-timber-pilot-*`; the fixture also captures
`.detail-0.png`, `.detail-1.png` and `.detail-2.png`. Regional logs use
`termcity-timber-pilot-map-{large,CHI,SF}.log`.

### Earlier opt-in whole-house bake experiment (historical)

The measurements below precede the detailed-kit default and object scene-node/
resource lifecycle separation above. Keep them as historical evidence, not
current node-count predictions. Add `--timber-detail-mode Off` to the comparison
commands to isolate the former artwork; current resource retention differs.

`--baked-building-meshes` is a Debug renderer-diagnostic option, **off by
default**. It bakes the existing original Timber Home cuboids into shared,
indexed local-space meshes, one per material group/appearance/plot shape.
Completed homes instance those meshes through the existing spatial material
pools. Other buildings, the accessible hall, construction stages, previews,
terrain-dependent foundations and entrance approaches keep their original
paths. Physical/picking/highlight payloads remain detailed; authoritative
worker collision still uses independent full-detail canonical emission.
No imported assets, face removal, material/filter changes or quality reduction
are involved. This tests reuse/merging, not exterior-only mesh simplification.

The bake cache includes appearance, authored dimensions, level and depth
treatment; placement retains exact saved footprint scale and rotation.
Templates survive local invalidation, while changed ownership packets are
rebuilt normally. Templates and native mesh resources are released with the
object streaming cache. Template memory is included in cache estimates.
The experimental template cache has no independent LRU, so this is not a
production-wide asset-cache policy.

Coordinate the shared source/build/native slot before any comparisons; do not
rebuild under a user's running preview. These commands create disposable
in-memory fixtures, not player saves:

```bash
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore --filter 'FullyQualifiedName~BuildingMeshOptionsTests|FullyQualifiedName~CompactBuildingArtworkTests|FullyQualifiedName~HeroCollisionTests|FullyQualifiedName~BuildingEntranceTests|FullyQualifiedName~HallArtworkTests|FullyQualifiedName~RenderQualityOptionsTests'
# A: baseline. Repeat with --baked-building-meshes for B; alternate A/B/B/A.
godot --resolution 960x800 --audio-driver Dummy --path godot -- --building-mesh-smoke-test --size large --seed 42 --capture /tmp/mesh-a.png
# Empty-map negative control: replace --building-mesh-smoke-test with --perspective-performance-test.
# Populated comparison: use the following, again with/without the opt-in flag.
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --hero-performance-test --seed 42 --capture /tmp/mesh-hero-a.png
```

Use native graphical runs: the reused performance harness includes native
bulk-color validation that is not supported by the headless renderer.
The repeated-home fixture selects one naturally generated appearance at
coordinate-matched anchors, places 1515 homes on the seed-42 large map, and
preserves four building rotations. It runs the unchanged performance budgets,
then still performs correctness checks if a performance budget failed,
finally propagating that failure as a nonzero exit.

November 12 paired A/B/B/A samples (two runs per mode), at 960x800,
550x719 native / 1100x1438 scene / 8x MSAA:

| Repeated-home route metric | Baseline A | Baked B |
| --- | ---: | ---: |
| Cold scene, range | 1334.7-1525.3ms | 1328.3-1463.7ms |
| Frame p90, range | 38.7-41.3ms | 36.9-37.3ms |
| Worst minimap click-to-render, range | 169.1-180.7ms | 171.6-204.3ms |
| Retained return click-to-render, range | 25.4-34.4ms | 34.6-36.1ms |
| Final retained render nodes | **621, fail** | **639, fail** |
| Visible draw calls at matched captured destination | 240 | 245 |
| Visible primitives at that destination | 109070 | 109070 |
| Cumulative instance-buffer uploads | 46.80MB | 17.94MB |
| Resident instance buffers | 2.65MB | 1.92MB |
| Encoded object packets, median | 2.47MB | 1.41MB |
| Additional shared baked meshes | 0 | 0.108MB |
| Estimated CPU cache, median | 73.26MB | 71.76MB |
| Driver-reported video memory at route snapshot | 105.32MB | 104.67MB |

MB values above are decimal. Instance-upload counters exclude the new mesh
upload; the latter is accounted separately. Roof uploads remain approximately
1.19MB. Both return runs preserve destination resource identities and perform
zero object/terrain uploads. The one repeated template takes 8.6/10.0ms to bake,
included in cold preparation: cold building emission medians are 24.3/31.45ms
(A/B), while object encoding medians are 4.75/2.25ms. Route allocations remain
about 1.74/1.73GB; process working-set samples vary substantially and are not
evidence of a reliable process-memory reduction.

**Failures are retained:** every repeated-home run exceeds the unchanged
<512 final-node budget; A's 1525.3ms sample also exceeds 1500ms cold. The node
failure already occurs in A, but B adds another 18 nodes. B is not recommended
as the normal renderer. No cold-start or minimap improvement is established
by these overlapping samples.

All four empty-map controls pass: zero templates, identical 479 retained
nodes / 186 visible draw calls, cold 1029.2-1048.2ms. All four populated
100-resident/24-attacker hero runs pass: frame p95 A 28.64-30.16ms,
B 29.57-30.76ms; look p95 A 28.60-30.12ms, B 29.54-30.47ms, against
33.3ms. One B entry takes 770.96ms versus its other 495.15ms sample and
A's 469.10-484.55ms; it must not be hidden as a cold-entry win.
Seven live-home templates cost 0.757MB; end-of-run draw counts are A 290 /
B 444. Those live endpoints also differ slightly in construction geometry,
so they are not frozen-scene triangle-equivalence measurements.

Native fixture checks pass canonical exterior bounds, uploaded vertices,
picking/highlights, three zooms/four camera rotations, roof support, projectile
impacts, resource-preserving returns, legacy/rectangular footprints and bounded
local edits. Matched captures were inspected. The focused 78-test set and final
Debug build pass with zero warnings/errors. Final native perspective, all ten
residence construction stages, and civic/hall entry/interior/exit diagnostics
also pass with the opt-in flag; their logs use
`/tmp/termcity-building-mesh-{perspective,residence,civic}.log`.
No shutdown leak diagnostics appear in these captured comparisons. This does
not resolve the historical no-capture leak or the unrelated construction-smoke
fixture conflict.

Logs/captures: `/tmp/termcity-building-mesh-final-{a1,b1,b2,a2}.*`,
`/tmp/termcity-building-mesh-empty-{a1,b1,b2,a2}.*` and
`/tmp/termcity-building-mesh-hero-{a1,b1,b2,a2}.*`.
The result supports reducing transform/upload overhead, not a model-format
speedup. Material/variant batching needs a better design before wider adoption;
hidden-face removal would be a separate, gameplay-preserving experiment.

### Crisp building detail and stable hall flooring

Authored building wood, masonry, plaster and roof textures now use nearest
sampling with mipmaps and anisotropic filtering instead of bilinear
magnification. Terrain/road/dirt/foliage filtering, native resolution, 2x
supersampling, smooth final compositing and 8x MSAA are unchanged. Material
validation checks each palette's intended filter rather than assuming every
texture is bilinear.

The courtyard slab and hall planks previously both ended at model height
`.065`, creating overlapping visible floor faces and horizontal-pan
z-fighting. Courtyard paving now surrounds the hall as four nonoverlapping
pieces; no slab is rendered beneath its plank floor. Floor/threshold heights,
saved footprints, entrances and supported worker collision are preserved.
The native smoke asserts a single exposed surface at its interior floor
sample and captures three horizontal eye-level pans.

Validation: clean Debug build, 47 focused access/palisade/hall/collision tests,
native entry/interior/exit, three pan captures, four rotations/three zooms,
cached picking/selection, all 38 gallery thumbnails and full perspective smoke
passed. Captures show resolved grain/stone/plank edges rather than blurred
color transitions. Native captured runs have no errors, warnings or shutdown
leak diagnostics.

The overview texture-pan check retains its >=200-pixel sample and >=25%
flicker-reduction requirements. Four cottage fixtures provide representative
minified building surfaces; sampling uses the actual minimum overview zoom.
Across 402 samples, motion-compensated error fell from 7.070 without mipmaps to
5.070 with the actual production filters (28.3% lower). The check restores
each material's own original filter rather than forcing everything back to
bilinear filtering.

Latest large/CHI/SF frame p90 is 19.1/41.0/40.8ms; minimap click-to-render is
155.7/212.1/181.3ms (all within 60/250ms). Full-route residency is 480 nodes
in each run (<512). Large cold start passes at 997.6ms. CHI/SF still fail cold
start at 1685.2/2027.1ms against 1500ms; these samples are 71.4/177.1ms above
the preceding relief samples, not evidence that the cold-start problem is
fixed. No performance gain or controlled causal regression claim is made.
The 100-resident/24-attacker founder run passes: frame/look p95 29.16/28.45ms
(33.3ms budgets), acknowledgement p95/worst 42.56/196.60ms (100/250ms), and
rendered response 69.38ms (100ms).

Logs: `/tmp/termcity-hall-sharp*.log`; captures use `hall-sharp*.png`.
The older settlement construction/sample conflict and no-capture shutdown
finding below were not changed or claimed fixed by this work.

### Hall surface-relief follow-up

The hall no longer uses large cream infill faces. Muted, world-textured infill
sits behind projecting weathered posts, with staggered, independently recessed
stone courses on both sides of the walls and supported plank flooring. Gate
posts reuse the fortification log-panel kit. The inner enclosure's bark has
shallow, uneven vertical relief inside its original envelope, rather than only
a differently colored flat face. Actual collision sweeps verify over 4cm of
surface-depth variation at current scale, with multiple distinct depths.
Existing current/legacy doorway-clearance and interior-traversal tests remain.

The shared palisade material retains its existing palette/clustered artwork but
has stronger weathering contrast and world-space triplanar grain, avoiding one
texture stretched over each differently sized box face. This mapping also
keeps fortification and other shared bark materials consistent; fortification
geometry, gameplay, cache ownership and terrain uploads are unchanged.

Validation: 47 focused hall/access/palisade/collision tests, clean Debug build,
native hall entry/interior/exit and palisade picking at four rotations/three
zooms, all 38 gallery thumbnails and broad perspective assertions passed.
Close-up exterior/interior captures were inspected. Native panel resolution,
2x supersampling and 8x MSAA remain unchanged.

Latest seed-42 large/CHI/SF frame p90 is 24.1/42.9/33.0ms; minimap
click-to-render is 177.7/232.1/178.2ms (all within their 60/250ms budgets).
All retain 480 nodes after the complete route (<512). Large cold start passes
at 943.3ms; CHI/SF still fail cold start at 1613.8/1850.0ms against 1500ms.
The 100-resident/24-attacker founder run passes: frame/look p95
29.26/29.22ms against 33.3ms, acknowledgement p95/worst 40.46/206.12ms against
100/250ms, rendered response 65.69ms against 100ms. These are validation
samples, not a claim that the artwork optimized rendering.

Logs use `/tmp/termcity-hall-relief*.log`. The no-capture broad-smoke run passed
its assertions but reported two 5460-byte OpenGL texture leaks at shutdown;
this is not counted as a clean shutdown. The separate civic and performance
runs had no shutdown leak diagnostics. A matched broad-smoke rerun with
`--capture` passed with no errors, warnings or leak diagnostics
(`/tmp/termcity-hall-relief-perspective-captured.log`); this does not establish
that the no-capture shutdown leak is fixed. The earlier settlement smoke's
construction/sample conflict below has not been changed or claimed fixed.

### Visual-pass validation

- Debug build: zero warnings/errors; 125 focused artwork, access, collision,
  movement and world-scale tests passed.
- Native civic smoke and full perspective smoke passed; captures inspected.
  Gallery thumbnails use the same canonical model renderer as construction menus.
  Native runs retain full-resolution rendering, 2x supersampling and 8x MSAA.
- Matched seed-42 RTS diagnostics at the unchanged 960x800 window:

| Metric | Budget | Large random | CHI | SF |
| --- | ---: | ---: | ---: | ---: |
| Complete-route retained nodes | <512 | 479 | 478 | 479 |
| Cold scene | <1500ms | 868.2ms | **1653.5ms fail** | **1904.4ms fail** |
| Selection | <50ms | 3.2ms | 5.9ms | 3.0ms |
| Buffered pan | <50ms | 2.2ms | 2.4ms | 2.6ms |
| Picking | <50ms | 2.5ms | 2.1ms | 3.2ms |
| Frame p90 | <60ms | 21.9ms | 42.7ms | 33.9ms |
| Continuous-scroll frame p90 | <60ms | 17.1ms | 21.1ms | 19.2ms |
| Minimap click-to-render | <250ms | 175.1ms | **252.4ms fail, near limit** | 169.7ms |
| Road preview | <100ms | 14.3ms | 38.4ms | 43.4ms |

CHI/SF correctly exit nonzero. Their cold measurements are below the preceding
1730.8/1923.1ms results, but still over budget; no cold-start fix is claimed.
CHI minimap is 2.4ms over budget and 2.6ms above the preceding 249.8ms sample,
within the previously observed near-limit variability. No benchmark or quality
limit was weakened.

The 100-resident/24-attacker hero diagnostic passed: acknowledgement p95/worst
39.19/187.91ms (100/250ms budgets), rendered response p95 67.81ms (100ms),
frame p95 31.06ms and look p95 30.66ms (33.3ms each). Frame/look are close to
their limits. This starts at 100 residents rather than the earlier 103-resident
sample, so it is not a controlled FPS-improvement comparison.

An additional full settlement smoke remains failed at the active-swarm
zero-static-rebuild assertion. Added diagnostics establish 24 actor updates,
one static rebuild (34 to 35), five construction sites and a construction
revision change from 15 to 16 during its purported combat-only sample.
Map/terrain versions, camera scale/window and overlays remain unchanged.
Staged construction requires new geometry; this fixture is not actually
isolating combat. The assertion/budgets are retained, not relaxed, and no
combat or construction behavior was changed to hide it. Later settlement
checks were not reached. No full-suite pass is claimed.

Logs: `/tmp/termcity-civic-art.log`, `/tmp/termcity-civic-perspective.log`,
`/tmp/termcity-civic-large.log`, `/tmp/termcity-civic-chi.log`,
`/tmp/termcity-civic-sf.log`, `/tmp/termcity-civic-hero.log` and
`/tmp/termcity-civic-settlement-detail.log`. Final passing native runs report
no errors, warnings or shutdown leak diagnostics; CHI/SF report their budget
failures and the settlement run reports the construction/sample conflict.

## Residence smoke expectations

The broad perspective smoke now follows the active residence treatment rather
than assuming the retired tiled-roof decomposition. Relief/Combined expectations
come from the current modular kit; Baseline/Lighting retain their original
authored parts. Compact-house checks verify every roof part's exact scaled
position and dimensions, roof-material counts, complete frame counts and the
unchanged canonical roof-course picking unions. They do not relax these checks
to a minimum number of roof pieces.

The house/yard fixture likewise counts ridge caps from the active kit and
identifies the door by its entrance width and threshold height, since shutters
may legitimately share its material. Diagnostic output reports actual stone
base counts instead of an obsolete earth-block count. No artwork, collision,
gameplay or rendering quality changed in this smoke repair.

Validation: clean Debug build; 54 focused residence/depth tests passed; the full
native `--perspective-smoke-test --seed 42` passed, including full-cell yards,
compact houses, roof/door picking, rotations, zooms, banks, bridges and model
previews. Captures were inspected. The run has no error, warning or shutdown
leak diagnostics. This resolves the historical half-timber assertion noted
below, without changing its underlying artwork.

Logs: `/tmp/termcity-house-smoke-fixed.log` and
`/tmp/termcity-house-smoke-core-tests.log`.

## Render-node profiling and terrain batching

The Chicago follow-up separates scene-node residency from uploaded geometry.
Diagnostic logs now report node categories, synchronous cold-build time,
camera/object/path/jump readiness waits and the worst object-readiness frame.
The benchmark also checks retained nodes after its complete route, not only
the initial zoom sequence.

### Findings and implementation

Original Chicago zoom-sequence peak: 607 nodes, including 372 terrain nodes,
233 object nodes and two other nodes. At close zoom only 90 were active.
Ground, road and bank meshes previously each needed a separate scene node.
They now share one multi-surface mesh per chunk, retaining the exact vertices,
indices, surface materials and normals. Uploads are not duplicated; picking
faces, terrain textures and the separate diagnostic upload path are unchanged.
Multiple material surfaces can still require multiple draw calls: this is a
scene-instance/resource consolidation, not a claim that draw calls fell by the
same percentage as nodes.

Batching alone reduced Chicago's zoom peak to 415, but a complete route still
retained 604 nodes. Under the existing 480-node pressure threshold, inactive
terrain scene instances outside the nearby buffer are now released without
evicting their uploaded meshes, textures, materials or preparation caches.
Returning recreates only the scene instance. Native validation explicitly
releases/remounts a chunk and checks resource identity and zero geometry/texture
uploads. GPU-budget eviction still considers cached materials even when their
scene instances have been released. Experimental terrain-page modes retain
their existing lifecycle.

After the final Chicago route, 294 terrain meshes remain resident, with 168
terrain scene nodes and 478 total render nodes. This preserves useful cached
destinations instead of shrinking caches simply to satisfy the node counter.

Cold start is a separate unresolved cost. The unbatched instrumented Chicago
run measured 1697.9ms: 553.3ms synchronous work and 1144.7ms readiness, mostly
waiting for objects. Seven object-wait frames included a 480.5ms frame with
only 22.1ms reported renderer work. These are elapsed waits, not additive
worker CPU costs. Zero reported GPU timing does not establish an idle GPU.
The measurements do not identify the remaining time as a particular driver,
shader, JIT or host phase, and no cold-start speedup is claimed.

### Final native measurements

Same Debug workload, seed, 960x800 window, 550x719 native panel,
1100x1438 scene, 2x supersampling and 8x MSAA. No benchmark limits changed.

| Metric | Budget | CHI | SF | Large random |
| --- | ---: | ---: | ---: | ---: |
| Zoom-sequence peak nodes | <512 | 415 | 351 | 386 |
| Complete-route retained nodes | <512 | 478 | 479 | 480 |
| Cold scene | <1500ms | **1730.8ms fail** | **1923.1ms fail** | 823.1ms |
| Selection | <50ms | 5.6ms | 3.0ms | 2.8ms |
| Buffered pan | <50ms | 2.5ms | 2.2ms | 2.0ms |
| Picking | <50ms | 2.1ms | 3.1ms | 2.3ms |
| Frame p90 | <60ms | 43.3ms | 38.9ms | 22.2ms |
| Continuous-scroll frame p90 | <60ms | 21.3ms | 18.5ms | 17.6ms |
| Minimap click-to-render | <250ms | 249.8ms, near limit | 169.0ms | 174.1ms |
| Road preview | <100ms | 36.8ms | 43.8ms | 12.9ms |

CHI/SF correctly exit nonzero for their cold-scene failures. Large passes.
Chicago minimap samples vary near the limit: an earlier batched run reached
264.9ms, before the final scene-instance pressure handling. The final passing
249.8ms is not evidence of substantial minimap headroom. No full-screen or
mature-hero performance improvement is claimed.

### Verification and historical unrelated failure

- Final Debug build: zero warnings/errors.
- Focused terrain, roads, picking, footpath, artwork and collision tests:
  254 passed, one existing retired painted-road test skipped.
- All three native map runs validate exact uploaded geometry, preserved
  materials, every surface's normals, zero-upload terrain remounts, cached
  out-and-back building geometry and bounded local edits. CHI/SF captures
  were inspected.
- Native ranged combat, weapon switching, equipment presentation, HUD and
  save/load smoke passed. Populated 103-resident/24-attacker hero performance
  passed: input p95/worst 34.21/186.19ms, rendered response p95 59.55ms,
  frame p95 26.36ms and look p95 26.18ms at unchanged quality/budgets.
- The broad perspective smoke passed road placement, four-rotation/two-zoom
  highway edge coverage, bank/bridge checks, smooth panning, terrace foundations
  and building rotation, then failed the existing half-timber house artwork
  assertion (`caps=3/4`, `earth=0`). A controlled run restoring the original
  separate terrain-node path reproduced the exact same assertion. Artwork and
  that assertion were not changed to hide it; the broad smoke is not a full pass.
  The subsequent [residence smoke repair](#residence-smoke-expectations) corrects
  the stale expectations and completes the full native smoke successfully.
  The original-path comparison also emitted two 5460-byte OpenGL texture-leak
  messages on that failed exit; final map/hero runs did not.
- An initial new validator incorrectly assumed every resident native chunk
  retained its CPU packet. It was corrected to prepare the expected packet
  outside timing samples; final native geometry/reuse validation passes.

Logs: `/tmp/termcity-chicago-batched-reuse.log`,
`/tmp/termcity-batched-sf-final.log`, `/tmp/termcity-batched-large-final.log`,
`/tmp/termcity-batched-hero.log`, `/tmp/termcity-batched-hero-performance.log`,
`/tmp/termcity-batched-core-tests.log`. Broad-smoke comparison:
`/tmp/termcity-batched-perspective.log` and
`/tmp/termcity-unbatched-art-baseline.log`.

## Regional scenario remake

Fresh SF, LA, SD, CHI and STL scenarios now use current architecture scale five
and current road widths. Their 640x384 dimensions, geographic silhouettes,
bridge routes, parks, district boundaries and city profiles are preserved.
TOP and random generation are unchanged. Lower populations were explicitly
chosen rather than retaining miniature buildings or inflating household capacity.

Street spacing is 25 logical cells, with an avenue every fourth street, so
ordinary five-cell plots and full civic footprints fit between roads. Initial
road-service reach is converted from two miniature cells to ten world cells
once, not multiplied again on restart. Civic lattice spacing follows model
scale; planned utility demand counts footprint-sized plots rather than charging
every cell as a separate building. Buildings remain ordinary registered types,
with complete dry, road-free footprints, normal household sizes and no boosted
capacity or altered gameplay costs.

`GameConfig.ScenarioLayoutVersion` distinguishes saved regional layouts:
absent/zero retains the original scale-one registries and roads, while version
one uses current-scale content. Save/load does not regenerate or enlarge old
cities. New/restart normalizes regional layouts to version one, including when
passed an old content registry, without mutating that registry. Unsupported
versions are rejected. The existing save-format version is unchanged.

### Workloads (seed 42, starting year 1226)

| Scenario | Legacy population / buildings | Remade population / buildings | Legacy / remade road cells |
| --- | ---: | ---: | ---: |
| SF | 92,689 / 27,567 | 5,102 / 1,452 | 27,709 / 7,722 |
| LA | 119,260 / 34,472 | 7,553 / 2,046 | 33,918 / 8,374 |
| SD | 137,380 / 37,567 | 8,270 / 2,200 | 36,640 / 8,720 |
| CHI | 175,223 / 47,889 | 10,028 / 2,712 | 46,860 / 11,402 |
| STL | 172,435 / 46,449 | 10,462 / 2,762 | 44,820 / 11,115 |

Original full scenario saves and workload manifests are retained in the task's
session artifacts as legacy stress fixtures, separately from remade snapshots.
Player quicksaves are not replaced. These deliberately lighter maps are not
evidence that the renderer or mature hero simulation was optimized.

### Matched native measurements

Debug build: zero warnings/errors; 148 focused scenario, geography, bridge,
world-scale, TOP, persistence, view and simulation-snapshot tests passed.
All five regional layouts are deterministic across seeds 42/7, load/save and
restart; seeded utilities, area services and twenty-week treasury checks pass.
Occupied-district tests now use world-scale neighborhoods and minimum occupied
footprint area rather than requiring miniature-layout building counts.
Native SF/CHI captures were inspected.

The perspective benchmark now skips the unrelated integration/gallery setup
that previously demolished a strip of the scenario before measuring it. It logs
the actual starting population, footprints and road cells, and can save the
scenario capture even when a timing budget fails. No quality or budget changed.
Consequently, use the matched legacy-save run below rather than treating the
older matrix as a controlled before/after comparison.

All three runs used a 960x800 window, 550x719 native panel, 1100x1438 scene,
2x supersampling and 8x MSAA. Values below are milliseconds except nodes.

| Metric | Budget | Legacy SF save | Remade SF | Remade CHI |
| --- | ---: | ---: | ---: | ---: |
| Retained nodes | <512 | **568 fail** | 505 | **607 fail** |
| Cold scene | <1500 | **2591.1 fail** | **1912.0 fail** | **1632.4 fail** |
| Selection | <50 | 8.3 | 2.9 | 5.9 |
| Buffered pan | <50 | 3.8 | 2.3 | 2.5 |
| Picking | <50 | 4.0 | 3.2 | 2.1 |
| Frame p90 | <60 | 49.6 | 39.0 | 42.8 |
| Continuous-scroll frame p90 | <60 | 33.8 | 18.2 | 21.2 |
| Minimap click-to-render | <250 | **464.4 fail** | 176.3 | 248.1 (near limit) |
| Road preview | <100 | **141.9 fail** | 43.0 | 35.8 |

SF minimap latency falls about 62% and road-preview time about 70% with the
lighter workload, but cold preparation still fails, and CHI retains too many
render nodes. All three diagnostics therefore correctly exited nonzero.
These are short paused RTS checks, not fullscreen or active mature-hero
certification. No new unexpected runtime errors or shutdown leak diagnostics
were reported. Two initial attempts stopped before measurement because macOS
did not grant window focus; subsequent runs used user-assisted activation.

```bash
godot --verbose --audio-driver Dummy --path godot -- --perspective-performance-test --size SF --seed 42 --capture /absolute/sf.png
godot --verbose --audio-driver Dummy --path godot -- --perspective-performance-test --size CHI --seed 42 --capture /absolute/chi.png
godot --verbose --audio-driver Dummy --path godot -- --perspective-performance-test --load /absolute/legacy-fixtures/SanFrancisco.json --capture /absolute/legacy-sf.png
```

Raw logs: `/tmp/termcity-scenario-native-sf-active.log`,
`/tmp/termcity-scenario-native-chi.log` and
`/tmp/termcity-scenario-native-sf-legacy.log`.

## Combined performance recheck (November 11, 2026)

Measured the combined residence/construction, hero artwork, HUD, cloud depth,
ladder and immediate-look equipment changes on the latest Debug build. Build:
zero warnings/errors. Native runs were serialized with Dummy audio, seed 42,
reference 2x scene supersampling and 8x MSAA; no budget/quality changes or
optimization patches were made during these checks.

### Hero latency and frames

All values below are milliseconds. Normal hero diagnostics use a 1440x900 window
and 2060x1626 scene; maximized diagnostics use the actual 2940x1782 window and
5060x3368 scene. Hero far distance remains 56. The original hero-enabled mature
checkpoint starts at 967 residents; these runs finish at 967 with 13 attackers.
Small populated combat has 103 residents and 24 attackers.

| Case | Entry ready | Input p95 / worst | Rendered response p95 | Frame p95 | Look p95 | Result |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Limits | reported | 100 / 250 | 100 | 33.3 | 33.3 | all required |
| 103, ranged switching | 400.09 | 35.56 / 193.44 | 54.17 | 27.53 | 27.19 | pass |
| 103, ranged, maximized | 462.40 | 49.95 / 201.06 | 87.06 | 35.62 | 35.32 | near-limit frame/look failures |
| 967, sword | 1816.38 | 1757.44 / 2138.03 | 256.50 | 65.49 | 65.45 | five timing failures |
| 967, ranged switching | 1861.51 | 393.47 / 2149.08 | 280.51 | 69.00 | 68.95 | five timing failures |
| 967, ranged, maximized | 2663.46 | 240.75 / 456.17 | 282.64 | 76.06 | 76.00 | five timing failures |

These are short diagnostic runs, not controlled causal attribution to individual
art changes or a guarantee of stable throughput. Existing input statistics retain
submitted-input history across entry, while frame samples cover the ten-second
live workload. Entry/setup can therefore affect acknowledgement outliers; do not
interpret a 2.1-second input sample as a measured 2.1-second live rendered frame.
The mature cases independently fail live frame/rendered-response thresholds.
The worst live mature frame in this matrix is 455.80ms in the maximized run.

Mature worker samples peak at 300.78/317.80ms for sword/ranged; ordinary daily
work contributes approximately 74-103ms in sampled slow updates. Ranged collision
preparation reaches 198.34ms (201.04ms maximized) and wall synchronization can
contribute about 38-43ms. Some frame stalls are outside measured host phases;
these logs do not establish a GPU/driver root cause. Pending-time ceiling checks
pass (peak at most 0.421s, no retries); ending backlog up to 0.400s and short
sampling duration are not long-run catch-up certification.

### RTS interaction and residency

The existing perspective diagnostic deliberately uses a 960x800 window,
550x719 native map panel and 1100x1438 scene. These measurements do not certify
fullscreen RTS performance. Minimap timings are real click-to-render, not
buffered-pan proxies.

| Metric | Budget | Large random | Populated SF |
| --- | ---: | ---: | ---: |
| Retained render nodes | fewer than 512 | **518 fail** | **575 fail** |
| Cold scene | <1500ms | 325.3ms | 988.9ms |
| Selection | <50ms | 0.2ms | 0.6ms |
| Buffered pan | <50ms | 1.9ms | 4.1ms |
| Picking | <50ms | 0.1ms | 2.5ms |
| Frame p90 | <60ms | 19.3ms | 56.3ms |
| Minimap click-to-render | <250ms | 159.1ms | **443.3ms fail** |
| Road preview | <100ms | 13.3ms | **113.3ms near-limit fail** |

Continuous-scroll frame p90 is 17.3ms/30.1ms for Large/SF. The slow SF minimap
destination includes about 244ms background ground preparation; profile deltas
also show roughly 56-64ms building emission at slow destinations. Preview updates
correctly rebuild no existing city geometry. These are profiling leads, not
proof that a single component accounts for the complete delay.

### Active construction and next priorities

The hero timing cases above contain no active construction sites or crews.
A separate native residence diagnostic exercises two live sites/four workers
through normal simulation: frame p90 19.42ms against 60ms, worst 101.47ms,
population four. Stage/picking/save/occupancy checks pass; this is explicitly
not a mature-city construction stress test.

Eight native checks completed: normal/maximized hero cases, Large/SF RTS and
live construction. Every budget overrun exits nonzero and remains a failure;
all audio drains are clean, with no unexpected errors, ObjectDB warnings or
OpenGL texture-leak messages in this matrix. Player saves are unchanged.
No full-suite test pass is claimed by this performance-only run.

Prioritize mature simulation scheduling/publication and bounded collision
preparation, then SF destination preparation/retained-node batching. The
maximized small-city frame/look and SF preview overruns are near-limit findings;
the mature-city and SF minimap failures are substantial and remain open.

Reproduce the matrix (native, separate runs):

```bash
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
godot --verbose --audio-driver Dummy --path godot -- --hero-performance-test --hero-ranged-loadouts --size large --seed 42
godot --maximized --verbose --audio-driver Dummy --path godot -- --hero-performance-test --hero-ranged-loadouts --size large --seed 42
godot --verbose --audio-driver Dummy --path godot -- --hero-performance-test --load /absolute/hero-grown-967.json
godot --verbose --audio-driver Dummy --path godot -- --hero-performance-test --hero-ranged-loadouts --load /absolute/hero-grown-967.json
godot --maximized --verbose --audio-driver Dummy --path godot -- --hero-performance-test --hero-ranged-loadouts --load /absolute/hero-grown-967.json
godot --verbose --audio-driver Dummy --path godot -- --perspective-performance-test --size large --seed 42
godot --verbose --audio-driver Dummy --path godot -- --perspective-performance-test --size SF --seed 42
godot --verbose --audio-driver Dummy --path godot -- --residence-smoke-test --seed 42
```

Current raw logs are `/tmp/termcity-combined-perf-*.log`. Keep their workload,
window/scene dimensions and failures distinct from earlier results below.

## Residence kit and construction

`ResidenceArtwork.Modules` is the canonical original residence kit, classified as
frame, wall, roof and finish parts. The Combined depth treatment uses it for homes;
service facade geometry retains its existing treatment. Recessed windows, shutters,
timber joints, stone corners, corbels and roof verge/fascia/ridge bands share a
small material palette. Roof slabs exactly fill the existing relief course union,
reducing tile-by-tile geometry without changing roof picking or hero support.
House material keys use the canonical palette rather than pre-darkened RGB values,
so plaster and roof surfaces actually select their shared coarse pixel textures.
World-triplanar mapping keeps their texture scale independent of module dimensions.

`CityGame.ResidentialConstruction` holds immutable active-site records independently
of the scene tree. Growth reserves a normal building footprint but does not occupy,
tax or count it as a complete home. Both growth paths create records; ordinary
direct placement/founding and old saves remain complete. Each growth allocation is
consumed once at its original day boundary, while move-in is tallied at completion.
Sites copy independently on every worker publication, including progress-only
publications that do not copy the map. Only stage, cancellation and completion
changes notify geometry; progress and tool poses do not rebuild completed homes.

`PerspectiveCity.Construction` filters the same kit into ten discrete foundation,
frame, wall, rafter and covering steps. Canonical emission supplies both rendering
and hero collision. Construction revisions invalidate physical packets; affected
ownership stamps and building-cache keys include the stage. Unrelated ownership
chunks remain reusable. Stage advancement pauses while the hero occupies the plot.
Decorative crews use separate spatial instance batches, at most eight nearby
workers, with no scene node per body/tool part and no city-wide worker pathfinding.
Their phase comes from authoritative construction time, so pause, speed and
offscreen return do not restart work.

```bash
dotnet build TermCity.slnx -c Debug
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --filter 'FullyQualifiedName~ResidentialPlotTests|FullyQualifiedName~GrowthTests|FullyQualifiedName~House|FullyQualifiedName~BuildingArt'
godot --audio-driver Dummy --path godot -- --residence-smoke-test --capture /tmp/residences.png
```

The native residence diagnostic starts sites through actual settlement growth,
checks all ten stages, saves at each stage, verifies delayed occupancy and canonical
collision, then checks roof picking at four camera rotations, zoom and an eye-level
artwork capture. It removes the playground attacker to keep construction eligibility
independent of a test-time wall breach. Eye-level artwork captures are camera
studies, not evidence of controller traversal; retain the separate hero integration,
ladder/roof and populated performance diagnostics. Frame/interaction budgets are
unchanged. Do not claim a whole-renderer pass or a measured speedup from compilation
or these static captures alone.

### Residence validation snapshot

The final Debug build has zero warnings/errors. The focused growth, plot, economy,
save, snapshot, house artwork and hero selectors passed 339 tests, with three
retired artwork/painted-road cases explicitly skipped. A broader suite attempt
was stopped before completion; it is not a full-suite pass. Its four obsolete
immediate-growth assumptions were updated to test completed-home taxation,
construction-aware persistence and the longer checkpoint startup; those affected
classes pass in the focused run.

Native residence validation passed all ten stages, save restoration at every
stage, delayed move-in, visible bounded crews, exact static-owner reuse for a
progress/tool-only update, four camera rotations, roof picking, zoom and the
960x800 terminal-framed construction report. Frame, rafter, completed-house and
eye-height courtyard captures were inspected. The separate graphical hero
full-loop, ranged and ladder/top-descent/roof checks passed without engine errors
or leak warnings. Full-loop acknowledgement p95/worst was 18.43/226.77ms against
100/250ms; the worst result is near the ceiling.

The live construction probe uses normal background simulation, not manual pose
updates: two active sites, up to two visible workers, RTS frame p90 19.42ms against
60ms, with a 100.27ms worst frame. This small, four-second sample is not a mature
city or eight-worker saturation certification. Completed-city hero profiling
separately used 103 residents and 24 attackers with ranged loadout switches:
acknowledgement p95/worst 36.06/196.70ms, rendered response p95 55.62ms,
look p95 26.77ms and frame p95 26.96ms, all within unchanged budgets.
The worst frame was 192.15ms; entry preparation took 397.08ms. That populated
sample had zero active construction sites and does not establish mature-city
construction throughput.

**RTS performance still fails existing budgets.** Final large-random results:
518 retained nodes against 512, frame p90 20.4ms against 60ms, minimap
click-to-render 159.7ms against 250ms. Populated SF: 575 nodes against 512,
frame p90 55.2ms against 60ms, road preview 110.6ms against 100ms, and actual
minimap click-to-render 429.8ms against 250ms. An earlier SF sample failed the
frame target at 62.0ms and measured a 131.9ms preview, so one later frame pass
is not a frame-stability certification. The stored pre-pass reference already
failed with 513/551 nodes and SF 461.2ms minimap response/110.6ms preview.
The combined current worktree retains five more large-map and 24 more SF nodes
than that reference; it is not an isolated residence-only A/B measurement.
No benchmark was relaxed, whole-renderer pass or guaranteed FPS gain claimed.

## Founder hybrid prototype

The founder is standard in fresh normal settlements. `--hero-prototype`
remains a compatibility alias and `--no-hero` opts out for a new normal city.
Stored configurations, restarts, scenarios and diagnostic fixtures are not
retrofitted by this default promotion.

### Scout's Field Chart

Possession replaces the sidebar minimap in place with a read-only, heading-up
local chart. `HeroChartProjection` uses equal X/Z world scale, immediate camera
look yaw and the published founder position. Its inclusive 120-foot horizontal
radius uses `WorldScale.Feet`; a 60-foot ring expresses scale. All living nearby
enemy species appear through cover without introducing visibility simulation.
Height indicators compare absolute standing levels, not species head heights,
at more than six feet (with a tiny world-float subtraction tolerance).

`CityMinimap.HeroChart` consumes `PresentedSiege` and the shared lightweight
`SiegeMotion.EnemyPosition`/`EnemyElevation` interpolation helpers. It does not
evaluate attack poses, access the worker's mutable state, create whole-city
snapshots or run another presentation clock. `Main.Hero` refreshes the chart
after presentation advancement, independent of the slower general HUD refresh.

`HeroChartBackground` samples only a fixed 96x96-world-unit neighborhood, with
two texture pixels per unit, muted terrain/roads and deduplicated saved building
footprints. Rotation and fractional motion transform cached UVs; a movement
guard band covers square corners at every heading. Map identity, terrain and
navigation versions or exhausted coverage invalidate it. Off-map samples remain
black; chart center never clamps toward a boundary. RTS texture/projection and
navigation remain separate. No extra 3D viewport, material or city rebuild is
required.

`CityPanel` hides RTS navigation rows only during possession and invalidates its
height budget on transition. The chart uses the full inner sidebar width as its
square height instead of shrinking to fit the city table. It has no title,
range text, legend or internal map gutter; cardinal bearings are inset within
the drawing and chart contents are clipped to their control. Possession uses
scrolling without a visible scrollbar, avoiding a reserved right-hand gutter
and keeping equal padding inside the sidebar's white border. RTS restores its
normal automatic scrollbar. Short sidebars retain scrolling rather than
reducing the chart. Existing terminal framing and
distributed hero HUD are retained. Pause/focus use the established clock; incapacity/recovery, load
and hero-free games use the normal RTS minimap. There is no chart save schema.

Focused validation: `HeroChartTests`, `MinimapProjectionTests`,
`SiegePresentationTests` and `SiegeMotionTests`. The existing hero smoke now
checks eight chart headings, immediate look, pause, read-only input, cache reuse,
narrow/scaled-font layouts and normal-mode restoration. Ranged and ladder HUD
checks also verify chart containment/lifecycle. Native captures and populated
hero/RTS performance still require the existing unchanged quality and budgets.

Chart validation: clean Debug build, 45 focused core tests, headless/native full
hero loop, ranged/load/hero-free lifecycle, ladder/roof traversal, hall-interior
chart, interface and full perspective smoke passed. Native captures were
inspected at eight headings and narrow/scaled layouts; looking alone rebuilt
neither chart nor RTS background. The focus-loss diagnostic resumes and
acknowledges inputs before pausing for captures, avoiding artificial
pause-duration latency samples.

The final populated sample had 103 residents/24 enemies: frame/look p95
27.32/26.60ms (33.3ms limits), acknowledgement p95/worst 32.85/185.46ms
(100/250ms), rendered response 54.21ms (100ms), backlog .133s (<1s).
Native panel sizing, 2x supersampling and 8xMSAA are unchanged.

Large/CHI/SF RTS frame p90 was 23.3/41.3/39.9ms (<60ms); actual minimap
click-to-render was 173.1/243.3/216.5ms (<250ms), with CHI near its limit.
Large cold start passed at 1149.8ms. CHI/SF still failed cold start at
1750.8/2345.1ms against 1500ms (250.8/845.1ms over); no cold-start fix or
controlled performance-improvement claim is made. Retained route nodes were
386/419/354 (<512). Captured runs had no shutdown warnings/leak diagnostics;
this does not resolve the earlier no-capture shutdown finding or the separate
construction-mutating settlement fixture. Logs use `/tmp/termcity-chart-*.log`.

The default remains the existing RTS. `GameConfig.HeroPrototype` opts in at
founding, and only successful new founding creates `CityGame.Hero`.
`HeroState` belongs to the isolated simulation owner, is copied independently
into snapshots, and retains host identity on publication. Optional hero save
data preserves actions, airborne state and recovery; held input and possession
are transient. Loading restores command mode and its previous speed.

`HeroCommands` stamps sequenced held/discrete input into retained
`SimulationSlice` boundaries. `SimulationWorker` applies it to its isolated
world before advancing, acknowledges it on publication, and batches overdue
hero slices within a short work budget rather than publishing exactly one
slice per rendered frame. Retries replay original boundaries; input sequence
checks prevent duplicate one-shot actions. Normal feature-off scheduling and
siege time scaling are unchanged.

Hero movement/actions use a fixed 60 Hz Slow-normalized clock, interleaved with
the existing siege cadence. Economy work is not rescheduled to 60 Hz.
`HeroCollisionWorld` owns immutable, spatially bounded geometry and swept
human-volume queries. `PerspectiveCity.HeroCollision` emits canonical detailed
terrain, roads, bridges, walls, building boxes and roof faces independently of
RTS visibility, restoring capture state afterwards. Collision and drawing share
dimensions; renderer picking groups are not the collision authority. Packets
follow the founder (or rally point during recovery), are versioned/reused, and
are passed to the worker without scene-tree access.

The first-person renderer uses the same scene/materials and a bounded local
visibility neighborhood, not RTS ground-corner projection. Possession shows a
brief explicit preparation pause before accepting controls. Resolution, AA,
RTS caching, ordinary camera controls and optional overview behavior remain
unchanged outside possession. `HeroCombatGeometry` supplies the exact world-space
sword sweep used by damage, world sword rendering and climbing attacks. Enemy hero targeting preserves
approved orc animation/contact timing and the original siege route for fallback.
Outside climbing, the possessed shield, sword and visible sword arm follow immediate
look yaw to avoid camera-relative catch-up during horizontal turns. Their existing
yaw-only pitch treatment, committed swing timing and raised/lowered shield state
are unchanged. The visual shield and sword can lead the authoritative blocking
direction and damage sweep until simulation catches up; combat calculations are
unchanged. World sword rendering and climbing attacks retain authoritative
alignment, and ladder grips remain world-anchored.
The immediate-yaw sword/arm follow-up is now native-verified: stationary
slow/fast reversals retain a deliberate 0.6-radian look/committed yaw gap while
camera-relative sword and connected shoulder/elbow/handle transforms remain
stable. Live blocking/movement/pause, ranged transitions, actual sword contacts,
ladder sword endpoint fidelity, top-entry descent, roofs and frontend saves pass.
Independent world-sword endpoint checks remain authoritative during normal and
climbing attacks; only the non-climbing first-person display intentionally leads.
The Debug build has zero warnings/errors. Full-loop acknowledgement p95/worst
is 19.52/226.85ms against unchanged 100/250ms budgets. The populated
103-resident/24-attacker ranged run passes all unchanged budgets:
acknowledgement p95/worst 38.03/185.97ms, rendered response 62.59ms, frame p95
26.31ms and look p95 26.24ms. Native full-loop, ladder and ranged shutdowns have
clean audio drains with no ObjectDB or error diagnostics.
Native presentation validation drives slow/fast horizontal reversals with both lowered
and raised shield poses, checking immediate sword yaw and connected elbow/grip
transforms alongside the shield. It independently checks authoritative world-sword
endpoints during attacks and exact first-person endpoints while climbing.
The following results were recorded for the
shield-only correction, before the immediate-yaw sword/arm follow-up:
Native shield validation drove slow/fast horizontal reversals with both lowered
and raised poses. A stationary paused-simulation case deliberately retains a
0.6-radian immediate/committed yaw gap and checks the actual camera-relative
shield transform, including the original yaw-only pitch treatment. Moving and
pause checks, ranged transitions and ladder grips also pass. During an actual
climbing sword attack, rendered blade endpoints still match authoritative
`HeroCombatGeometry` endpoints exactly.
The Debug build has zero warnings/errors; 44 focused combat/ladder regressions
and graphical full-loop, ladder/roof/top-descent and ranged/save-load checks pass.
The populated 103-resident/24-attacker ranged benchmark passes unchanged budgets:
acknowledgement p95/worst 33.19/158.87ms, rendered response 51.68ms, frame p95
27.16ms and look p95 26.94ms. These checks do not claim that every possible
weapon jitter or the separate mature-city latency problem is resolved.
Possession overrides only the camera environment with an open, nearly uniform
blue sky and subtle haze confined to the low horizon. Nine sparse, shallow
3D block-cloud clusters occupy near/middle/far groups at distinct heights and
distances, not a spherical panorama. Their 36 overlapping blocks share one
opaque mesh/surface (432 triangles), with warm top faces, cool undersides and
restrained side-face shading. They reuse the
vertex colors in an opaque unshaded shader; no additional light or shadow pass
is needed. Nearby groups have stronger translation parallax (0.25/0.12/0.04);
distant groups have smaller apparent sizes and stronger blue atmospheric haze.
Cloud geometry is built once, follows camera translation without rotating, and
its shader offsets each group from world-camera translation without mesh uploads.
Periodic recentering happens beyond the far-plane corners plus a geometry margin,
accounting for aspect ratio, so cloud wrapping is outside the visible frustum.
The existing far plane is unchanged, including diagnostic shorter distances.
It is a distant sky backdrop, not collision or selectable world geometry.
Command mode hides the cloud mesh. There is no dome mesh, radial overhead
darkening, animated noise or volumetric simulation. Ambient lighting, disabled
sky reflections, native resolution and AA are unchanged; there is no weather
animation, cloud shadowing or distant terrain mesh. Command view keeps its original
solid background. Hero integration checks lighting preservation, mode restoration,
four graphical sky directions, low overhead contrast, the upward view and actual mesh rendering beyond
the old 28-unit clip plane. Hero mode uses a 56-unit far plane and a matching
terrain/object neighborhood covering the far-plane corners at every pitch, yaw
and viewport aspect ratio. The neighborhood remains chunk-anchored rather than
streaming on every mouse-look event; collision coverage is independent.
`TERMCITY_HERO_DRAW_DISTANCE=56` or `112` overrides only the hero performance
diagnostic for matched moderate/long distance comparisons. With `--capture`,
that diagnostic also writes a `.hero.png` first-person view before returning to RTS.

Matched graphical large-map seed-42 samples (103 residents, 24 attackers,
2060x1626 scene, unchanged 8x MSAA) favor the moderate distance:

| Far plane | Entry preparation | Frame p95 (33.3ms limit) | Rendered response p95 (100ms limit) |
| --- | ---: | ---: | ---: |
| 28 units | 228.09ms | 26.33ms | 54.40ms |
| 56 units (default) | 330.01ms | 24.81ms | 55.61ms |
| 112 units | 709.42ms | 30.95ms | **103.64ms — fails** |

These are individual ten-second runs, not proof that increasing distance makes
rendering faster. The 56-unit run passed every unchanged budget (acknowledgement
p95/worst 34.59/153.29ms; look p95 24.74ms). The 112-unit run failed rendered
response despite passing frame/input acknowledgement limits. The 28-unit baseline
also failed worst acknowledgement at 291.75ms against 250ms; its frame and
rendered-response checks passed. None of these runs certify mature-city throughput.
Graphical hero integration passed the extended coverage, 40-unit mesh probe,
four look directions, narrow window and RTS camera restoration. The separate
existing RTS budgets still fail: large random retains 513 nodes against 512;
populated SF retains 551, with 107.9ms road preview against 100ms and 424.5ms
minimap click-to-render against 250ms. These are not whole-renderer performance
passes, and the sky/draw-distance work does not claim to resolve them.
After replacing the spherical sky projection with the horizontal cloud layer,
graphical integration again passed all four directions, the low-contrast upward
view, narrow layout, rotation/zoom/picking and RTS restoration. Its worst input
acknowledgement was near the limit at 245.49ms against 250ms. The matching
103-resident/24-attacker large-map performance run passed all unchanged budgets:
frame p95 24.15ms, rendered response p95 50.21ms, look p95 24.02ms and
acknowledgement p95/worst 31.70/169.11ms. The draw-distance comparison above
predates this projection change; its failed experimental/baseline checks remain
reported rather than being relabeled as passes.
The subsequent dimensional-cloud prototype passed native full-loop integration,
four-direction/upward captures, narrow layout, hidden RTS clouds and one-surface
geometry reuse. Its 103-resident/24-attacker large-map run passed every unchanged
budget: frame p95 26.01ms, rendered response p95 65.98ms, look p95 25.97ms and
acknowledgement p95/worst 48.64/189.17ms; entry preparation was 666.36ms.
Those are observed run timings, not an isolated cloud-cost comparison while
other native diagnostic work was being coordinated. This does not resolve the
separately investigated focus-loss stalls or the existing RTS budget failures.
The cloud-depth follow-up preserves one opaque surface, the flat blue zenith,
ambient/reflection settings and hidden RTS clouds. Native integration validates
three geometry/depth/parallax groups, and a controlled shader translation changes
287 sampled rendered sky pixels without rebuilding the mesh. Actual walking also
updates the shader's camera input; four-direction/parallax/zenith captures were
inspected. Full-loop input p95/worst was 17.39/227.21ms (100/250ms budgets).
The populated 103-resident/24-attacker ranged workload passed all unchanged
budgets: acknowledgement p95/worst 33.58/159.67ms, rendered response 54.44ms,
frame p95 26.58ms and look p95 26.54ms. Neither run reported ObjectDB leaks.
The separate RTS perspective smoke passed its camera/picking/preview assertions
but logged two 5460-byte OpenGL texture leaks at shutdown; their owners/cause
are not established and this change does not claim to resolve them.
Hero-enabled save restoration validates route-neutral chase positions against
actual dry ground/body clearance; feature-off route validation stays strict.

Build before running diagnostics:

```bash
dotnet build TermCity.slnx -c Debug
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --filter 'FullyQualifiedName~Hero'
godot --headless --audio-driver Dummy --path godot -- --hero-smoke-test
godot --audio-driver Dummy --path godot -- --hero-smoke-test --capture /tmp/hero.png
godot --audio-driver Dummy --path godot -- --hero-performance-test --seed 42
```

The integration diagnostic exercises real input, switching, sprint/jump/roll,
shield state, sword contact with the actual orc, save/load, roof support,
RTS rotations/zoom and narrow-window terminal HUD layout. Graphical captures
remain mandatory; headless runs do not establish native artwork fidelity.
The performance diagnostic uses a newly founded populated debug siege, reports
application input-to-authoritative-publication latency separately from rendered
frames, and preserves the 100ms p95 / 250ms worst acknowledgement and 33.3ms p95
first-person frame targets. These timestamps are not hardware motion-to-photon
latency. Preparation, backlog and failed targets must be reported, not hidden
behind buffered camera motion.

### Prototype validation snapshot

The complete Debug solution built with zero warnings/errors. The focused hero,
snapshot, save, clock, settlement growth, wall, garrison and orc regressions
passed **244 tests**, with one retired painted-road case explicitly skipped.
Graphical founder integration passed real body picking, sprint/jump/roll,
shield input, authoritative sword contact, save/load, actual roof and bridge
support, command-camera restoration and narrow first-person HUD layout.
Captures were inspected. The existing graphical perspective and garrison
integration suites also passed rotation, zoom, picking, previews, water/road
geometry and approved enemy/defender presentation.

On the final ten-second large-map populated hero run (103 residents, 24
attackers), the original targets remained unchanged:

| Measure | Result | Target |
| --- | ---: | ---: |
| Authoritative acknowledgement p95 / worst | 34.15 / 222.60 ms | 100 / 250 ms |
| First rendered response p95 | 50.70 ms | 100 ms |
| Look-to-render submission p95 | 24.83 ms | 33.3 ms |
| Frame p95 / worst | 24.87 / 97.43 ms | 33.3 ms p95 |
| Pending time at stop | 0.017 seconds | no accumulating backlog |
| First-person preparation | 141.72 ms | explicit transition, not hidden latency |

These are application/native-window observations, not hardware
motion-to-photon guarantees or large mature-city throughput certification.
The worst acknowledgement is near its 250ms ceiling. A separate small
populated run passed its action targets but had an occasional 124.26ms frame.

**Existing RTS performance diagnostics did not fully pass.** The large random
map reported 513 retained render nodes against 512; actual minimap
click-to-render was 179.9ms against 250ms, and road preview was 13.9ms against
100ms. Populated SF reported 551 nodes, 2242.2ms cold readiness, 115.6ms road
preview against 100ms, and 660.4ms minimap click-to-render against 250ms.
Those are failed checks, not a whole-renderer performance pass; the existing
budgets were not relaxed. These diagnostics cover the already documented RTS
budget problem, but no matched pre-change baseline for these exact runs is
claimed. Some engine runs also reported one or two ObjectDB instances at exit;
the final hero integration/performance runs had no such warnings.

`TERMCITY_HERO_COLLISION_PROFILE=1` enables the optional expensive capture-time
query sampler. Do not use that instrumentation when measuring normal input
latency: its repeated sweeps intentionally stall the host. Normal immutable
packets use a spatial grid and local query scratch, support concurrent main/
worker queries, and retain exact original triangles and cached box sweep axes.

### Vertical combat and ladder pursuit

`LadderTraversal.cs` exposes immutable, versioned `LadderLink` records from the
same access/side-ladder and walkway layout used by defenders and rendering.
Hero attachment, mounting/landing progress, grab cooldown and recovery probes
are persisted and copied independently through worker and presentation state.
Automatic grabbing requires movement toward the approach, not passive proximity.
Top entry projects onto the actual landing-to-ladder segment and uses bounded
collision-checked alignment rather than snapping backward to the landing.
Holding forward toward the opening latches `LadderForwardDescent`, so the same
press completes mounting and descends. Release/reverse input, possession changes,
jump-off and load clear this transient input interpretation; worker snapshots
copy it while the input remains live. It is not a new saved control preference.
Occupied top-entry lanes stop safely before mounting and expose a HUD notice.
Normal bottom-entry W-up/S-down and command-mode descent remain unchanged.
Sword attacks freeze climb motion; shield blocking, sprint acceleration and
rolling are unavailable while attached. Removing support enters normal falling.

Enemy elevation is relative to terrain and is resolved through
`SiegeEnemy.WorldFeet`. Use `LadderLink.At(progress, radius)` for larger actors:
the human climb axis can make an Orc's head collide with the tower deck lip.
Navigation, mounting, physics and saved-position validation use the same
radius-aware axis. Rendered hands remain on the actual rungs, not on a shifted
imaginary ladder. Old ground-only enemy saves retain zero elevation.

Awareness, traversal goals, committed attacks and contact eligibility are
separate decisions. A jump does not clear the hero target or restart the combo;
approved baked hammer volumes determine contacts against the hero body.
Vertical pursuit targets body-clear supported melee approach points rather than
requiring the enemy to occupy the smaller hero's exact footprint.
Searches resume across equivalent collision publications, cache proven
connectivity and bound collision work per pass. Occupied ladders/landings wait
without clipping or replacing the saved siege route.

`HeroCombatGeometry.PrepareContactsAsync` shares one immutable resource warm-up
task. The first-person preparation state awaits it without advancing mutable
game state. This moves the measured approximately 414ms cold contact bake out of
the first live hit; it is not a second simulation owner or a hidden latency
fallback. Hero hit batches publish combat revisions immediately, including when
the player pauses between ordinary siege ticks.

Command-mode route planning validates packet-local standing bodies and swept
terrain/road edges. It uses graded road approaches and real bridge decks rather
than padded logical road cells. Unknown distant cells remain logical until
their packet arrives; invalid queued edges replan safely to the same destination.
Recovery similarly prepares the actual candidate neighborhood, allowing a safe
fallback beyond the original rally packet. Unready packets suspend hero
physics/actions without accumulating false fall damage.

Ready collision that overlaps the hero is different from an unready packet.
The controller resolves nearby penetration using the same oriented-box/triangle
separating axes, with bounded displacement and iteration limits. It clears stale
fall velocity before resuming movement, preventing false landing damage after a
geometry overlap. If no nearby clear volume exists, physics waits without
accumulating gravity or spending stamina and the HUD explicitly reports blocked
world geometry rather than claiming collision is still preparing.

Hero collision packets track physical navigation/terrain, established yards,
roads, walls, bridges and artwork changes, not UI-only `MapVersion` changes or
footpath wear. Reuse a safely covered neighborhood across its inner chunk
boundaries; recenter before reaching its outer safety margin. Geometry emission
still visits neighboring owners to find overhangs, but the immutable packet
retains only boxes/triangles whose horizontal bounds intersect its query bounds.
This changes neither collision shapes nor visible artwork.

```bash
godot --audio-driver Dummy --path godot -- --hero-ladder-smoke-test --capture /tmp/hero-ladders.png
godot --audio-driver Dummy --path godot -- --hero-performance-test --load /absolute/hero-enabled-checkpoint.json
godot --headless --audio-driver Dummy --path godot -- --hero-smoke-test --load /absolute/embedded-hero-checkpoint.json
godot --maximized --audio-driver Dummy --path godot -- --hero-peacetime-performance-test --load /absolute/hero-enabled-checkpoint.json
```

`--hero-playground --load` restores the separate playground quicksave without
retrofitting a founder into a non-hero settlement or changing the normal city's
quicksave location.

The explicit peacetime performance mode profiles a saved location without
requiring live enemies. The original `--hero-performance-test` still requires an
active siege; both modes enforce the same latency/frame thresholds and identify
their population, attacker count and rendering dimensions.
Hero performance output samples `bars-peak` while hero control is active,
before leaving control resets the live draw counter. A zero peak means no enemy
health bars passed projection/visibility checks in that fixture and camera;
use the focused hero smoke for the visible-bar assertion. Worker diagnostics
also report navigation time and route-cache hits/misses, which should be
interpreted in light of whether the fixture actually issues navigation work.

The combined scouting diagnostic starts a 24-enemy Debug wave in a deterministic
non-cave-adjacent settlement, waits until a cave scout is emerged and actively
exploring, and requires a visible enemy health bar. It clears a 28x16 exterior
lane and stages one living siege attacker there; the other siege actors and
scout continue their real simulation. The staged attacker holds its lane
waypoint; the scout is not moved. The enemy bar must still pass the normal
camera, collision and occlusion checks:

```bash
godot --verbose --audio-driver Dummy --path godot -- --hero-scouting-performance-test --hero-ranged-loadouts --seed 42
```

Two initial graphical seed-42 runs reached the full 10-second measurement with
one visible health bar, one active scout and peak cave-navigation work of 256
units, but exceeded several budgets. The harness retained pending and collected
input samples from pre-measurement preparation/aiming, allowing a delayed setup
acknowledgement to inflate the measured worst case. It now resets those samples
at the timed-window boundary.

Two subsequent graphical runs passed every budget. Acknowledgement p95/worst
were 30.06/129.25 ms and 28.37/118.57 ms (100/250 ms budgets); frame p95 was
29.09/28.45 ms (33.3 ms); rendered-response p95 was 48.47/47.44 ms (100 ms);
and look p95 was 28.63/28.16 ms (33.3 ms). Both runs drew one enemy health bar,
observed one active scout and recorded 256 units of cave-navigation work. Peak
backlog was 0.107 s (<1 s). End-of-run population was 96; the fixture passed its
100-person precondition before setup. Frame worsts were 128.31/118.44 ms; the
defined frame threshold is p95. The cleanup performance item is complete. The
run also prints the simulation-worker timing associated with the worst
acknowledgement to help diagnose any future outlier.

### Hero ranged loadouts

The starter founder art uses green cloth/hood, broad leather patches, gloves,
bracers/boots and restrained steel in `PerspectiveCity.HeroArtwork.cs`.
Detail boxes and closed shield/blade/arrow prisms are merged into one opaque
vertex-colored mesh per articulated piece and cached across world/first-person
rigs. Only shared lit and unshaded ember materials are added; no node per
stitch/finger/armor plate or external sprite/model assets. The caches are disposed
at renderer teardown. Shield backing/straps, wrapped sword/bow grips and arrow
fletching are original geometry, not new equipment stats or progression.

The visual sword hand now grips the handle behind the guard; its authoritative
blade endpoints and attack timing remain unchanged. First-person sword and
shield arms remain connected using the existing fixed-length limb solver; the
approved immediate-yaw shield correction and world ladder grips are preserved.
Fire bolts use a short merged block-flame trail that grows gently after launch,
without transparency, particle noise, extra dynamic lighting or cloud-style
animation. Projectile radius, damage, mana, range, cooldown and save rules
are unchanged. Armor/equipment progression remains a later milestone.

Native art checks inspect opaque single-surface pieces, green/detail colors,
mesh sharing, canonical blade-tip bounds and bounded unshaded fire trails.
Four close RTS angles verify on-screen head/body picking; first-person
sword/shield/bow/fire and climbing captures were inspected. Graphical full-loop,
ranged/save-load and ladder/roof/top-descent checks pass with clean audio drains.
Final full-loop acknowledgement p95/worst is 18.64/227.37ms (100/250ms budgets).
The populated 103-resident/24-attacker ranged run passes all unchanged budgets:
acknowledgement p95/worst 32.54/189.02ms, rendered response 58.53ms,
frame p95 26.63ms and look p95 26.49ms. This is not mature-city certification.

The possessed founder uses distributed resource panels in `Main.HeroHud.cs`.
Health/stamina are bottom-left, committed equipment/action progress bottom-center,
and mana bottom-right only with fire bolt equipped. Critical status/cues are
top-centered. Command view replaces these with a compact founder summary.
Groups are `TerminalFrame` controls with shared double borders/inset; flat bars
reuse existing progress styling and never consume mouse or keyboard focus.
On narrow maps they stack, using real control minimum heights rather than
shrinking text. Layout/visibility/value setters run only when values change.

Bars read committed `HeroState` and gameplay maxima; no resource state, save
schema, combat rules or smoothing/prediction were added. Action labels separate
minimum bow draw, nocking, remaining fire cooldown, action restrictions and mana
affordability. Low health is labeled below 25%; stamina below the 25-point roll
cost and mana below the bolt cost have explicit LOW labels. Existing sequenced
feedback supplies short nonflashing cues and is baselined across load.

Native ranged HUD validation covers real draw/cast/regeneration, empty/fractional
saved resources, pause/load, recovery and hero-free state. Every visible group
and its content is checked for containment, text clipping, overlap and input
passthrough at normal/narrow sizes and scaled font/sidebar combinations.
Graphical full-loop and ladder checks also validate resource/state HUD behavior.
The populated 103-resident/24-attacker ranged workload passed unchanged budgets:
acknowledgement p95/worst 32.15/148.87ms, rendered response 48.65ms, frame p95
25.01ms and look p95 24.10ms. The separate mature-city latency failures and
intermittent ObjectDB exit warnings were still open at HUD validation time;
the separate shutdown investigation below addresses the reproduced audio leaks.

### Audio shutdown diagnostics

The separate shutdown investigation reproduced an `AudioStreamGeneratorPlayback`
owned by `CityMusic`, plus an `AudioStreamWAV` / `AudioStreamPlaybackWAV` pair
owned by `BattleHorn`. Godot's player `Stop()` queues a mix-thread fade and
subsequent main-thread reference release; stopping immediately before
`SceneTree.Quit()` can leave these server references alive at exit.

Normal quit and initialized smoke success/failure paths now stop all players
and await the retained playback reference counts before quitting. The wait is
bounded at two seconds and reports an error/nonzero exit if server ownership
does not drain. Verbose output includes owner/instance IDs and
`TERMCITY_AUDIO_DRAIN_OK`; this is not a fixed sleep or forced garbage collection.
Resources are still explicitly disposed during scene teardown.

```bash
for test in hero-ranged-smoke-test hero-ladder-smoke-test hero-smoke-test; do
  godot --headless --verbose --audio-driver Dummy --path godot -- "--$test" --seed 42
done
```

After the fix all three seed-42 headless integrations passed without ObjectDB
warnings, including the full-loop battle horn case. Native ranged also passed
without warnings. Initial native ladder/full runs drained audio without warnings
but hit separate ascent/preparation timeouts; those runs were not functional passes.

The native follow-up found that hero diagnostics returned before the focus setup
used by other graphical smokes. An instrumented full-loop run also recorded an
actual focus exit followed by a stalled command-mode wave countdown. Unfocused
gameplay intentionally stops its clock and rejects first-person mouse look;
synthetic frontend input must not assume the native window owns focus.
The shared diagnostic focus handshake now acquires and verifies actual window
focus before input, including after the full-loop's scripted window resizing.
It does not bypass production focus handling or extend gameplay deadlines.
Verbose focus events and timeout messages include frontend input/look, pause,
authoritative tick, worker readiness and rendered-frame readiness.

Both seed-42 graphical ladder/roof and full-loop diagnostics subsequently passed
with captures and again without capture-induced frame delays. Captures were
inspected, including rotated Orc climbing, the actual cottage roof, blue zenith
and narrow HUD. Full-loop acknowledgement p95/worst was 17.26/227.49ms with captures
and 17.00/225.31ms without, against unchanged 100/250ms limits.
All four successful runs exited without ObjectDB warnings. A deliberately
render-disabled native run (`--disable-render-loop --hero-smoke-test`, placing
the Godot option before `--`) still failed the unchanged preparation deadline:
simulation, contacts and geometry were ready but no rendered frame was observed.
Its error exit also drained audio without warnings.

No gameplay or renderer defect was confirmed by this follow-up. The older
uninstrumented recovery/ascent/preparation/sky failures cannot each be uniquely
attributed retrospectively; they did not recur in the bounded focused runs.
External focus interruption remains a diagnostic precondition failure, not
evidence that a longer simulation timeout is needed.

`HeroWeapon` and optional ordered `HeroInput` fields carry loadout and look pitch
through the same worker slices as movement. Bow draw is held state; release is a
one-shot action retained across empty updates and replacement input. Selection
cancels draw but cannot cancel a committed sword swing. Unpossessed local
self-defense remains the original sword behavior.

`CityGame.HeroRanged.cs` owns draw time, mana, cooldowns and bounded projectiles.
Arrows have draw-dependent speed/damage and gravity; fire bolts fly straight and
damage one target, with no blast or persistent fire. Swept projectile volumes use
the canonical triangle/oriented-box collision world; shared actor intersection
helpers select the nearest enemy or friendly blocker. Friendly defenders absorb
shots without damage. Deaths reuse existing original motion with a fire cause.

Ranged loadouts/in-flight shots prepare a five-chunk-wide physical neighborhood
covering the bounded 18-unit range and two-second lifetime, including hero travel.
Sword-only neighborhoods remain smaller. Collision authority is never delegated
to visible meshes, camera predictions or unprepared logical cells.

Loadout, pitch, mana, cooldowns, counters and in-flight projectile state are copied
and persisted with strict validation and isolated arrays. Older hero saves default
to sword/shield and full mana. Loading cancels held draw input; projectiles already
in flight survive. Bounded reusable visual rigs display arrows, a shortbow and
original coarse glowing fire blocks without rebuilding city geometry.

```bash
godot --audio-driver Dummy --path godot -- --hero-ranged-smoke-test --seed 42 --capture /tmp/hero-ranged.png
godot --audio-driver Dummy --path godot -- --hero-performance-test --hero-ranged-loadouts --size large --seed 42
```

The ranged integration drives number/wheel input, real bow release and fire
contacts, mana regeneration and frontend save/load. Ladder integration also
checks the unavailable two-handed bow, one-handed cast pause and original Orc
pursuit. Its roof course waits for a committed upward jump before landing,
rather than mistaking a transient airborne publication for a takeoff.
It also releases forward input before the upper-step edge so queued movement
cannot turn the intended roof takeoff into a fall.

Verification passed 325 coupled tests with one retired skip, plus graphical
ranged combat/save/load, ladder casting, the paid-settlement/subsequent-wave
loop, perspective picking/rotation and garrison checks. First-person bow limbs
use part-local scaling and native checks verify fixed rendered bone lengths.
An unfocused native preparation check also passes: preparation now pumps
zero-time updates even without focus, warming derived state without advancing
the hero. This fixes the preparation timeout observed in the initial mature run.

The final large-map ranged-loadout run (103 residents, 24 attackers) actually
released an arrow and cast a bolt and passed every unchanged timing budget:
acknowledgement p95/worst 33.73/163.97ms, rendered response p95 52.47ms, frame
p95/worst 25.82/129.70ms and look p95 25.80ms. The wider collision neighborhood
uses overlapping half-chunk centers to avoid recapturing on every grid-line
crossing; it published three packets rather than the earlier 13-14. Earlier
switching runs exceeded response/worst-input budgets; those are not reported as
passes. Deliberate 5fps ranged profiling still fails all five timing thresholds.

The separate mature recheck remains a failed performance case: the original
967-resident checkpoint reached 972, prepared in 515.51ms, but acknowledgement
p95/worst 253.59/2173.21ms, rendered response 192.51ms and frame p95 34.75ms
exceeded their 100/250ms, 100ms and 33.3ms limits. Look p95 32.02ms passed.
This is not mature-city certification. Intermittent ObjectDB exit warnings
also remain (one instance in the latest ranged/ladder runs, three in a
garrison/full-loop run); they are not claimed fixed.

### Log-yard optimization baseline

The log-yard reproduction (157 residents, no attackers, maximized 2940x1782
window, 5060x3368 scene with unchanged 8x MSAA) passed all thresholds after the
collision-cache changes. Worst collision preparation fell from 129.22 to 63.66ms,
worst frame from 164.30 to 99.67ms, and worst acknowledgement from 265.87 to
199.62ms. Frame p95 remained approximately 20.44ms; rendered response p95 was
40.76ms. A brief worst-frame hitch remains; this is not a claim of zero stalls
or active-combat certification from a peacetime fixture.

The separate 103-resident/24-attacker large-map siege also passed unchanged
budgets (acknowledgement p95/worst 30.10/148.17ms; frame p95 26.39ms). Graphical
full-loop, ladder/roof and the exact previously embedded save passed. Native
regressions check footpath-only reuse and inner chunk crossings. Deliberate
5fps peacetime profiling still exits nonzero without a success marker.

Hero smoke saves are isolated under `user://smoke/hero`, separate from the
interactive playground. The full encounter diagnostic drives normal victory,
a paid road purchase, physical bridge crossing and the subsequent ordinary wave.
The ladder diagnostic drives climb/sword/load/rebind, an Orc's saved ascent and
supported upper-platform combat, then real step-to-roof jumps. Capture readback
and serialization probes run paused so validation I/O is not counted as combat
input latency.

Performance thresholds produce `PerformanceBudgetExceededException`, a nonzero
exit, and no success marker when exceeded. The deliberately low
`--hero-performance-test --fps 5` case verifies that behavior; headless results
remain distinct from graphical timing. Hit/block/damage/guard-break cues observe
persisted committed counters, baseline on world replacement/load, and respect
sound volume, mute and focus. Ladder and weapon poses preserve shared contact
geometry and fixed limb lengths without changing the approved ground combo.

Follow-up validation passed 308 coupled regressions with one retired test
skipped. Graphical ladder/roof and complete-loop smokes passed, including
frontend mid-climb load, Orc ascent, paid construction and the next normal wave.
The final complete-loop acknowledgement p95/worst was 17.33/221.79ms. Seed-42
graphical perspective, garrison and persistent-residency checks passed. The separate seed-0 diagonal
cut-join fixture also fails with both new caches disabled; it is not established
as a regression from this work.

Final bounded RTS measurements retained the original quality and budgets:

| Case | Retained nodes | Cold preparation | Minimap click-to-render | Road preview | Frame p90 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Large random | 513 | 398.9ms | 159.8ms | 13.2ms | 19.8ms |
| SF | 551 | 964.4ms | 461.2ms | 110.6ms | 60.3ms |

Both node counts still fail the strict 512-node threshold. SF minimap latency
still exceeds 250ms; preview and frame p90 are near their 100ms/60ms limits but
still fail. Each RTS performance run reported one ObjectDB exit warning.
Intermittent one/two-instance exit warnings also occurred on final ladder/full-loop
runs; verbose ladder/garrison repeats exited cleanly, so the warning is not
claimed fixed or conclusively attributed.

The final 103-resident/24-attacker large-map hero benchmark passed every budget:
acknowledgement p95/worst 27.78/211.55ms, rendered response 47.19ms, look 25.88ms,
frame p95 25.97ms, entry preparation 94.85ms and pending time 0.022s at stop.
The deliberate 5fps benchmark failed with exit 1 and no success marker.

The hero-enabled mature checkpoint began with 967 residents and reached 972
during the final run. Frame p95/look passed at 27.99/27.94ms, but acknowledgement
p95/worst 303.05/2051.32ms and rendered response 300.32ms still failed their
100/250ms and 100ms limits. Pending time peaked at 0.303s and ended at 0.117s.
This is a substantial responsiveness limitation, not a near-limit finding.

Profiling fixed repeated ladder graph construction and the approximately 1.9s
main-thread render stall. Presentation copies now retain authoritative warmed
ground-ladder positions instead of rediscovering approaches during wall snapshot
capture; final worst frame fell to 254.41ms. Remaining worker targeting/patrol,
daily work and collision/publication costs require further bounded optimization.
No benchmark thresholds, native rendering quality or geometry were weakened.

## Build and run

### Square world terrain textures

Perspective terrain no longer uses terminal sprite dimensions or the 12x22
terminal cell rasterizer. `WorldTerrainTexture` generates 128x128 RGBA packets
directly for 16x16 logical chunks: eight square texels per cell and broad
four-texel color patches. Terrain shader categories, patch grouping and river
animation use world coordinates; shoreline/flow grids stay independent.
Terminal styling remains intentional for UI only.

Color texture storage across a 480x480 map drops from approximately 309 MiB
to **75 MiB including mipmaps** (about 76% less). Flow/shore textures, meshes,
picking and driver/process costs are additional and explicitly separate.
This change applies to normal perspective rendering as well as opt-in residency;
it does not reduce native panel resolution, MSAA, geometry or building details.
Existing serialized road-coordinate conventions and legacy/overhead compatibility
are not new world-art requirements and are not rewritten as part of this change.
See the [terrain-memory plan](TERRAIN_MEMORY_PLAN.md).

Measured on seed-42 medium full-display overview, using the same
`PersistentScene` policy and 256/128 MiB targets:

| Measure | Previous raster | Square world raster |
| --- | ---: | ---: |
| Measured terrain resource sum | 400,887,632 bytes (868/900 chunks) | 171,185,700 bytes (900/900 chunks) |
| Readiness p90 | 2,396.2ms | 1,210.4ms |
| Second-pass readiness p90 | 1,303.2ms | 736.8ms |
| Ground upload bytes | 370,338,432 | 194,825,312 |
| First-frame p90 | 64.8ms | 71.8ms |

The old resource measurement is a lower bound because not every chunk had been
sampled; it is not a driver allocation total. The square implementation samples
all chunks and is smaller even against that old lower bound. Its roughly 163 MiB
terrain total still exceeds the 128 MiB GPU target before all objects/headroom;
whole-map residency is therefore **not** claimed. The actual route clips to
360 cells on the 480-cell map.

This is one matched before/after run, not a statistical latency guarantee.
The full-overview benchmark still fails strict readiness and node budgets,
and first-frame p90 regressed by about 7ms. Worst readiness was 8,193.4ms.
Native-buffer/terrain continuity and paused-save checks passed; quality settings
were unchanged. Build and 186 focused tests passed, with six retired tests skipped.
Graphical perspective integration passed rotation, zoom, water/shore/road
geometry, picking and model previews; captured hill/river/overview artwork was
inspected. Graphical residency lifecycle also passed native square texture
dimensions, local edits, pressure, map replacement and warm identity checks.
The normal large-map performance smoke passed: cold 298.7ms, frame p90 20.1ms,
actual minimap click-to-render 148.9ms, 279 nodes and preview worst 12.2ms.

The figures above describe the square-raster step. The shared-data/indexed
follow-up below replaces that representation and reports its own results.

#### Shared terrain palette and indexed geometry

Perspective terrain now uses one shared 5x2 RGBA palette, a 16x16 RGBA
category/custom-color texture per chunk, and a 32x32 single-byte variation map.
The five original grass and water tones are generated from the same palette
functions as the square-raster reference. Tests reconstruct every reference
texel exactly from these compact packets. Category and variation textures use
nearest data sampling, not color mipmaps or terminal pixel dimensions; the
existing world-space ripple and shoreline grids remain unchanged.

The medium-map color/category/variation tier occupies **1,843,240 bytes
(about 1.76 MiB)** including the shared palette, versus 75 MiB for the previous
square textures. The roughly 8 MiB of float flow/shore textures remain separate.
Atlas ownership is per renderer, shared by all ground materials and disposed
after them. Chunk ownership and upload/accounting include the variation map;
road-only edits retain unchanged data textures.

Ground, road and bank packets use index buffers when exact attribute sharing
reduces bytes. Position, UV, color and normal are all part of vertex identity:
cliff, material and texture seams are not welded. Prepared picking/road faces
retain their original triangles. Combined pages rebase indices, and native
geometry inspection expands/traverses indices rather than treating vertex arrays
as triangle soup.

The planar 16x16-cell regression has the same 512 triangles with 289 unique
vertices: **73,728 to 20,016 bytes**, approximately 73% smaller. Actual reductions
depend on road cuts, terraces and seams; no universal mesh reduction is claimed.
Native vertex/color/UV/index buffers, packed normals, original triangle order,
seam preservation and page rebase are checked by engine diagnostics.

On the same seed-42 medium full-display overview route, the follow-up measured
roughly **51.6 MB (49.25 MiB) for all 900 chunks' native terrain resources**,
versus 171.2 MB with square textures and unindexed geometry. This includes
terrain/road/bank meshes and chunk data images, not driver allocations or objects.
A separate bounded post-route warm phase confirmed `samples=900/900`,
`resident-terrain=900`, `whole-native-ready=True` and `whole-map-fits` at the
unchanged 128 MiB native target with 32 MiB warming headroom. The shared palette
is counted once in destination-native accounting.

Three overview repeats measured readiness p90 of 128.9/130.8/124.8ms, versus
1,210.4ms in the earlier square-raster trial. Second-pass object payload was
zero; required-owner terrain replacement and object republication counts were
zero. Small 34,832-213,896-byte second-pass terrain payloads were newly warmed
chunks, not regenerated visited owners. The initial follow-up run had zero
second-pass terrain payload as well. Warm completion is reported **after**
timing, not included as a free initial warm-up.

**Remaining failures:** first-frame p90 was 87.1-92.3ms against 60ms, cold worst
readiness was 7.61-7.88 seconds, and the full-overview node check still fails
(up to 1,867 counted nodes). The route remains boundary-clipped. Memory fit and
zero native reuploads are not an all-budgets performance pass; scene/object
publication and rendering costs still require separate work.

Final tests passed 200 focused cases with six retired tests skipped. Graphical
perspective integration passed terrain/river/road/bridge geometry, four rotations,
zoom, picking, previews, stable materials and downstream ripple motion. A sparse
ripple run initially had too few visible samples; the rerun passed the original
threshold without weakening it. Headless/graphical residency diagnostics passed
native palette/data equality, indexed triangle order, hard seams, pressure,
texture-preserving road edits and map replacement. The normal large-map
performance smoke passed: cold 387.1ms, frame p90 18.1ms, minimap click-to-render
158.4ms, 279 nodes and road preview worst 22.0ms. These diagnostic-window
measurements do not substitute for full-display frame budgets.

The [persistent render residency plan](PERSISTENT_RENDER_RESIDENCY_PLAN.md)
describes the residency-first follow-up: measured terrain fit, stable native
building pages and camera/publication continuity. It is not a default-policy
change or a claim that whole-map native residency fits current budgets.

The [growing-medium-city performance plan](MEDIUM_CITY_PERFORMANCE_PLAN.md)
describes the next evidence-driven tuning work. It keeps current defaults
unchanged and gates native upload/overview LOD changes on representative
medium-city measurements.

### Persistent native render residency

Normal perspective rendering now retains unchanged offscreen native terrain until
CPU/native byte pressure requires reclamation, rather than retiring it when it
leaves recent destinations or reaches the diagnostic node-count threshold.
Offscreen terrain stays hidden; this does not draw or proactively upload the
whole map. Object retention and the opt-in persistent-scene renderer are unchanged.
The explicit `Current` cache ablation retains the previous policy; `Tuned` and
normal interactive rendering use pressure-driven terrain retention.

Once an offscreen normal native chunk is installed, optional CPU mesh/texture
replay is released while picking faces and cut metadata remain accounted for.
Nonpersistent draw-page diagnostics still pin the replay their page assembler
requires. CPU replay is trimmed before retiring native destinations. Targets
remain 256 MiB CPU and 128 MiB destination native resources, including objects;
when .NET reports high system memory load, trimming targets temporarily drop to
75% and discretionary warming stops. Visible dependencies remain pinned and
overages stay explicit. Road-only edits retain unchanged visible native textures;
terrain edits and map replacement still invalidate the appropriate resources.

`--persistent-residency-test` also exercises the normal renderer's detached
replay, warm native identity/zero generation and uploads, node-count-only
retention, forced memory reclamation, road/terrain edits and map replacement.
The existing graphical navigation/frame/node budgets are not relaxed.

Pressure-driven validation on the M2: 89 focused tests, build, and graphical
and headless normal/persistent lifecycle checks passed. The graphical perspective
suite without capture also passed, including rotation, zoom, picking, previews,
water activity and road/terrain geometry. The 858-resident fullscreen normal
48-step route preserved the paused save and exact native buffers, with continuous
terrain, zero second-pass terrain uploads and zero required terrain replacements.
Estimated retained CPU/native destination resources were approximately 82/16 MiB
at route end; sampled process peak was approximately 801 MiB. These are different
accounting domains, not interchangeable driver totals.

Performance targets remain unmet: that city's readiness p90 was 683.6ms versus
250ms, first-frame p90 64.6ms versus 60ms, and worst first frame 171.7ms versus
100ms. Active nodes peaked at 504 (512 limit); retained nodes peaked at 702.
Large-random-map frame p90 was 22.8ms, buffered pan worst 1.7ms and cold readiness
364.0ms, but minimap click-to-render was 302.6ms versus 250ms. An initial severe
accounting regression was fixed by caching immutable per-owner metadata sizes
and sampling CPU totals once per retirement pass rather than per candidate.
The capture-enabled perspective check passed geometry, rotation, picking,
road/shore/bridge and normal-zoom water checks, then failed twice at close-zoom
ripple tracking (only two qualifying samples). That separate capture check is
not represented as a pass; its thresholds were not weakened.

The [remaining-stutter investigation](60FPS_PLAN.md#remaining-stutter-investigation-november-8-2026)
separates live frame spikes, worker backlog and paused camera preparation.
Bulk native wall-top submission, unchanged-page bound/count reuse and a
shoreline-only bridge-planning prefilter reduced measured wall costs and daily
bridge planning without changing quality, combat ordering or retention.
Matched 45-second live p95 fell from 38.1ms to approximately 29-30ms. The extended
90-second observation recorded p95 28.3ms, worst 100.3ms and a 6.933s peak backlog;
smoothness and moving-presentation hold targets still fail. Daily growth,
travel repair, analysis and occasional map publication remain measured costs.
The normal fullscreen saved-city route still repeated about 23.8MB of object
uploads and 277MB of path uploads despite zero terrain replacements; readiness
p90 remained 643.6ms versus 250ms. See the investigation for complete validation
results, explicit failures and the isolated `--camera-profile-seconds` diagnostic.

The [November 9 simulation-efficiency follow-up](60FPS_PLAN.md#simulation-efficiency-follow-up-november-9-2026)
removes hot-path closure allocations, shares guard searches, uses integer
navigation-cache keys and pools only temporary travel-repair scratch. Immutable
published route arrays remain separately owned. A fixed-input original-checkpoint
replay retained byte-identical save state while reducing allocation by 49.8%
and runtime by 12.5%. Live 45-second backlog at stop fell from 7.968s to 3.208s;
worst frame fell from 104.1ms to 72.0ms. All changes are normal defaults, with
quality and deterministic ordering preserved. Strict p95 and long-run
moving-presentation hold targets remain unmet; see the report for the measured
limits and validation rather than interpreting these savings as a 60fps claim.

Normal object rendering now adopts the
[stable-slot residency portion](PERSISTENT_RENDER_RESIDENCY_PLAN.md#normal-object-residency-adoption-november-9-2026)
of the persistent candidate, independently of whole-map native terrain warming.
Unchanged instance/roof resources survive camera-only moves, requested spatial
pages control visibility, and byte pressure/local edits/map replacement govern
retirement. CPU owners remain 16 cells; native material pages span 128 world
cells. The budgets remain 256/128 MiB and high-memory-load handling is unchanged.
The fullscreen saved-city return route recorded **zero repeated instance and
roof uploads and zero required-owner republications**, versus 22.1MB repeated
instance uploads and 184 republications before. Path uploads still total about
268MB at that object-only stage; readiness p90 remained approximately 655ms
versus 250ms. Retained-node costs increase: the large-map
performance command measured 169.7ms minimap latency but failed its unchanged
node budget at **513 versus 512**. See the report for active/resident counts,
capture caveats, all validation results and remaining failures.

The [stable path-page follow-up](PERSISTENT_RENDER_RESIDENCY_PLAN.md#stable-path-page-adoption-november-9-2026)
now retains eight-world-cell path owners in 32-world-cell native pages. Complete
owner/dependency margins keep camera-only inputs stable; only changed content
is rebuilt, staged and published. Path packets/native resources are included in
the existing byte budgets and hidden pages are reclaimed under pressure.
The same fullscreen route recorded **zero second-pass path uploads**, total
path transfers of 22.7MB versus 268.1MB, readiness p90 **178.6ms** versus 655.4ms,
and second-pass p90 **54.7ms**. Geometry/reference, native buffers, local edits,
stale workers, pressure, map replacement and graphical artwork checks passed.
Worst readiness, first-frame and node limits still fail; consult the report
rather than treating a passing readiness percentile as an all-budgets pass.

The [residency implementation plan](PERSISTENT_RENDER_RESIDENCY_PLAN.md) is wired
as an isolated whole-map terrain-page/warming candidate beyond the normal
pressure-driven terrain and stable object-slot defaults:

```bash
godot --headless --audio-driver Dummy --path godot -- --persistent-residency-test
godot --audio-driver Dummy --path godot -- --persistent-residency-test
godot --maximized --borderless --audio-driver Dummy --path godot -- --load /absolute/checkpoint.json --recent-region-test --benchmark-zoom normal --cache-experiment PersistentScene
godot --audio-driver Dummy --path godot -- --load /absolute/checkpoint.json --persistent-residency
```

`PersistentTerrain` isolates ground retention; `PersistentScene` also enables
spatial material-pool residency and culling. The interactive flag is Debug-only,
is separate from smoke/LOD options, and retains 256 MiB CPU / 128 MiB destination
GPU targets, native panel quality, supersampling and MSAA.

Installed terrain, road and bank surfaces belong to stable 64-cell native draw
pages, while preparation, dependency stamps and picking remain 16-cell based.
New owners append independent surfaces to existing meshes; pure visibility
changes do not reupload them. Changes or pressure rebuild only affected pages,
with the complete replacement mounted before old native page resources retire.
The 64-cell draw boundary addresses the node population exposed by earlier
32-cell paging/overview experiments; it does not enlarge generation chunks.

Offscreen complete CPU mesh/texture replay packets can be discarded; compact
native ownership retains the picking faces and terrain-cut metadata still
required by the game. Current-view dependencies stay available. GPU surfaces
provide replay for unchanged page members on a real membership/edit rebuild.
Terrain/flow/shore textures survive road-only edits when their terrain epoch is
unchanged. Vertex positions and UVs are checked exactly, colors retain the
existing packing tolerance, and re-encoded native normals allow 0.001 vector
error for Godot's packed-normal round trip.

Building material pools are spatially paged for all materials, with 64-instance
initial capacity rather than allocating 1,024 slots for every small textured
pool. Valid resident owner slots survive camera changes; free ranges from real
removal are coalesced/reused without relocating other owners. Reused slots are
staged in CPU backing data and published atomically with completed roof/zone
geometry, not made visible partway through upload. Pressure retires offscreen
pages, rather than compacting the whole city during navigation.

Background publication keeps 32 MiB native warming headroom and yields to
visible ground, required objects/paths and the one-second camera-motion
cooldown. CPU replay trimming precedes native retirement, so optional managed
data does not force avoidable native eviction.

`TERMCITY_PERSISTENT_RESIDENCY` reports measured terrain samples/cost, native
readiness, CPU replay/metadata, targets and active versus resident node counts.
If the measured lower bound already exceeds the target, it reports
`regional-budget`; unsampled maps are not assumed to fit. The old 480-resident
node heuristic does not retire the isolated persistent tier, but benchmark
512-node criteria are unchanged and failures remain explicit.

The 80x64 lifecycle fixture completely warms its 20 chunks at approximately
11.3 MiB native ground cost. Graphical and headless tests assert zero terrain
generation/upload/page replacement on warm navigation and rotation/zoom,
native object return identity, direct roof picking, no empty projected native
terrain samples on the next draw, exact buffers, road texture reuse, local
terrain/building edits, steady-state slot reuse, forced pressure reclamation,
map replacement and return to the normal renderer.

Medium and larger maps do **not** generally fit whole-map residency in the
current 128 MiB target. Regional working sets can eliminate second-pass uploads
without eliminating cold preparation, simulation or frame costs. Cold navigation
is still progressive; off-map background is legitimate, and no coarse-terrain
fallback or frozen old-destination picture is silently substituted.

Matched full-display normal-zoom trials at unchanged targets produced these
median results (three separate runs per policy/save):

| Save / policy | Full readiness p90 | Second-pass readiness p90 | First draw p90 | Second-pass terrain / object upload bytes |
| --- | ---: | ---: | ---: | ---: |
| Beginning / Tuned | 89.1ms | 80.0ms | 54.2ms | 68,408,672 / 16,426,128 |
| Beginning / PersistentScene | 150.2ms | 59.0ms | 62.3ms | 0 / 0 |
| 858 residents / Tuned | 703.7ms | 680.5ms | 61.7ms | 74,638,976 / 22,753,760 |
| 858 residents / PersistentScene | 721.9ms | 721.9ms | 79.2ms | 0 / 0 |

The native-reuse requirement passes in these regional return routes. Beginning
warm-return readiness improves about 26%, but first-pass/full-route readiness
and frame latency regress; the populated save still spends substantial time
outside native upload. **The candidate is not promoted to normal defaults.**
It does not meet the plan's 30% affected-readiness and no-regression gates, nor
all existing absolute budgets. Zero uploads must not be represented as zero
camera/simulation/footpath work.

Initial large-random and TOP normal routes also eliminated second-pass terrain
and object upload bytes, with first-pass readiness still over target. The
full-overview medium visible set alone exceeds the 128 MiB target, so whole-map
retention cannot be promised. Such cases retain explicit pinned-visible overage
and performance/node failures instead of discarding visible geometry or lowering
quality. Their detailed measurements are diagnostic limits, not acceptance
passes.

Final regression checks with incremental surface append, compact initial pools
and camera cooldown completed without native-geometry or paused-save failures:

| Diagnostic | Readiness p90 / worst | First draw or frame p90 | Repeated terrain / object bytes |
| --- | ---: | ---: | ---: |
| Large random, normal local route | 106.7 / 222.9ms | first draw 66.8ms | 0 / 0 |
| TOP, normal local route | 428.7 / 630.3ms | first draw 129.3ms | 0 / 0 |
| Medium beginning, full overview local route | 2,395.5 / 8,091.6ms | first draw 69.0ms | 164,305,984 / 9,710,592 |
| 858 residents, live normal minimap traversal | 3,881.0 / 7,996.6ms | frame 133.8ms | not a repeated local route |

The overview is a pressure case, not a fit case: active/resident scene nodes
reached 1,850 and all strict readiness/frame/node failures remain reported.
The live minimap run completed 24 jumps but remains substantially over budget.
These broader-case findings are additional reasons to keep the architecture
opt-in rather than claiming a general scrolling-speed improvement.

Final validation: build succeeded without warnings/errors; 174 focused tests
passed and six retired tests remained skipped. Both independent terrain and
combined-scene lifecycle diagnostics passed, including actual rendered
next-frame continuity and steady-state edit range reuse. The normal large-map
performance smoke also passed: 279 nodes, cold 335.0ms, selection/picking 0.1ms,
buffered pan 1.5ms, frame p90 22.6ms, actual minimap click-to-render 178.1ms and
road preview worst 14.6ms. These default diagnostic-window results do not turn
the opt-in full-display failures into passes.

### Medium growth checkpoint tools

Generate ordinary-rule medium settlement progression headlessly:

```bash
godot --headless --audio-driver Dummy --path godot -- --size medium --seed 42 --generate-medium-checkpoints /absolute/new/checkpoint-directory
```

The generator uses normal founding, construction, gates, connected expansion,
tax controls, service provision, combat, recruitment and daily simulation.
It does not inject households, gold, happiness or service capacity. Generation
is bounded at 7,280 additional days or ten minutes; missing population targets
are recorded explicitly in `manifest.json` and return exit code 2. Existing
output directories with contents are rejected. Intermediate milestones are
saved as well as the requested 10K/25K/50K targets when reached.

Generation can resume from an explicit owned checkpoint using `--load <file>`.
It creates a new output directory and preserves the source snapshot.

Region and minimap diagnostics now accept explicit read-only saved checkpoints;
implicit quick-save loading remains rejected. Isolate zooms in separate
processes to begin every comparison from the same saved simulation state:

```bash
godot --audio-driver Dummy --path godot -- --load /absolute/checkpoint.json --recent-region-test --benchmark-zoom overview --cache-experiment Tuned
godot --audio-driver Dummy --path godot -- --load /absolute/checkpoint.json --minimap-traversal-test --benchmark-zoom normal --benchmark-speed Medium --cache-experiment Tuned
```

`--benchmark-speed` accepts Slow/Medium/Fast and sets the starting live-half
speed; ordinary wave-driven speed changes are retained and reported.
Diagnostics report p95, actual/clipped local travel, required-owner resource
replacements, whole-buffer/per-instance writes, pool growth/compaction,
capacity/live/unused slots, and separate roof/path upload byte estimates.
Legacy instance-upload byte counters retain their original meaning.

See the [medium-city execution report](MEDIUM_CITY_BENCHMARK_RESULTS.md) for
actual population coverage, baseline measurements, paired upload/LOD trials,
garrison search findings and explicit failures. Native macOS fullscreen
transitions could roll back the requested size, so these diagnostics now use
a full-display borderless maximized window and validate its physical dimensions
throughout sampling. Native panel sizing, supersampling and MSAA are unchanged;
normal gameplay window behavior is untouched.

### TOP minimum-spec baseline and recent-region experiments

Use `--size TOP --seed 42` for the current top-end **player-scale** baseline.
SF remains a legacy stress fixture, not the supported top-end settlement target.
The minimum-spec reference workstation is an Apple M2 with **8 GiB unified memory**.
TOP is a persistent named 640x640 scenario with exactly 100,000 residents,
2,084 tenement households, ordinary services producing happiness 69.1 (Content),
160 intact reinforced wall components, four gates, mounted defenses and 64
garrison defenders. Its mature state is authored, not a simulated growth
playthrough. Terrain outside its cleared urban/defense collar remains seeded.
Population, contentment, enclosure, model scale, wall health and garrisons are
tested through ordinary save/load; F5 saves an interactive instance normally.

```bash
dotnet build TermCity.slnx
godot --audio-driver Dummy --path godot -- --size TOP --seed 42 --recent-region-test --cache-experiment Tuned
godot --audio-driver Dummy --path godot -- --size TOP --seed 42 --recent-region-test --cache-experiment LargerBudgets
godot --audio-driver Dummy --path godot -- --size TOP --seed 42 --recent-region-test --cache-experiment RecentRegionLod
godot --audio-driver Dummy --path godot -- --size TOP --seed 42 --recent-region-test --cache-experiment RecentRegionPagedLodLarge
godot --audio-driver Dummy --path godot -- --size TOP --seed 42 --minimap-traversal-test --cache-experiment RecentRegionPagedLodLarge
```

The recent-region diagnostic pauses simulation and performs 48 camera steps at
each of normal and maximum overview zoom: two screens out and back, twice.
It measures first completed draw, full readiness, second-pass uploads/builds,
active versus retained nodes, accounted cache bytes and sampled process memory.
Native buffers, overlapping terrain publication and paused saves are checked.
The viewport is genuinely fullscreen: 2940x1846 window, 2530x1748 native map
panel, 5060x3496 render target and 8x MSAA. At overview, the requested 772-cell
travel exceeds the 640-cell map and **clips at the boundary**; this is not a
successful unrestricted two-screen overview traversal.

Initial matched TOP sweeps, before the final dry collar and page corrections:

| Policy | CPU/GPU MiB | Normal readiness p90 | Overview readiness p90 | Second-pass terrain uploads, normal/overview | Second-pass object builds, overview |
| --- | ---: | ---: | ---: | ---: | ---: |
| Tuned | 256/128 | 378ms | 12,188ms | 210 / 896 | 750 |
| LargerBudgets, unchanged policy | 512/384 | 286ms | 11,182ms | 210 / 896 | 427 |
| Protected recent region | 512/384 | 210ms | 11,562ms | 58 / 744 | 533 |
| Protected region + overview LOD | 512/384 | 264ms | 3,605ms | 58 / 668 | 0 |

**Larger allowances alone did not eliminate reloads.** Policy retirement and
overview geometry/terrain working-set size matter independently of byte caps.
Terrain upload counts include buffered/halo chunks; they are not counts of
unique visible cells. LOD removes fine house/workplace/tree details only at
maximum overview; services, foundations, picking and construction previews
remain detailed.

All new policies remain **diagnostic-only**. Normal gameplay retains 256 MiB CPU,
128 MiB destination GPU, the 1/2-chunk halo, immediate camera presentation and
the existing renderer. `RecentRegion` and `RecentRegionLod` use 512/384 MiB.
`RecentRegionPagedLod` additionally uses stable 32-cell terrain draw pages;
`RecentRegionPagedLodLarge` uses 64-cell pages and 768/512 MiB. Both preserve
16-cell preparation, invalidation and picking. Page membership survives pure
visibility changes. Stable-page eviction groups offscreen owners and replaces
the affected page before testing pressure again, avoiding over-eviction caused
by counting retired owners' still-published page buffers. Validated pages are
still disposed normally; validation never changes their resource lifecycle.

Recent-region bounds include the terrain exit halo and use **unclipped projected
viewport dimensions** for the three-screen allowance. Reaching a map edge must
not shrink the allowance and reset the return route. Byte pressure can still
evict a route, and farther navigation/zoom changes reset its protection.
The diagnostic disables the 480-resident-node heuristic, not the unchanged
512-active-node acceptance criterion.

Cache targets exclude render targets, driver allocations, simulation snapshots,
temporary preparation and GC headroom. On this unified-memory machine, do not
add managed heap, driver-video and working-set counters as though they were
independent physical allocations. Sampled working set alone also understates
memory pressure when macOS compresses or pages memory. Larger targets are not
a total-process memory guarantee or evidence that an 8 GiB device can afford
unlimited residency.

After stable-page eviction and revisit-bound corrections, the final
768/512 MiB, 64-cell-page TOP route measured:

| Zoom | Readiness p90 / worst | First draw p90 / worst | Repeat terrain uploads | Repeat object builds | Maximum active / resident nodes |
| --- | ---: | ---: | ---: | ---: | ---: |
| Normal | 194.5 / 553.0ms | 81.8 / 172.3ms | 0 | 12 | 111 / 148 |
| Maximum overview | 191.3 / 5,072.4ms | 118.4 / 205.5ms | 0 | 11 | 461 / 603 |

This eliminates second-pass terrain uploads in this route, not all object
regeneration or cold loading. Accounted native/CPU byte diagnostics distinguish
the protected route from other warmed data. At the route's final return,
protected normal-region packets accounted for **136 MiB CPU / 97 MiB native**;
the boundary-clipped overview region accounted for **480 MiB CPU / 487 MiB
native**. Total accounted CPU caches were 196/552 MiB respectively, and
destination-native allocations were 97/487 MiB. These are endpoint costs, not
allocation peaks or an extrapolation from SF. Sampled process peaks were
900 MiB normal and 593 MiB overview, but are **not** total allocation peaks.
The overview endpoint's managed heap was approximately 2.8 GiB and the driver
reported approximately 1.2 GiB video allocations, demonstrating why nominal
cache targets and a compressed working-set sample are insufficient for
minimum-spec capacity planning.
Exact native terrain/road/bank buffers, continuous overlapping terrain, paused
save preservation, directly picked overview roofs/overhangs, detailed previews
and detailed/overview/detailed cache returns passed. The transition fixture uses
four building orientations and validates the selected page configuration.

**Failed performance checks:** worst readiness must remain below 250ms, first
draw p90 below 60ms and worst below 100ms. These runs fail all three thresholds;
the 512-active-node threshold passes despite 603 retained overview nodes.
The large cold-overview tail is substantial, not a near-limit finding. Neither
the threshold nor supersampling/MSAA has been relaxed. Earlier corrected-page
live minimap traversal also stalled at overview jump 19 with pending footpaths,
after normal 24-jump readiness p90 of 2,546ms and worst frame of 3,021ms.
The final unclipped-route configuration completed all 24 normal minimap jumps
with response p90 92.1ms, readiness p90 2,413.8ms, worst readiness 3,862.1ms
and worst frame 3,003.4ms. Live simulation advanced 0.98 days. Its overview
run stalled at jump 15, again with pending footpaths and no pending ground or
object work; no overview 24-jump aggregate is claimed.
Therefore this configuration is not yet a certified minimum-spec gameplay
default. Further work should address live footpath publication/simulation
pressure and large destination object-buffer uploads rather than merely
increasing the retention ceiling again.

Pre-publication-fix verification: build succeeded with no warnings/errors; 168 focused tests
passed and six retired glyph/painted-road tests remained explicitly skipped.
Graphical perspective integration passed camera rotation/zoom/picking,
construction previews, original terrain/road geometry and submenu models.
The existing large random-map performance smoke passed: 279 nodes, cold
318.2ms, selection 0.1ms, buffered pan 1.3ms, picking 0.1ms, frame p90 18.0ms,
actual minimap click-to-render 178.7ms and road preview worst 12.6ms.
These small diagnostic-window results do not certify fullscreen TOP.
The separate large-map headless integration smoke failed its Oil cauldron
menu assertion: an expected Effect row was absent. That menu behavior is
outside the TOP/cache changes and is not represented as passing.

#### Live footpath publication follow-up

The pending-footpath stall was reproduced deterministically: queue a newer
wear update before a completed worker publishes, and continue doing so while
its buffers upload. Revision-only cancellation discarded every superseded
worker/upload, so a live city could never publish a complete destination.

Footpath work now carries an immutable publication context: map identity,
navigation and terrain versions, viewport bounds, terrain/depth treatment and
road-rendering mode. A completed snapshot may publish while newer **compatible
wear updates** are coalesced behind it. Map/camera, terrain, navigation, style,
road-mode changes and removal of all paths still cancel obsolete work.
There remains only one active worker/upload and one latest queued request.
Paused inspection awaits the latest revision and still compares exact geometry;
live destination readiness awaits a complete matching-context publication, not
quiescence of optional wear refreshes. No simulation ticks are paused or skipped
to attain readiness. Diagnostics distinguish required work from background
refresh and count completed footpath publications.

```bash
godot --headless --audio-driver Dummy --path godot -- --size small --seed 42 --footpath-art-smoke-test
godot --headless --audio-driver Dummy --path godot -- --size TOP --seed 42 --footpath-art-smoke-test
```

The first command verifies exact dirt vertices, normals, UVs, road joins,
doorway picking and cache returns, plus coalesced publication and invalidation
regressions. The same new publication regression **failed with the old
revision-only rule and passed with the context rule**. TOP mode exercises
24 destination changes at each zoom, actual journey-generated dirt, daily
simulation updates and exact native terrain/object/page buffers at a
2530x1748 logical map panel. It is a functional check, **not** a rendered-frame
or latency benchmark; its headless results must not replace the fullscreen
minimap thresholds above.

The isolated TOP functional run completed all 48 changes: normal zoom published
6,588 dirt triangles with 26 completed meshes and simulation day 2.96; overview
published 476,115 triangles with 52 completed meshes and simulation day 11.00.
Native buffer and publication/invalidation checks passed at both zooms.

The publication fix was first built and tested in an isolated session workspace,
leaving the existing TOP preview and its loaded binaries unchanged. The final
workspace Debug build and 169 focused tests pass (six retired tests skipped).
Graphical footpath integration also passes the coalescing/invalidation regression,
exact cached/fresh dirt geometry, rotation/zoom, doorway picking, road joins,
material/shadow checks and model previews. Final TOP captures at both zooms were
inspected.

After restarting the owned preview, the **post-fix fullscreen minimap run completed
all 24 jumps at both zooms**, including live simulation. Unlike the earlier
stalled runs, it produced complete aggregates:

| Zoom | Response p90 | Readiness p90 / worst | Frame p90 / worst | Live-half simulation days |
| --- | ---: | ---: | ---: | ---: |
| Normal | 92.5ms | 2,536.5 / 3,934.3ms | 59.5 / 3,033.3ms | 0.923 |
| Maximum overview | 350.7ms | 12,537.8 / 15,350.2ms | 75.8 / 2,383.8ms | 20.173 |

The stall is fixed; the **performance budget is not met**. Distant minimap jumps
are not interchangeable with the zero-repeat-terrain local revisit route.
Normal frame p90 passes 60ms, but readiness and worst frames fail; overview also
fails frame p90. The original traversal's 512-total-scene-node check remains
unchanged and also fails on retained overview destinations (up to 625 nodes).
Do not substitute the local route's separate active-node criterion to turn this
into a pass. The overview sampled process peak was approximately 2.36 GiB.
No resolution, MSAA, latency threshold or simulation rate was reduced.

Detailed/overview/detailed cache returns, four building orientations, roof
picking, full-detail previews and paused-save preservation passed after the
completed traversal. New cache/LOD/page policies remain diagnostic-only, with
normal 256/128 MiB defaults unchanged. Further performance work should focus on
destination native object-buffer upload volume and cold full-overview preparation;
larger byte limits alone are not the recommendation.

### Camera responsiveness diagnostics

Use the live camera benchmark to distinguish camera input cost from simulation,
HUD, terrain, building and footpath work:

```bash
dotnet build TermCity.slnx
godot --path godot -- --size medium --seed 42 --debug-siege --camera-performance-test --capture /tmp/camera-siege.png
godot --path godot -- --size large --seed 42 --camera-performance-test
godot --path godot -- --size SF --seed 42 --camera-performance-test
```

The same command supports small/medium/large random maps, SF/LA/SD/CHI/STL,
and custom dimensions. It drives actual input and checks left/middle dragging,
keyboard/edge scrolling, trackpad pan/pinch, wheel/key zoom, rotation/tilt,
minimap click/drag, placement preservation, off-map rejection, narrow terminal
controls and overhead navigation. Live runs include all three time speeds,
daily/weekly updates and combat in siege fixtures. A separate wide drag crosses
the buffered scene boundary.

`TERMCITY_CAMERA_SAMPLE` reports p50/p90/p95/p99, worst whole-frame and
input-to-render time, input-handler cost, simulation/HUD costs, frames above
50/100ms, static rebuilds and path-only rebuilds. Whole-frame measurements include
the interval between completed draws; input-to-render starts at the input event.
The benchmark uses normal rendered frames, not forced extra draws during sampling.
Its watchdog fails explicitly if drawing stops. This diagnostic mode keeps its
scripted clock/input active when its window loses focus; normal gameplay retains
the existing focus suspension behavior.

Budgets remain 60ms frame p90, 100ms worst frame/input-to-render, and 50ms input
handling. Existing perspective, minimap and road-preview budgets are unchanged.
Native panel sizing, 2x supersampling and 8x MSAA are asserted, not reduced to
improve benchmark results.

Camera drags update the planar camera immediately but defer repeated scene
reconciliation to drawing. Perspective mode prepares viewport dimensions without
sampling unused terminal glyph cells. Camera changes refresh zoom/minimap controls
without rebuilding the full sidebar; simulation notifications coalesce into one
HUD refresh per frame. Service coverage is calculated and memoized on demand from
immutable dispatch data, and pollution patches are reused without changing their
original clamping/order semantics.

Navigation, path artwork and analysis have separate invalidation signals. Daily
service-age/clock changes do not invalidate unchanged map artwork; active analysis
overlays still refresh. Persistent journeys, road targets and directed terrain/road
footsteps are cached with their relevant invalidation conditions. Compacted-path
cost updates first try sparse exact relaxation, then fall back to exact shortest-
path-tree repair for a larger influence region. These optimizations do not add a
travel radius cutoff, skip simulation steps or pause during camera interaction.

Path layouts retain exact visible polygons with a two-cell neighborhood.
House-yard decisions still run in global owner order, but use lazily built local
path layouts. Static building/terrain buffers remain retained when only paths
change. Footpath relief, normal/UV generation and indexed vertex buffers run on a
bounded worker using captured managed geometry; Godot mesh/resource creation and
swapping remain on the main thread. Only one job runs per view and newer requests
coalesce. The previous complete path mesh remains visible until replacement.
Geometry inspection/captures await pending work. Roof and dirt uploads use bulk
arrays while preserving authored triangles, normals, UVs and picking.

Map objects use retained 16-cell ownership chunks. A building's anchor owns its
complete footprint, roof, overhangs, entrance and yard; viewport requests also
include owners whose geometry crosses into view. Local dependency stamps include
terrain, roads, features, zones, footprints, rotations and yards. Global version
changes trigger validation, not unconditional regeneration of unchanged chunks.
CPU retention is byte-budgeted, not limited to 256 chunks. See
[whole-map CPU retention](#whole-map-cpu-retention) for accounting, warming,
eviction and the current measurements. Buffered neighbors are CPU-prefetched
after visible requests, without delaying visible-scene readiness or uploading
offscreen objects; the direction of travel biases neighboring requests.

Artwork emission is cooperative on the main thread; at most two immutable
payloads concurrently prepare picking groups, encoded instances and roof/dirt vertex arrays on
workers. Scene/resource operations remain on the main thread. Upload/preparation
uses a frame-aware 4-20ms host budget targeting a 50ms frame, rather than a single
whole-window object rebuild. Complete chunks publish their draw and picking data
together; an old complete chunk remains active until its replacement is ready.
Unpresented occupied plots reject inspection/placement with a loading message,
while perspective dragging remains available.

Colored instances use bounded 64-cell material pages; textured groups remain
shared, and roofs, entrance dirt and zones use 32-cell multi-surface pages.
Large writes upload an affected material page, not just its newly reserved slots.
`ObjectUploadBytes` includes those full-page instance transfers, capacity changes,
compaction and retirement; it excludes roof/zone meshes and textures. Logical
instance counts alone are not GPU bandwidth.
Whole roof pages remain pinned together to keep draw/picking publication atomic.
Obsolete native pools, canceled zone resources and offscreen supporting terrain
chunks are retired with their caches. Existing rendering/performance budgets are
unchanged.

Cold camera terrain/road chunks prepare managed vertex packets against an
isolated snapshot. Visible chunks are prioritized; buffered neighbors publish
under a 4ms mounting budget instead of holding viewport readiness behind the
entire lookahead window. GPU meshes and terrain textures stay on the main
thread. Ground epochs track terrain, road geometry and active overlays, not
unrelated building/service updates. A pending zoom remains dirty until its
replacement window is actually installed.

Path workers emit bounded indexed pages (16,384 vertices / 49,152 indices).
Uploads stage invisibly under a 4ms budget, retaining the old complete dirt mesh
until all replacement pages are ready. Stale pages are discarded. Path captures
use the visible viewport's padded ground data, including prepared terrain
packets, rather than waiting for offscreen lookahead. A camera moving beyond
the retained path capture refreshes paths without rebuilding the city.

### Whole-map CPU retention

The renderer progressively prepares the whole map **when affordable**, not the
whole GPU scene. Object ownership progresses through preparing, CPU-ready,
GPU-staging and published states. Retirement returns a published object to
CPU-ready; eviction removes its retained packet. CPU-ready objects contain
managed instances, roofs, zone vertices, picking groups, highlights and entrances,
not `SurfaceTool`, mesh or node resources. Foundations, yards and door approaches
sample retained ground triangles without uploading offscreen terrain. Complete
draw and picking data still publish atomically; queued objects remain unpickable.

The default retained-CPU target is **256 MiB**, with **32 MiB of preparation
headroom** before discretionary warming stops. Accounting includes object and
terrain/road packet arrays, list capacity, picking and zone geometry, building
replay data, estimated shared terrain/road/ownership dependencies, and CPU instance
upload backing arrays. Managed terrain/flow/shore texture packets are included
in this budget too. Shared ground picking arrays are counted once. Complete
streamed objects already own their encoded geometry, so streaming does not also
retain duplicate per-building replay copies. Allocation headers, dictionaries
and derived geometry are estimates, not an allocator-level measurement.

This target was selected on an 8 GiB Apple Silicon workstation using collected
managed-heap and process measurements as well as geometry accounting, **not**
encoded-instance bytes alone. A fully warm 480x480 random map accounted for
approximately 147 MiB before texture-packet caching and had a 338 MiB collected managed heap; dense scenarios
reached approximately 409-496 MiB collected heaps while retaining useful subsets.
The remaining heap includes simulation state, managed Godot wrappers and shared
runtime data. The original 192 MiB accounting target left substantial system headroom
rather than assuming every dense map should fit. It is not a process-memory cap.
CPU and GPU allocations compete for unified memory on Apple Silicon.

The CPU target was temporarily raised to 256 MiB for a retention benchmark, leaving
the 96 MiB destination-GPU target, node ceiling and 32 MiB preparation reserve
unchanged. That experiment stopped discretionary warming around 224 MiB of accounted
CPU data, or earlier under system memory pressure. Measurements below retain
their original budgets; they are not retrospective 256 MiB results.
The seed-42 graphical Large cache rerun passed with a reported budget of
268,435,456 bytes: 343/1,600 ownership chunks retained, approximately 224 MiB
accounted CPU data, 365 MiB collected managed heap and 498 MiB sampled peak
process working set. Warm minimap jumps measured 38-54ms. The artificial
one-byte pressure check preserved pinned data and passed without a background
preparation/eviction loop. This is a historical experiment, not a controlled
192-versus-256 MiB speed comparison.

The current CPU/destination-GPU targets are 256/128 MiB. The CPU target was
raised again after the independent 192/128 MiB native-retention experiment.
The 32 MiB preparation reserve and 480-node soft retention ceiling are unchanged.
CPU warming stops around 224 MiB of accounted data, or earlier under memory pressure. Historical results
below retain their original budgets; raising the GPU target does not change them.
The preceding seed-42 graphical Large minimap rerun passed with CPU/GPU targets of
201,326,592/134,217,728 bytes. Warm home/away returns measured 18/26ms with no
visible-destination regeneration or reupload. Frozen-frame, keyboard/picking,
latest-only publication, running-simulation and artificial one-byte GPU-pressure
checks passed. The two destinations occupied approximately 48 MiB of native
cache, below both the old and new GPU targets; this run verifies correctness,
not a demonstrated speedup from the larger allowance.

The subsequent 256/128 MiB graphical Large minimap rerun passed with the expected
268,435,456/134,217,728-byte targets. Warm home/away returns measured 23/21ms,
with no visible-destination regeneration or reupload; frozen presentation,
running-simulation, keyboard/picking and GPU-pressure checks passed. This confirms
the combined targets work, not that they improve latency for destinations that
already fit within smaller budgets.

Visible objects, whole published roof pages, current ground and active preparation
dependencies are pinned. Optional building/ground-builder replay caches are
released first under pressure; unpinned far data is evicted by LRU before nearby
data. If pins exceed the target, they remain correct, warming stops, and
`pinned-overage` reports the excess. Background scheduling also stops at
85% of the runtime's high-memory-load threshold. A visited set prevents repeatedly
preparing and evicting background regions within one artwork version.

The deduplicated object queue prioritizes visible work, directional buffered
neighbors and retained camera destinations before a progressive ownership-grid
sweep. Camera changes abandon unfinished distant artwork between cooperative
steps. Building/yard ownership is indexed once per relevant version, rather than
scanning every building for every background chunk. The existing two-encoding-job
limit and frame-aware 4-20ms host budget remain. Background object preparation
needs no simulation snapshot. Cold camera ground uses consistent snapshot batches
of at most 32 packets; cancellation is checked between packets so a distant batch
can yield to a new visible request. Native operations remain on the main thread.

Ground packets survive camera-window changes. Terrain/road/style/overlay epochs
validate their local dependency hashes; unchanged packets survive unrelated
changes. Object hashes retain local building, rotation, yard, terrain, road and
path dependencies. Simulation analysis clocks do not invalidate static objects
when no analysis overlay is active. New-map work is isolated; map swaps reject
old work, mode changes cancel ground preparation, and shutdown drains workers and
releases retained ownership. Pending object encoding is revalidated before
publication after a mode change.

GPU residency remains separate: only required object chunks upload, with existing
bounded material pages. The **128 MiB destination-GPU target** covers retained
instance capacities, roof/zone vertices, ground meshes and native terrain/flow/
shore textures (including estimated terrain mipmaps). Unpinned destinations retire
by LRU, with priority for the last populated view; that priority is not a permanent
pin. Whole 64-cell instance pages retire together, with one full-page rewrite
per affected pool. A 480-node soft retention ceiling leaves headroom under the
existing 512-node benchmark; required data remains correct if pins exceed limits.
CPU packets remain reusable after native retirement. The current/staging view,
whole required material pages and ground dependencies stay pinned; overage is
explicit. `driver-video` reports Godot's available renderer telemetry,
which also includes render targets and other resources; it is zero under the
headless dummy renderer. `upload-backing`, estimated GPU bytes, in-flight snapshot
allocations/reserves, collected heap and process working set are separate values;
do not sum overlapping metrics into a supposed exact total.

Reproduce the cache diagnostics with a Debug build:

```bash
dotnet build TermCity.slnx
godot --path godot -- --size 80x48 --seed 42 --whole-map-cache-test --capture /tmp/cache.png
godot --path godot -- --size small --seed 42 --whole-map-cache-test
godot --path godot -- --size medium --seed 42 --whole-map-cache-test
godot --path godot -- --size large --seed 42 --whole-map-cache-test
godot --path godot -- --size SF --seed 42 --whole-map-cache-test
```

Use the same command with LA/SD/CHI/STL. `--headless` is useful for managed
geometry/lifecycle checks, but explicitly skips native buffer readback and cannot
validate GPU latency, frame budgets or captures. The cache smoke standardizes its
window to 960x800, exercises actual minimap input and awaits visible uploads,
picking and a rendered frame. It checks memory-pressure suspension/no churn,
exact retained/fresh ground packets, every-region reuse on the 80x48 fixture,
local invalidation, overlays, unchanged serialized state, load/map replacement,
mode transitions and disposal. Existing performance smoke thresholds are unchanged.

Initial November 2026 seed-42 **headless CPU diagnostic** measurements (MiB rounded,
before terrain texture packets and recent-destination GPU retention):

| Fixture | Retained ownership chunks | Accounted CPU | Collected managed heap | Cold jump worst | Warm jump worst |
|---|---:|---:|---:|---:|---:|
| 80x48 | 15/15 | 8 | 27 | 45ms | 11ms |
| Small 320x320 | 400/400 | 88 | 189 | 334ms | 126ms |
| Medium 480x480 | 900/900 | 147 | 338 | 385ms | 106ms |
| Large 640x640 | 944/1600 | 160 | 379 | 255ms | 88ms |
| SF 640x384 | 130/960 | 160 | 409 | 530ms | 149ms |
| LA 640x384 | 129/960 | 161 | 409 | 891ms | 205ms |
| SD 640x384 | 198/960 | 161 | 437 | 1,127ms | 238ms |
| CHI 640x384 | 78/960 | 185 | 492 | 1,146ms | 439ms |
| STL 640x384 | 48/960 | 184 | 496 | 1,646ms | 546ms |

These are not graphical budget passes or peak-memory claims. They demonstrate
full retention on affordable maps and pressure-limited subsets on dense maps.
Preparation after the cold jumps took approximately 11.3s for Small (283 new
chunks), 28.1s for Medium (774), and 28.8s for Large (840 before suspension).
Process working-set samples at warm readiness ranged from approximately 239 MiB
to 648 MiB and are affected by macOS memory compression. Transient/driver peaks
can be higher. A deliberately one-byte target preserves pinned data, explicitly
reports overage, and performs no repeated background builds.

Graphical checks validated exact native instance transforms/colors and cached
picking on the 80x48 fixture, with 15/15 regions reused without regeneration.
Cold/warm minimap readiness was 71/32ms; every-region revisits were below 44ms.
Godot reported approximately 91 MiB total video memory, including render targets.
The graphical capture retained native-resolution supersampling/antialiasing and
the terminal UI; no whole-map native allocation was introduced.

The final graphical memory runs retained 949/1600 Large chunks and 131/960 SF
chunks, both at approximately 160 MiB accounted CPU. Frame-sampled process peaks
were approximately 333 MiB (80x48), 608 MiB (Large) and 811 MiB (SF); sampled total
driver-video peaks were approximately 91/145/158 MiB respectively. macOS returned
zero for `Process.PeakWorkingSet64`, so that OS peak metric is unavailable; the
explicit `sampled-process-peak` and `sampled-driver-video-peak` values are
frame-sampled maxima after cache tracking starts, not guaranteed instantaneous
process-wide peaks. Sampling runs only in cache diagnostics, not normal gameplay
or the live camera benchmark.

Graphical SF performance smoke measured cold readiness at 1,479ms against
1,500ms (near limit), 373 nodes against 512, frame p90 54.7ms against 60ms, and
selection/pan/picking below 5ms. It **still failed** minimap readiness at 585ms
against 250ms and road preview at 198ms against 100ms. A same-workstation original
binary baseline recorded 1,780ms cold, 701ms minimap and 181ms preview. Large random
passed cold readiness at 461ms, frame p90 at 19.8ms and preview at 16ms, but failed
minimap readiness at 294ms against 250ms. Historical SF 1,446/491/120ms results
below remain historical measurements, not substituted current results.

The graphical live-camera matrix passed all strict budgets on Medium, Large and
the debug-siege fixture. Small/custom recorded isolated 172/152ms frames against
100ms; SF/LA/SD also recorded strict worst-frame failures. The first CHI/STL runs
recorded Fast p90 of 69.4/84.4ms against 60ms. A matched STL baseline/rerun measured
65.1ms with the original binary versus 57.7ms with the cache implementation;
the rerun still failed on one 116.1ms Medium-speed frame against 100ms. These
failures are not hidden by the passing camera mechanics, reduced rendering
quality, changed fixtures or relaxed thresholds.

Targeted core/presentation, generation, snapshot, road-layout, authored-scenario
and persistence runs passed 270 tests, with six intentionally retired rendering
tests skipped. Graphical footpath/220-entrance catalogue, narrow interface and
garrison regressions passed. A broader suite attempt exposed unrelated existing
compact-artwork, gate, water-generation and path-contact failures; it is not
reported as an all-passing full suite. The compact-model smoke searches the same
nearest eligible fixture in distance order before testing expensive whole-plot
eligibility, avoiding an exhaustive rectangular scan without changing the chosen
fixture or its assertions. The full graphical perspective geometry/interaction
smoke passed on rerun, including rotations, zoom, picking, foundations, zones,
bridges, paths, gardens and compact models. Its first graphical attempt failed
the existing ripple sample minimum at close zoom (two moving tracks versus three
required); the rerun passed with the original assertions unchanged.

### Sustained minimap traversal tuning

**Normal gameplay now presents the requested camera immediately.** The full-map
frozen framebuffer introduced below is no longer the default: sustained
navigation showed it hid visible feedback until all object uploads finished.
The optional frozen mode remains available for regression/ablation checks, but
does not copy a framebuffer every frame in normal play. This deliberately
restores progressive presentation: cold destinations can briefly show incomplete
terrain/objects. Picking still uses published geometry, and occupied plots whose
objects are not presented retain the existing loading rejection. This is a
latency/UX trade-off, not a claim that every transition remains visually atomic.

The default GPU policy retains the current region, the previous minimap
destination and the last populated region preferentially, rather than keeping
every traversed native region until the byte/node limits force eviction. Those
regions are still evictable when budgets require it. Broad residency caused native
data to pin substantial CPU payloads and repeated dense-region regeneration.
Offscreen native resources outside these useful regions retire together with
their existing material pages. Resource reconciliation only rescans when requests/
uploads change or a budget is exceeded. Discretionary instance-pool compaction is
deferred while navigation is cooling down; it no longer runs once per retired
page on the destination's critical path.

A **one-second minimap navigation cooldown** defers directional/offscreen artwork
and whole-map warming between repeated clicks. Required destination work still
runs immediately, and the existing two-worker and host budgets remain. The
configured CPU/GPU targets remain **256/128 MiB**: lowering them to 192/96 MiB
did not improve sustained SF traversal. Background warming remains enabled after
navigation settles; it is not a settlement/growth/simulation pause.

The new graphical `--minimap-traversal-test` uses the same 24 targets for each
experiment: 12 paused jumps, 12 running jumps, a return to the populated center
every fourth jump, 100ms between destinations, and one second of initial settling.
It measures first changed map-picture samples separately from complete visible
readiness, input handling, object regeneration, actual instance upload bytes,
retirement host work and process memory. Native buffers are validated after each
destination. The running phase explicitly asserts simulation progress and keeps
its diagnostic clock active on focus loss. A rendered-frame watchdog fails
explicitly instead of leaving a stalled comparison running.

```bash
dotnet build TermCity.slnx
godot --path godot -- --size large --seed 42 --minimap-traversal-test --cache-experiment Tuned
godot --path godot -- --size SF --seed 42 --minimap-traversal-test --cache-experiment Tuned
godot --path godot -- --size SF --seed 42 --minimap-traversal-test --cache-experiment Current
godot --path godot -- --size SF --seed 42 --minimap-traversal-test --cache-experiment NoWarming
```

`Current` reproduces the pre-tuning all-on cache/frozen configuration; `Tuned`
matches normal gameplay's immediate presentation, useful-region retention and
navigation cooldown. Other explicit diagnostic ablations are `NoResidency`,
`NoFrameCopy`, `NoTexturePackets`, `SmallBudgets`, `SmallPages`, `TerrainFirst`,
`UsefulResidency` and `LazyTextures`. They are accepted only with the traversal
test, not as silently ignored live-game settings. `--minimap-jump-test` explicitly
selects the optional all-on frozen mode for its byte-identical-frame checks.

The saved November 5 pre-minimap-change source was built in an isolated temporary
copy with the identical traversal driver and diagnostic focus policy. Its renderer
was not altered. **That snapshot already contained whole-map CPU preparation**:
it is a pre-minimap/GPU-retention baseline, not an exact reconstruction of the
renderer before every cache change. The unrelated dirty branch was preserved;
no speculative whole-worktree rollback was used.

Matched seed-42 graphical traversal results (milliseconds):

| Fixture / configuration | First-response p90 | Complete-ready p90 | Ready worst | Frame p90 | Frame worst |
|---|---:|---:|---:|---:|---:|
| Large saved pre-minimap | 11.6 | 131.0 | 171.5 | 86.9 | 125.7 |
| Large all-on pre-tuning | 132.8 | 134.5 | 187.8 | 22.0 | 79.7 |
| Large tuned default | 13.9 | 131.1 | 184.0 | 37.3 | 74.1 |
| SF saved pre-minimap | 30.4 | 380.8 | 964.2 | 65.4 | 129.9 |
| SF all-on pre-tuning | 753.2 | 755.3 | 1,066.1 | 42.1 | 146.1 |
| SF tuned default | 33.6 | 377.3 | 1,019.9 | 51.5 | 156.1 |

The tuned SF running-half average was 163ms versus 427ms all-on; emitted instance
transfers were approximately 1.29 GB versus 1.82 GB (and 1.92 GB in the saved
baseline). Large tuned traversal rebuilt 105 ownership chunks versus 206 all-on
and 276 saved. Its running-half average was 45ms versus 70ms saved, though the
broader all-on cache still gave a faster 30ms warm half. This is not a universal
win for every warm-return pattern.

Initial isolated SF ablations showed:

| Experiment | Ready p90 | Finding |
|---|---:|---|
| All-on | 793ms | Sustained regression reproduced |
| No whole-map warming | 714ms | Disabling warming alone was insufficient |
| No broad GPU residency | 378ms | Strong evidence against retaining all visited native regions |
| No frozen framebuffer | 854ms | First response improved to 62ms, but readiness still regressed |
| No texture-packet caching | 419ms | Helped retention, but worst frames reached 174ms |
| Smaller 192/96 MiB budgets | 729ms | Not adopted |
| Smaller instance pages | 818ms | Not adopted; full-page traffic did not improve |
| Terrain-first frozen publication | 749ms | Response improved, but less than immediate camera presentation |
| Useful-region residency only | 386ms | Adopted with navigation cooldown and immediate presentation |

These measurements include graphical readback of 25 fixed pixel probes until
first response; that diagnostic overhead is shared by comparisons but is not
normal gameplay. The first response is the first sampled changed picture, not
proof that all geometry is present. Running simulations advance for wall-clock
duration, so faster traversal naturally advances fewer days; generation and
simulation rules are not skipped or modified.

**Passed:** Large sustained traversal passed all existing thresholds; the final
focused core run passed 164 tests with six retired checks skipped. Full graphical
perspective, exact ground/pixels and map/load/disposal checks, optional frozen-mode
checks, the 220-entrance/path catalogue and narrow-interface regressions passed.
The tuned Large standard performance smoke passed at 314ms cold readiness,
174ms minimap readiness, 16ms road preview, 21.6ms frame p90 and 271 nodes.

**Remaining failures:** SF sustained readiness still exceeds 250ms on cold
destinations, including an approximately 1-second worst jump. Repeated tuned runs
recorded readiness p90 of 366-398ms and first-response p90 of 32-36ms; some runs
had isolated 116-156ms frames against 100ms. The standard SF smoke recorded
401.5ms minimap readiness and 140.6ms preview against 250/100ms, while cold
readiness (583ms), p90 (32.1ms) and nodes (373) passed. Its first live-camera attempt
hit the rendered-frame watchdog; the rerun passed, with Fast p90 28.8ms.
Large live camera budgets passed. Thresholds, native resolution, supersampling,
antialiasing and fixtures were not weakened.

The changes remove the measured sustained *regression* and restore prompt feedback;
they do not solve every pre-existing cold dense-city latency or memory cost.

### Diagnostic road-off traversal

`RoadsOff` is an isolated traversal experiment, **not a normal gameplay setting**.
It uses the same tuned camera, warming, native-retention policy and 256/128 MiB
CPU/GPU targets as `Tuned`, but constructs an empty rendering-only road layout.
Ground therefore has no road corridors, road cut/fill geometry, road shoulders
or road surfaces, and the perspective road-bridge renderer has no segments.
Intact terrain/water replaces those surfaces rather than displaying empty cuts.
Buildings, trees, terrain textures, paths and pedestrian footbridges still render.
The minimap and simulation continue to contain the actual roads.

This measures more than hiding road meshes: road layout tessellation and its
ground-surface work are omitted. It does **not** disable simulation road access,
journey planning, traffic or shared logical road extraction. Building foundations,
door approaches and paths sample the diagnostic terrain/empty rendering layout,
so it is a visual diagnostic rather than a playable alternative representation.
No terrain cells, roads, road types, generation rules or saved data are changed.

```bash
dotnet build TermCity.slnx
godot --path godot -- --size large --seed 42 --minimap-traversal-test --cache-experiment Tuned
godot --path godot -- --size large --seed 42 --minimap-traversal-test --cache-experiment RoadsOff
godot --path godot -- --size SF --seed 42 --minimap-traversal-test --cache-experiment Tuned
godot --path godot -- --size SF --seed 42 --minimap-traversal-test --cache-experiment RoadsOff --capture /tmp/roads-off.png
godot --path godot -- --size medium --cache-experiment RoadsOff --minimap-traversal-test --debug-siege
```

Each experiment runs the same 24 jumps, including the running-simulation half.
Debug builds also accept `--debug-siege` with traversal experiments, using the
requested random-map size and existing debug-settlement generation. Other starter
modes and populated scenarios cannot be combined with debug siege. The traversal
window exits when the diagnostic completes; strict budget failures still produce
a nonzero exit rather than a launch/configuration error.
The medium debug-siege road-off command passed its 24-jump graphical run:
ready p90 111ms, worst readiness 138ms and frame p90 40ms, with logical roads
preserved and normal road rendering restored afterward.
`RoadsOff` asserts that prepared/uploaded road surfaces, road-border triangles
and road bridge segments are absent, verifies unchanged serialized state during
paused traversal, and checks logical road counts after simulation advances.
It then restores `Tuned`, invalidates diagnostic work, rebuilds normal road
geometry and verifies restoration leaves serialized state unchanged. Rendering
epochs include the road diagnostic flag so terrain/native caches cannot leak
between modes. Options are rejected outside `--minimap-traversal-test`.
`ground-worker-total` reports accumulated completed camera-ground worker time;
it is not the complete cost of all simulation or background work.

Matched seed-42 graphical results, two sequential runs per configuration:

| Fixture | Road mode | First-response p90 | Complete-ready p90 | Ready worst | Ground-worker total |
|---|---|---:|---:|---:|---:|
| Large | Tuned / on | 11-14ms | 123-129ms | 193-196ms | 540-595ms |
| Large | RoadsOff | 16ms | 98-99ms | 119-124ms | 398-406ms |
| SF | Tuned / on | 32-40ms | 362-377ms | 1,002-1,036ms | 1,743-1,858ms |
| SF | RoadsOff | 31-34ms | 262-270ms | 529-551ms | 411-413ms |

Road-off substantially reduces dense-city ground preparation, but first visual
response is similar and SF complete readiness **still exceeds 250ms** on four
cold destinations. Native instance transfer totals remain approximately
1.39-1.41 GB in road-off SF traversal, so object upload work remains substantial.
One SF road-off run recorded a 123ms frame against 100ms; the other stayed below
79ms. Both Large road-off runs passed all traversal budgets. A final road-off/
restore rerun passed correctness on both maps, with Large readiness p90 108ms and
SF 264ms. The captured SF scene visibly contains intact grass where roads normally
render; terrain/building quality and the terminal UI are unchanged.

The first trial ran while an existing user preview remained open and recorded an
isolated 14.3-second frame; it is not included in the matched sequential ranges
above and is not hidden as a passing result. A later capture attempt hit the
existing rendered-frame watchdog; its unchanged retry passed road-off and
restoration checks. These interruptions do not establish a road-renderer defect,
and no performance thresholds were relaxed.

Validation: isolated Debug build passed without warnings, and 150 focused
experiment/persistence/snapshot/road-layout tests passed with six retired tests
skipped. Existing user preview binaries were not rebuilt underneath the running
preview. **Normal gameplay still renders roads.** This experiment supports
investigating a terrain-first pass, not permanently removing roads or claiming
they explain all minimap latency.

### Preparation profiling and full-zoom-out traversal

The traversal diagnostic now runs **24 jumps at normal zoom and another 24 at
`GameSession.MinZoom` (-2, the full overview)**. Each zoom gets its own metrics,
12 paused jumps and 12 running jumps; the normal-zoom performance exception is
collected so it does not prevent the full-overview pass from running. The same
250ms readiness, 60ms frame p90, 100ms worst-frame, 50ms input and 512-node
thresholds apply at both zooms. Native resolution, 2x supersampling and 8x MSAA
are asserted at each zoom. The requested zoom is asserted after every jump.
Road-off experiments reapply the diagnostic before the overview pass after the
normal pass has verified restoration, so both zooms measure the selected mode.

`TERMCITY_PREPARATION_PROFILE` separates ground geometry, its road-border subset,
terrain pixels, cooperative object emission, its building subset, worker encoding,
native object uploads, native ground bytes and snapshot-host work. Subset timings
overlap their parent categories; do not sum them as disjoint costs. Worker timings
can overlap main-thread timings. `terrain-ready-p90` records the first completed
draw with every required ground chunk mounted, independently of complete
object/path readiness. Captures add `.overview.png` for full zoom-out.

Implemented preparation changes:

- Exact per-cell road-border bands, segment border bands and road-hit queries
  are cached within the road-layout lifetime. Completed current-epoch workers
  return immutable managed dependencies to the main-thread builder, so later
  bounded workers can reuse them. Cache sizes are bounded and their retained
  arrays/dictionaries are included in CPU estimates; changed terrain/roads
  replace the owning builders.
- A consistent ground snapshot is reused across sequential batches for the
  **same pending viewport and epoch**, rather than taking another complete
  simulation snapshot for each 32-packet batch. It is released after readiness,
  navigation replacement, invalidation or shutdown. Snapshot allocations remain
  separately reported as in-flight work, not hidden as free cache memory.
  An initial longer-lived snapshot-retention attempt caused extra CPU eviction
  and was rejected; this bounded viewport lifetime avoids that problem.
- Prepared terrain/road-ground packets can mount progressively under the 4ms
  host budget while path preparation is still pending. Requested viewport bounds
  remain stable during staging unless the actual camera/map changes. This lets
  correct terrain appear without waiting for buildings or path meshes. It is
  **not** an approximate terrain-only replacement: ground and road cuts still
  come from their common exact mesh preparation.
- Object preparation skips already captured/pinned ground dependencies instead
  of repeatedly checking and yielding through the same neighboring chunks for
  every tree, foundation and entrance.
- Worker instance encoding writes color groups directly into the final packed
  buffer, eliminating per-color temporary float arrays and the subsequent copy.
  The shared writer validates destination capacity and retains original transform,
  color and cached-span ordering.

Fresh/cached validation now creates a genuinely fresh road-surface builder rather
than allowing the comparison to reuse the same newly cached border dependencies.
Exact terrain/road triangles, picking, pixels and native buffers remain required.

Commands are unchanged; a single traversal run now includes both zooms:

```bash
godot --path godot -- --size large --seed 42 --minimap-traversal-test --cache-experiment Tuned
godot --path godot -- --size SF --seed 42 --minimap-traversal-test --cache-experiment Tuned --capture /tmp/preparation.png
```

Measured seed-42 graphical results, with all 24 jumps completed at each zoom:

| Fixture / zoom | Baseline readiness p90 | Updated readiness p90 | Updated terrain-ready p90 | Updated worst readiness |
|---|---:|---:|---:|---:|
| Large normal | 120ms | 115ms | 79ms | 200ms |
| Large full overview (-2) | 548ms | 543ms | 428ms | 575ms |
| SF normal | 349ms | 373ms | 186ms | 1,043ms |
| SF full overview (-2) | 8,688ms | 7,945ms | 1,742ms | 84,604ms |

These are modest preparation optimizations, **not an all-passing latency result**.
SF normal geometry/road-border/pixel preparation totals fell from approximately
1,715/418/257ms to 1,593/386/233ms across the jumps, and instance encoding from
72ms to 60ms. Complete normal readiness did not improve in that paired run.
Large's latest profile captured 7 ground snapshots at normal zoom and 21 at
overview; batches still contain at most 32 packets each.

Full zoom-out exposed previously unmeasured severe failures. Large overview
still exceeds 250ms readiness and recorded a 175ms worst frame against 100ms.
SF overview takes seconds for many destinations, with an approximately **85-second
running-jump outlier in both the baseline and updated renderer**, and a roughly
1.15-second worst frame in the updated run. Both SF overview frame p90 values
were about 78ms against 60ms. CPU regeneration, approximately 28-30 GB of cumulative
instance transfers and concurrent simulation updates dominate that workload;
the renderer is not being declared responsive at full overview.

The original 20-second diagnostic watchdog stopped before all overview jumps
could be measured. Its stall timeout is now 120 seconds so these pathological
latencies are reported rather than omitted. **Only the watchdog duration changed:
none of the performance budgets were relaxed.** The scripted running half
continues simulation throughout slow jumps, so it advances many more days than
normal zoom and is explicitly reported with `running-days`. The paired SF
overview runs advanced approximately 111-119 days; their mutable cities are
therefore not identical final-state snapshots.

The profile establishes that additional full-overview work must focus on
publication bandwidth, retained object reuse and simulation/invalidation churn,
not merely terrain pixel generation. No rendered quality, road gameplay,
building footprints, entrance details or picking fidelity was reduced.

Final functional validation passed the zero-warning Debug build, 164 focused
cache/road/entrance/persistence tests (six retired tests skipped), exact fresh
ground/pixel and disposal checks, the 220-entrance artwork catalogue, narrow
interface checks and full graphical perspective smoke on rerun. The first
perspective capture failed the existing close-zoom ripple minimum (two moving
tracks versus three required); the unchanged retry passed. Standard Large
performance smoke passed at 321ms cold readiness, 176ms minimap readiness,
21.5ms frame p90 and 271 nodes.

Separate small/medium road-off dual-zoom attempts hit the existing graphical
rendered-frame watchdog before completing; they are not reported as passes.
The completed Large/SF normal-road runs above each measured all 24 jumps at both
zooms. The watchdog interruptions and full-overview performance failures remain
explicit rather than being hidden by a successful build or normal-zoom run.

### Terrain-priority retention and fullscreen benchmarks

Useful terrain now has retention reservations **within**, not in addition to,
the existing 256 MiB CPU and 128 MiB destination-GPU budgets. The default shares
are 128 MiB CPU and 64 MiB GPU, capped at half of each configured total so
deliberately small-budget tests remain meaningful. Current terrain is pinned as
before; terrain from the last three distinct minimap views receives retention
priority. Unused reservation space is not preallocated and can be used by other
objects. Discretionary building/object data is evicted ahead of reserved useful
terrain; if pinned scene data leaves insufficient room, reserved offscreen terrain
is still evictable. Total budget and render-node limits are never overridden by
these reservations.

CPU terrain/flow/shore pixel packets are now also retained independently of
road-shaped ground geometry. A road edit can regenerate its actual cuts, grades
and mesh without discarding unchanged base pixels. Pixel ownership is invalidated
on map replacement or terrain-version changes, including downstream/coastal changes.
Packets already referenced by prepared ground are not counted twice; independent
packets are included in the same CPU budget and evicted under pressure. Disabling
perspective and renderer disposal release this independent ownership.

The terrain mesh itself remains the common exact terrain/road-cut surface rather
than an overlapping immutable flat mesh underneath roads. This intentionally
preserves foundation heights, bridges, cuts and actual-triangle picking. Road edits
still invalidate affected mesh dependencies, but not unchanged terrain pixels.
No whole-world GPU allocation or permanent offscreen terrain pin was introduced.

**Traversal now runs in actual fullscreen mode**, not a fixed 960x800 window.
`TERMCITY_TRAVERSAL_DISPLAY` reports the fullscreen window, physical screen, map
panel, native render dimensions, supersampled dimensions and 8x MSAA. Both the
normal and maximum zoom-out passes use that real viewport and each execute 24
jumps. Historical small-window numbers above remain historical, not fullscreen
claims. OS-reserved/notch areas may make the fullscreen window smaller than the
reported screen; the renderer uses the actual map panel, not a fabricated size.

```bash
godot --path godot -- --size large --seed 42 --minimap-traversal-test --cache-experiment Tuned
godot --path godot -- --size large --seed 42 --minimap-traversal-test --cache-experiment NoTerrainPriority
```

`NoTerrainPriority` isolates these reservations and independent base-pixel
retention while keeping tuned navigation, road rendering, quality and the same
total budgets. A functional cache smoke verifies unchanged pixel identity through
a road edit, replacement of the road geometry, pressure eviction under an
artificial one-byte budget and complete release on disposal.

The matched Large fullscreen run on this workstation reported a 2940x1846
window, 2530x1748 native map panel and **5060x3496** 3D render target, with 8x MSAA:

| Zoom / metric | Terrain priority off | Terrain priority on |
|---|---:|---:|
| Normal terrain-ready p90 | 287ms | 293ms |
| Normal complete-ready p90 | 440ms | 470ms |
| Normal worst readiness | 663ms | 534ms |
| Full zoom-out terrain-ready p90 | 1,841ms | 2,010ms |
| Full zoom-out complete-ready p90 | 7,909ms | 9,336ms |
| Full zoom-out worst readiness | 10,316ms | 12,424ms |

**This comparison does not establish a speedup.** Reservations improve retention
policy and pixel reuse across edits, but are too small to keep this fullscreen
overview's entire working set hot. Both runs failed the original 250ms readiness
budget; normal frame p90 was approximately 87-91ms against 60ms, and full overview
exceeded the 512-node budget with roughly 729-1,174 nodes. The running halves
advanced different amounts of simulation time (about 51 versus 69 days at overview),
so later mutable scenes are not identical. No claims of performance improvement
are inferred from a successful build or from the earlier small-window checks.

Functional validation passed the isolated zero-warning build, 164 focused tests
with six retired checks skipped, exact ground/pixel/lifecycle checks including
road-edit base-pixel reuse, the 220-entrance/path catalogue and narrow-interface
checks. The fullscreen capture was inspected. The existing user's running preview
was preserved, and its binaries were not rebuilt underneath it.

### Optional atomic minimap presentation and retained destinations

#### Diagnostic maximum-zoom overview LOD

`OverviewLod` is an opt-in renderer experiment, not a change to the gameplay default.
It uses simplified building/tree geometry **only at `GameSession.MinZoom` (-2)**.
All other discrete zoom levels, construction previews and non-zoned service/
landmark buildings remain detailed. The existing discrete zoom steps provide
stable transition thresholds; no fractional zoom jitter selects the LOD.

```bash
godot --path godot -- --size SF --seed 42 --halo-scroll-test --cache-experiment OverviewLod
godot --path godot -- --size SF --seed 42 --minimap-traversal-test --cache-experiment OverviewLod
godot --path godot -- --size SF --seed 42 --overview-lod
```

`--overview-lod` enables the experimental representation in a normal interactive
Debug game, including loaded footprints. Zoom fully out to the 0.25x view to
activate it; normal/intermediate views and construction ghosts stay detailed.
It is rejected in Release builds and when combined with auto-exiting diagnostics,
which select the experiment explicitly instead.

Houses directly emit their existing horizontal block/wing/courtyard layout,
body and solid stepped roof courses instead of generating facade trim and
individual roof tiles. Footprints, centers, model scale, quarter-turn orientation,
roof height, roof-course overhangs, chimneys and foundation support are preserved.
Commercial/industrial buildings directly emit compact body/gable forms with
recognizable stall canopies, forge chimneys and mill wheels. Small counter
contents, facade trim and other subpixel details are omitted. Entrance approaches
and steps retain the original geometry so paths still meet the actual thresholds.

Trees directly return their existing coarse canopy tiers and trunk, bypassing
fine cluster subdivision, small roots and branches. Shape variation, authored
height, palette and existing clustered foliage material remain; the renderer does
not replace trees with an untextured billboard or reduce terrain quality. Terrain,
shorelines, road cuts, road surfaces, bridges, paths and the terminal UI are unchanged.

The representation flag is part of object dependency stamps and validation.
Detailed and overview CPU packets are retained separately when affordable, within
the same existing budget; inactive representations are evicted under pressure.
Only the current representation publishes native drawing/picking data, and stale
queued representations are rejected. All visible coarse bodies/roof courses
participate in picking; gable triangles keep the existing exact roof-ray tests.
The building's actual frontmost drawn representation, not an unrelated proxy,
is used for selection and highlights.

`TERMCITY_OVERVIEW_LOD_TRANSITIONS_OK` uses an isolated four-rotation house fixture
to verify fewer generated parts, detailed intermediate zoom, exact detailed-cache
reuse on return, and unchanged serialized state. `TERMCITY_OVERVIEW_PREVIEW_OK`
captures a full-detail construction preview while overview is active. Native
buffers, complete visible box/roof-overhang picking and directly visible roof
hits are validated. Core tests cover all tree shapes and unchanged detailed
outputs. Halo diagnostics capture their save baseline after ordinary renderer/
yard initialization; measured scrolling and LOD transitions cannot alter it.

Fullscreen SF local-scrolling runs completed 48 moves at normal zoom and 48 at
full overview. Full-detail overview readiness p90 was approximately **4.24s**;
overview LOD runs measured approximately **1.44-1.82s**, with worst readiness
about **4.4-4.7s** versus about **10.2s** full-detail. First-draw p90 fell from
roughly 223ms to 102-107ms. This is a material improvement for dense object
preparation/upload work, but it is **not a passing overview result**: readiness,
frame and node budgets remain exceeded. Counted render nodes remain about 1,440,
because this LOD reduces instance geometry, not the terrain's node count.

The Large random-map 24-jump LOD run completed all destinations at both zooms.
Normal readiness p90 was 431ms and full overview 4.08s on the actual fullscreen
panel; terrain-ready p90 at overview was 1.66s. Those budgets still failed.
The SF 24-jump run completed normal zoom but hit its explicit 120-second stall
timeout at overview jump 13 (`paths`/`objects` pending). Its earlier attempt hit
the rendered-frame watchdog. These attempts are not claimed as completed or
passing SF traversal benchmarks, nor compared to paused scrolling as equivalent
workloads. The running diagnostics advance simulation throughout slow jumps,
so later cities differ from the paused fixture.

The expanded LOD checks also exposed missing visible ground after a completed
camera batch: mounting could wait indefinitely when required packets were absent
and no worker remained. Buffered mounting now requests missing visible ground
again when snapshotting is safe, instead of waiting for another camera change.
This preserves current geometry and foreground readiness rather than returning
a success-shaped fallback.

The zero-warning build and 157 focused tree/option/map/road/entrance/persistence
tests passed (six retired checks skipped), as did four-rotation cache/preview/
save checks and the unchanged 220-entrance/path catalogue. Graphical captures
were inspected. The gameplay default keeps LOD disabled pending more complete fullscreen
live-simulation validation; the explicit Debug flag is available for manual trials.

The final profile run emitted 44,606 overview instances and approximately
386 MB of cumulative instance transfers on the paused SF scroll route.
Building emission measured 140ms, encoding 22ms and native object-upload host
work 246ms; these are separate workload categories, not a guaranteed per-frame
speedup. All original ground and path geometry still contributes to loading.
Normal views in the same run reported `overview-lod=False`.
The final build passed with zero warnings and 158 focused tests (six retired
skips), including interactive-flag isolation. A separate small-map diagnostic
passed both zooms and the four-rotation/detailed-preview/cache/save checks.
The full-detail profile retry hit the graphical watchdog before finishing
overview; it is not claimed as an additional matched timing result.

#### Experimental 32-cell terrain GPU draw pages

`TerrainDrawPages` keeps the existing **16x16 preparation, invalidation and
picking chunks**, but groups up to four neighboring chunks into a **32x32 native
draw page**. It is diagnostic-only; normal gameplay still uses the existing
chunk renderer because measurements did not demonstrate a latency win.

```bash
godot --path godot -- --size large --seed 42 --halo-scroll-test --cache-experiment Tuned
godot --path godot -- --size large --seed 42 --halo-scroll-test --cache-experiment TerrainDrawPages
godot --path godot -- --size SF --seed 42 --halo-scroll-test --cache-experiment TerrainDrawPages
```

Pages contain one multi-surface terrain mesh, retaining each chunk's exact
texture coordinates and material, plus combined road and bank meshes where
present. Terrain still needs a material surface per chunk; this reduces native
render-node count but does **not** turn four independently textured surfaces
into a single terrain draw call. Roads/banks with shared materials are concatenated
without changing their triangles, normals, UVs, colors or per-chunk picking data.
This prototype uses no atlas, lower-resolution textures, simplified geometry
or changed simulation/generation chunks.

Changed page memberships stage and publish together under a 4ms host budget.
Old complete pages remain installed until replacement. Chunk readiness includes
page publication, not merely prepared metadata. Offscreen visibility changes
rebuild only their affected page; terrain continuity samples only truly published
chunks. Retained page sources remain owned/accounted during replacement so CPU
eviction cannot invalidate an installed native page. Native ground metadata does
not also upload duplicate per-chunk meshes in paged mode. Actual full-page mesh
rewrites are included in ground-upload counters, including replacement writes.

Native validation checks exact vertex/UV ordering and colors with the existing
GPU quantization tolerance. Normals are compared against the standard native
upload of the same prepared mesh, including Godot's packing of zero normals.
Ground, road and bank surfaces are checked; simulation save contents are asserted
unchanged, and each scrolling run restores the default renderer afterward.

Fullscreen results on the same seed-42 route, normal/full zoom-out:

| Large metric | Existing chunks | 32-cell draw pages |
|---|---:|---:|
| Normal maximum render nodes | 199 | 86 |
| Normal readiness p90 | 35ms | 35ms |
| Normal repeat ground uploads | 39 | 40 |
| Normal transferred ground bytes | 25 MB | 39 MB |
| Overview maximum render nodes | 1,174 | 385 |
| Overview readiness p90 | 117ms | 124ms |
| Overview worst readiness | 2.09s | 2.51s |
| Overview repeat ground uploads | 112 | 112 |
| Overview transferred ground bytes | 79 MB | 111 MB |

On SF, the earlier matched unpaged halo route recorded 298/1,441 normal/overview
render nodes and approximately 55ms/4.2s readiness p90. Paged SF recorded
138/547 nodes and approximately 93ms/4.9s readiness p90; repeat ground uploads
remained 40/48. Its overview still exceeded the 512-node budget, and first-draw
p90 was approximately 253ms against 60ms. These results are not a claim that
reducing nodes solved the reload problem.

The page renderer materially reduces counted render nodes, but CPU/GPU memory
pressure still causes the same repeated chunk registrations and reloads.
Visibility changes now also rewrite mixed pages, increasing bandwidth. Large
overview passed the node count but still failed readiness/frame budgets; SF failed
both. **Do not adopt this experiment as the default on the strength of node counts
alone.** Avoiding visibility-driven page rewrites and/or texture-atlas batching
would require another measured implementation, not simply larger preparation
chunks.

The zero-warning build and 143 focused option/map/road/persistence tests passed
(six retired checks skipped). Fullscreen continuity, native ground/road/bank
buffer checks and capture inspection passed. The earlier paged prototype exposed
publication/source-lifetime issues that were fixed before these measurements;
the performance budgets were not relaxed.

#### Terrain halo and boundary hysteresis

The halo size can be compared without changing normal gameplay:

```bash
godot --path godot -- --size large --seed 42 --halo-scroll-test --cache-experiment Tuned
godot --path godot -- --size large --seed 42 --halo-scroll-test --cache-experiment LargerHalo
```

`Tuned` uses the default one-chunk entry / two-chunk exit boundaries;
`LargerHalo` changes only those boundaries to two/three chunks. Both use the
same CPU/GPU budgets, terrain reservations, cooldown, native pages and node limits.
The graphical test runs fullscreen at normal and maximum zoom-out. At each zoom
it moves the camera four cells per step, travels 48 cells out and back, then
repeats the same route (48 moves total). Simulation is paused to isolate scrolling
and prevent edits from confounding retirement counts. It reports ready/frame
latency, new ground uploads, second-pass uploads, upload bytes, memory/node/policy/
invalidation retirements, maximum nodes/halo membership and sampled process memory.
Every step validates unchanged overlapping terrain and native object buffers.
It is a local-scrolling experiment, not the separate 24-destination minimap test.
Its frame samples are click/scroll-to-first-draw intervals, not exhaustive
telemetry for every frame drawn while awaiting complete geometry. Complete
readiness includes the wait for uploads and paths; the 250ms limit is checked
against the worst step, not only the p90.

The seed-42 experiment used the actual fullscreen 2530x1748 map panel and
5060x3496 supersampled target, with 8x MSAA. Matched Large and SF runs, repeated
in reverse configuration order, showed:

| Map / zoom | Default 1/2 halo repeat uploads | Wider 2/3 halo repeat uploads | Finding |
|---|---:|---:|---|
| Large normal | 40 | 33-35 | Modest reduction in policy-driven reloads |
| SF normal | 40 | 32 | Some nearby reloads avoided |
| Large full overview | 112 | 112 | No reduction; memory pressure dominates |
| SF full overview | 48 | 48 | No reduction; memory pressure dominates |

The wider halo did not eliminate edge reloads. Large normal readiness p90 was
33-46ms with the default and 32-34ms with the wider halo; the reverse-order run
showed nearly equal latency, so a general speedup is not established. Normal
native node counts increased from 199 to 286 on Large and 298 to 365 on SF.
Large ground upload-byte totals did not decrease despite fewer repeat chunk
uploads, because the wider halo also mounts additional offscreen terrain.
SF normal readiness p90 was approximately 55-56ms with the default and 55-59ms
with the larger halo, providing no consistent latency win despite the repeat
upload reduction. The tests are paused, so policy/memory eviction—not simulation
invalidation—explains the counted churn. Process-memory samples vary across runs
and are not proof that one halo always uses less total application memory.

At full overview, both halo sizes recorded identical retirement counts and
ground upload bytes: 252 memory retirements / about 79 MB on Large, and 120
memory retirements / about 57 MB on SF. Neither recorded policy retirements
or invalidations in this paused overview route. Increasing the halo does not
make the visible working set fit the existing memory limits. Maximum counted
nodes were 1,174 on Large and 1,441 on SF, exceeding the 512-node benchmark.
Large overview readiness had approximately 1.7-1.9s worst cases; SF reached
roughly 10s. Those performance failures remain explicit, not treated as successful
benchmarks because the geometry/continuity checks passed.

The normal 1/2 halo remains the gameplay default. `LargerHalo` is diagnostic-only
and the experiment leaves CPU/GPU targets, node limits and visual quality unchanged.
For this workload, the wider halo is a modest normal-zoom reload reduction at
the cost of additional residency, not a solution to full-overview churn.
The experiment build passed without warnings and 105 focused option/map/road
tests passed, with six retired checks skipped. Both maps completed both zooms
in both configuration orders. Normal-zoom budget checks passed; full-overview
checks failed the unchanged readiness/frame/node limits. Continuity/native
buffer checks and graphical capture inspection passed. A separate capture run
was not included in the paired ranges because capture overhead and cache
settling changed its normal-zoom totals.

Terrain retention now includes a one-chunk (16-cell) halo around the visible
camera chunk window. Chunks enter this useful set within one chunk of the view;
previous members stay useful until they are more than two chunks away. This
different enter/exit boundary prevents policy-driven retire/reload churn during
small back-and-forth scrolls. Halo bounds are clipped to the map, reset on
map/mode/disposal changes, and refreshed for actual camera chunk-window changes.

The halo is a retention preference, **not a new permanent pin**. The existing
CPU/GPU budgets, 480-node soft ceiling and 512-node benchmark remain unchanged.
Memory or node pressure can still retire offscreen halo data. Hidden halo nodes
are excluded from mounted-visible readiness and do not expose offscreen picking.
Already prepared neighboring packets can acquire native residency after visible
readiness and the navigation cooldown, under a 2ms mounting budget and only when
there is memory/node headroom. This does not trigger whole-world preparation or
block the foreground camera waiting for the halo.

`TERMCITY_TERRAIN_HALO_OK` exercises eight actual camera moves across a 16-cell
boundary and back, comparing retained native node identities. The existing
terrain continuity checks still assert that unchanged overlapping visible chunks
remain visible. Cache diagnostics report `terrain-halo-chunks` and native terrain
retirement counts for memory, nodes, policy and invalidation; this distinguishes
cache retirement/reupload from ordinary per-frame drawing.
Validation passed the zero-warning build, 164 focused tests (six retired skips),
graphical/headless exact ground/pixel/road-edit/disposal checks, and eight real
out-and-back crossings with native identities retained. The fullscreen camera
attempt passed the halo identity check for 100 resident chunks but stopped making
rendered-frame progress in the following continuity phase; it was stopped and
is not claimed as a completed fullscreen performance pass. The separate Large
live-camera rerun passed all controls/budgets, with 36 retained halo chunks and
768 shared-chunk continuity observations. Its capture was inspected. Existing
fullscreen performance limitations remain unchanged.

#### Ground visibility continuity during navigation

Pending terrain mounting no longer hides every retained ground node and clears
the entire mounted set when the camera's requested bounds change. Visibility is
reconciled against the new chunk window: unchanged overlapping nodes remain
visible and mounted, already-resident destination nodes are revealed immediately,
and only out-of-window nodes are hidden. New chunks continue to mount under the
existing budget. Rebuilding the installed scene uses the same reconciliation,
preserving progressive presentation rather than reintroducing the frozen map.

`TERMCITY_TERRAIN_CONTINUITY_OK` validates subpixel scrolling and buffered-window
crossings over 48 rendered frames, asserting identity and visibility of every
unchanged overlapping chunk. The check must inspect at least one shared chunk;
it cannot pass vacuously. Fullscreen traversal also checks retained terrain after
each drawn frame during minimap clicks, at both normal and full zoom-out. Real
terrain/road/overlay changes remain allowed to replace stale geometry.

Fullscreen normal-zoom traversal completed 24 clicks without withdrawing shared
terrain, and the 48-frame continuity check passed at both zooms. The broader
full-overview traversal hit the existing rendered-frame watchdog on two attempts
after those continuity checks; it is not recorded as a full-overview performance
pass. Normal fullscreen readiness/frame budgets remain over limit (approximately
495ms readiness p90 and 86ms frame p90 in the rerun). The separate Large live
camera smoke passed, including 768 shared-chunk continuity observations,
dragging, rotation, zoom, picking and placement preservation. The flashing fix
does not claim to solve those existing fullscreen loading/driver limitations.
The final zero-warning build, 164 focused tests (six retired skips), exact
ground/pixel/road-edit/disposal checks and complete headless perspective geometry
smoke passed. The full graphical perspective smoke failed the existing close-zoom
ripple sample minimum on both attempts (two moving tracks versus three required);
it is not claimed passing. Terrain continuity and the live graphical camera
checks passed independently of that water-animation sampler.

The following records the earlier all-on default and its short-return tests.
After sustained traversal tuning above, frozen presentation is diagnostic-only.

In the optional frozen mode, minimap input records a requested camera destination while presentation keeps
the last complete picture. A dedicated 2D `SubViewport` copies the completed 3D
render on the GPU at the same supersampled resolution; it freezes during loading.
There is no image readback in the input handler and no low-resolution fallback.
After terrain, objects, paths and picking are ready, the destination renders and
publishes at `FramePostDraw`. The extra retained framebuffer is accounted
separately from destination residency (approximately 6 MiB at the smoke panel
size), not hidden in the 128 MiB destination budget.

Map pointer inspection, troop picking, placement and cursor/confirmation action
keys are blocked while that old picture is displayed. Edge scrolling is suspended.
Minimap navigation, camera rotation/zoom, overlays, pause and menus remain
available. The minimap retains the presented white viewport outline and shows
the requested destination in yellow; its projection uses the presented heading
until publication. A normal terminal status message explains loading, without a
new popup. Rapid clicks replace the pending destination; only the latest completed
camera state publishes. Mode changes, map replacement and disposal cancel the
retained presentation.

Native ownership chunks remain resident across camera-window changes until
budget/node pressure requires retirement. Statistics/picking enumerate the
requested ownership region, not every offscreen retained object. Ground has a
separate retained node tree: camera reconciliation hides/reuses unchanged mesh
nodes instead of deleting and rebuilding every ground node. Local terrain/road/
overlay hashes retire only stale native ground. CPU-ready destinations upload
only missing native resources; recent resident destinations reuse instance slots,
roof pages, ground meshes and textures.

Ground workers also capture managed terrain RGBA, river-flow float and shore float
pixel packets with their geometry. Pixel generation occurs against the same
bounded snapshot as the ground meshes. Native image/texture creation and mesh
uploads remain on the main thread. Dependency hashing includes downstream flow,
ripple-track inputs and coastal distances, not just nearby terrain IDs.
Exact fresh/cached pixel tests cover all three buffers.

Visible/staging ground packets stay pinned even when outside the previously
installed camera window. This prevents overview-to-close navigation under CPU
pressure from repeatedly preparing and evicting the destination before it can
publish. Diagnostic camera waits yield frames and fail explicitly after 20 seconds
rather than spinning indefinitely. While a minimap transition is pending,
foreground object requests precede buffered neighbors and discretionary warming.
Canceled consistent CPU work may still be retained, but cannot publish offscreen
draw/picking data for an obsolete destination.

Reproduce the graphical transition checks:

```bash
dotnet build TermCity.slnx
godot --path godot -- --size 80x48 --seed 42 --minimap-jump-test --capture /tmp/jump.png
godot --path godot -- --size large --seed 42 --minimap-jump-test --capture /tmp/jump-large.png
godot --path godot -- --size SF --seed 42 --minimap-jump-test
```

`--minimap-jump-test` rejects the headless dummy renderer. It verifies
camera rotation/tilt redraws reach the next graphical frame without waiting for
the 100 ms HUD refresh, with that refresh disabled during the regression check.
The minimap tracks the presented orientation, retaining the old heading during
pending jumps and reusing its terrain texture for camera-only changes.
It also checks that retained
frames are nonblank and byte-identical during loading, blocks picking against
the pending camera, measures handlers separately from screenshot readback,
revisits both destinations repeatedly, checks latest-only publication through
rotation/zoom and tests one-byte GPU pressure. Warm reuse checks compare the actual
visible destination's ownership/native-upload identities and ground/material
identities. Global background build counters are diagnostic totals, not proof
that a visible destination regenerated. The existing local-edit smoke likewise
counts replacements of previously valid cached chunks, not unrelated first-time
background warming; its nine-chunk invalidation threshold is unchanged.
It also verifies cursor/confirmation action keys cannot act on the pending
picture and exercises jumps while simulation is running, before draining pending
simulation work for the memory-pressure checks.

Seed-42 graphical results on this workstation:

| Check | Result | Budget/status |
|---|---:|---|
| Large random warm home/away | 26/16ms | <250ms; no visible resource regeneration/reupload |
| SF warm home/away | 108/81ms | <250ms; visible native identities retained |
| Minimap handlers | approximately 0.3-3ms | <50ms; no framebuffer readback |
| Large full perspective smoke cold readiness | 324ms | <1,500ms |
| Large full perspective smoke minimap readiness | 178ms | <250ms |
| Large road preview | 14ms | <100ms |
| Large frame p90 / render nodes | 22.7ms / 329 | <60ms / <512 |
| SF full perspective smoke cold readiness | 1,347ms | <1,500ms |
| SF full perspective smoke minimap readiness | 488ms | **Fails 250ms cold-jump budget** |
| SF road preview | 115ms | **Fails 100ms budget by approximately 15ms** |
| SF frame p90 / render nodes | 26.9ms / 373 | <60ms / <512 |

SF's warm-home diagnostic recorded six additional buffered ground uploads, but
none replaced/reuploaded the visible destination's retained resources. Repeated
home/away returns continued to preserve visible identities. Large's retained
destinations used approximately 48 MiB native cache; SF used approximately
56 MiB. Artificial one-byte GPU pressure retired unpinned destinations and
explicitly preserved/reported current-view overage rather than degrading quality.
Full overview scenes can also exceed the CPU target while pinned; a measured SF
overview reported approximately 25 MiB CPU overage during reconciliation.
Final repeated runs recorded Large warm returns at 17-20ms and SF at 70-111ms;
the displayed table is a representative measured run, not a guaranteed latency.
Running-simulation jump checks recorded 11/22ms on Large and 29/58ms on SF with
unchanged visible native resources and nonblank frozen transitions.

The updated full graphical perspective smoke passed rotation, zoom, terrain,
bridges, zones, picking, previews, gardens and water/path artwork. Placement
navigation checks now await actual minimap publication before asserting resumed
edge scrolling, instead of assuming a fixed number of frames is sufficient.
Graphical narrow-interface and garrison checks passed; the focused core/cache/
persistence/road/entrance/presentation run passed 163 tests with six retired tests
explicitly skipped. The first global-counter local-edit assertion and placement
edge-scroll assertion exposed mismatches with background warming and the new
intentional loading gate; those tests now verify the actual contracts without
relaxing geometry or performance thresholds.

Live graphical camera checks on Medium, Large, SF and the debug-siege fixture
passed the unchanged frame/input budgets with the new presentation path. Their
Fast-mode p90 values were approximately 19.9/19.5/26.9/20.7ms respectively. These
are current reruns, not a replacement for the historical failing fixtures above.

These results distinguish removing blank frames from reducing latency: cold
dense destinations can still take hundreds of milliseconds, but the previous
complete map stays visible throughout. CPU/GPU cache targets are not total
process or total-driver memory limits. Native panel resolution, 2x supersampling
and 8x MSAA remain unchanged.

Current Debug validation separates smooth camera motion from cold readiness.
Camera controls passed on small/medium/large random maps, SF/LA/SD/CHI/STL and
80x48, including rotations, tilt, zoom, placement navigation, off-map handling,
fractional dragging, narrow windows and overhead mode. Medium/large/SF/LA/SD
passed all live camera frame budgets. Typical random-map frame p90 is about
20ms; dense SF's worst phase p90 was 36.6ms. CHI/STL Fast-mode p90 was
68.9/72.7ms against 60ms, with maximum frames of 103.8/112.3ms against 100ms.
Small/custom maps recorded isolated 127-159ms frames; the siege rerun recorded
120/139ms outliers despite a combat p90 of 34.6ms. The instrumented renderer
host work was below 1ms in those isolated rerun outliers.

The static SF smoke passes cold readiness at approximately 1,446ms versus
1,500ms, but still fails minimap readiness at 491ms versus 250ms and road
preview at 120ms versus 100ms. Cached selection/panning/picking, exact
cached/fresh geometry and native buffers, local invalidation, out-and-back
reuse and the 373-node scene passed. These failed budgets remain explicit;
they are not an all-passing performance claim or a reason to lower quality.

Simulation runs through one long-lived isolated worker with an ordered input
channel. Initial capture, edits and world replacement create isolated checkpoints;
ordinary combat does not recapture the whole map. Mutable layers and planning
caches remain worker-owned; immutable definitions and completed geometry can be shared.
The UI reads only its last committed game. Publication stays on the UI thread and
preserves game, map, wall, living actor, projectile and unchanged road-network identities, so it does not
reset effects, picking or road/terrain buffers.

Responsive updates retain elapsed slices with their original speed and batch
delivery without merging individual `Update` boundaries. A worker batch publishes
at a combat revision or wave transition. Pausing stops new slices, not a step
that already started. User actions remain immediate: a model-version mismatch
rejects an obsolete result and retries its retained time against the edited city.
Wave announcements are forwarded once on publication and retain automatic Slow
speed for pending slices. Serial/snapshot parity tests include both gate
orientations, RNG, patrol orders, transient motion/deaths, pause/speed changes and
new-game replacement.

The worker grants a completed read lease until the host publishes its result;
the host never modifies the worker's world. Combat-only publication copies
scalars and combat state without copying terrain, roads, zoning or household
arrays. Daily/map-changing publication still copies the required mutable map
state. Immediate player edits reject obsolete results and enqueue a new
checkpoint before replaying retained inputs. Empty paused warm-up jobs publish
only completed analysis caches, never actor state. Explicit quick-saves synchronize
queued inputs before writing, so save-and-quit includes pending simulation time.

Both full and combat-only settlement publications preserve the archer walk-height
query/cache-hit diagnostics. Road-preview validity is replanned once when the game,
map/navigation/terrain version or settlement revision changes, using the complete
original stroke so bridge and grade rules remain intact. Cell highlights reuse
that plan rather than retaining stale validity after an edit or replanning per cell.

Siege scheduling uses the same speed-scaled 0.1-second accumulator and update
cap as serial combat, including the epsilon at a tick boundary. Sub-tick inputs
remain cheap to enqueue; first-wave creation and combat-only ticks no longer run
synchronously just because a day boundary is not due. No siege ticks or elapsed
slices are discarded, and edits during combat reject and retry obsolete worker
results just like day updates.

Defender navigation caches directed ground/walkway/ladder edges and interior
eligibility, not combat decisions or body occupancy. Terrain/navigation,
enclosure topology, established land, wall material and walkway support changes
invalidate these caches. Body blocking is rebuilt for each search with spatial
buckets and the original exact distance/elevation tests. Occupied goals remain
endpoints, never intermediate route cells. A resumable shared breadth-first
search retains the original neighbor order and explores only as far as requested
goals; unreachable posts are filtered before congestion scoring. Wall-post range
checks are shared across archers for each enemy position, while target weighting,
post occupancy, existing-path reuse and missile visibility remain live.

The November 8 combat-only reproduction loads the genuine 858-resident checkpoint
read-only (73 attackers, 24 defenders, 968 wall components), sets Medium speed and
runs 90 updates of 1/60 second without rendering. The handoff baseline took 12.8
seconds for 1.5 seconds of simulation, with 98% in siege processing. The optimized
Debug run took 2.57 seconds (2.29 seconds in siege, 0.27 seconds in daily work).
The equivalent responsive run took 2.37 seconds including worker waits; its worst
host update/publication call was 11.5ms and its final worker slice was 90.7ms.
Saved serial/responsive state matched exactly, with zero retries in that run.
This is roughly a fivefold throughput improvement and removes the synchronous
combat freeze, **not** a claim of real-time Medium-speed throughput: total CPU
time still exceeds the 1.5-second simulated interval, and the cold serial update
peaked at 669.5ms. Rendering/scrolling changes and benchmark budgets are unchanged.
Validation passed 184 focused navigation, assignment, combat, snapshot and camera
simulation tests, plus the headless Godot garrison smoke (patrols, ladder travel,
commands, target distribution, physical arrow impacts and cached city geometry).
The complete Debug solution built with zero warnings/errors, and that exact build
was launched with the original checkpoint without startup errors.

Path layouts, immutable terrain-height samples and global yard decisions can be prepared with the isolated day.
Camera-window changes also prepare their layouts asynchronously while retaining
the previous complete scene. Capture, cold-ready and minimap-ready checks wait for
this preparation and the final dirt mesh, rather than timing only a queued draw.

#### Buffered combat presentation and smoothness follow-up

The subsequent [60fps implementation pass](60FPS_PLAN.md) adds matched CPU/GPU
telemetry, owner-local wall/top dependencies, spatial native siege pages,
retained actor rigs, generation-stamped path workspaces and separately versioned
presentation preparation. It records before/after results and diagnostic-only
native-AA comparisons without changing normal rendering defaults.

`SiegePresentation` owns render-only actor copies and a per-frame clock. New
commits interpolate from the last displayed position/elevation/walk distance to
the committed endpoint, with a bounded arrival-interval estimate. It never
extrapolates actors through walls or advances damage, cooldowns, RNG or saved
simulation time. Pause freezes the presentation clock; world replacement resets it.
Committed edits are ingested before picking/rendering even before the next
process callback. Facing transitions use time-based quaternion interpolation,
and aimed weapons interpolate from a fixed shot-start angle rather than
repeatedly feeding their previous rendered angle back into interpolation.

Derived statistics/services/finance are warmed on checkpoints or changed
analysis/day state. Garrison navigation preparation requires navigation changes;
footpath/yard preparation requires changed map/path/terrain dependencies.
Captured road-layout inputs are immutable worker requests, and prepared path
packets transfer once rather than reappearing on later combat publications.

Animated MultiMesh groups retain capacity and backing transform buffers, encode
changed transforms and bulk-upload changed buffers. Static troll model parts
reuse original authored data. Cheap wall state comparisons retain unchanged
geometry snapshots and recapture affected wall/tower ladder dependencies.
Individual aimed/mounted-defense updates keep the bulk-buffer mirror current.
Headless Godot does not provide graphical native-buffer readback: those runs
explicitly check encoded transforms and report native checks skipped; graphical
runs verify the actual retained buffers against model/picking transforms.

Water shader and river-activity phases now advance every rendered frame without
regenerating terrain or activity-site catalogues. Ambient effect presentation no
longer has a separate 15Hz redraw cap; expensive spawning remains governed by the
existing effect director. Native resolution, 2x supersampling, 8x MSAA, terrain
residency and the scrolling improvements remain unchanged.

Automatic saves capture a consistent committed checkpoint, then serialize and
rotate backups on a background task. Requests coalesce while a save is pending;
completion marks only the captured revision/time, errors are reported on the
host, and unique temporary files are cleaned up. Atomic newest-backup replacement
preserves the prior newest save on rotation failure. Explicit quick-save remains
synchronous and first drains ordered simulation inputs. Shutdown drains retained
updates and pending autosave before stopping the worker. HUD refresh is dirty-
driven, including layout/zoom changes, while messages and focused inspectors
remain current. Narrow debug controls wrap and retain the shared terminal frame.

The original read-only 858-resident checkpoint (73 attackers, 24 defenders, 968
wall components) was measured graphically at normal zoom, focused on an attacker.
During 15 seconds of Medium-speed operation:

| Measure | Result | Budget/meaning |
| --- | ---: | --- |
| Rendered frames | 558 | 557 frames changed actor poses |
| Frame p50 / p90 | 21.2 / 53.3ms | p90 passes existing 60ms budget |
| Frame p95 / p99 | 55.7 / 70.6ms | **fails added 25 / 50ms smoothness targets** |
| Worst frame | 86.9ms | passes existing 100ms budget |
| Worst host simulation/publication | 8.8ms | not a hard 4ms deadline |
| Worst actor update | 11.0ms | below existing 12ms actor budget |
| Peak / stopping backlog | 4.486 / 4.387 seconds | elapsed time retained, not discarded |
| Backlog drain | 7,678.2ms | zero retries; zero repeated world captures after warm-up |

This demonstrates continuous pose updates and bounded host work, **not** sustained
60fps or real-time Medium-speed simulation throughput. The save still needs more
simulation/GPU work for those goals. A full graphical settlement run also retained
an active-swarm p90 failure around 74-80ms against 60ms; it was not converted into
a pass. The large seed-42 graphical performance smoke passed: cold 357.8ms, frame
p90 17.9ms, actual minimap click-to-render 157.1ms, 279 nodes and road preview
worst 14.2ms. Garrison graphical integration passed rotation, zoom, ladder/body
picking, bow poses, target distribution, physical impacts and cached city geometry.
The deterministic headless full settlement run passed geometry, controlled
presentation, repair, upgrade, selection, construction, growth and narrow-window
checks.
Final focused validation passed 334 tests with six retired glyph-animation checks
explicitly skipped. The graphical wall-network run passed exact retained native
transforms, wall/body picking, four rotations, three zooms, previews, selection,
closure/gates, undo and save/load. It retained separate populated wall-purchase
latency failures: 154.0ms incremental and 204.0ms full-control at 1,000 residents,
against the unchanged 100ms click-to-render budget. Its empty-city incremental
case passed at 87.2ms. These are not all-budgets passing results.

Reproduce the saved-combat diagnostic without replacing the checkpoint:

```bash
godot --audio-driver Dummy --path godot -- --load /absolute/checkpoint.json --camera-performance-test --capture /tmp/combat-cadence.png
godot --audio-driver Dummy --path godot -- --seed 42 --garrison-smoke-test --capture /tmp/garrison-cadence.png
godot --audio-driver Dummy --path godot -- --seed 42 --size large --perspective-performance-test
```

Saved camera diagnostics retain the actual attackers instead of replacing them
with the smaller new-city debug wave. Existing budgets remain enforced; added
pose/displacement and p95/p99 metrics are reported separately.
Native instance/roof batches are retained per existing material group and compared
against complete authored buffers before reuse; this does not add draw groups.
Cached buildings also retain their encoded instance buffers and color-grouped roof
vertices, avoiding repeated per-instance encoding during a full buffer rebuild.
Footpath road clipping, triangulation, captured-ground sampling and relief/indexed
buffer generation share one bounded worker; its Geometry2D calls use thread-local
math arrays, never scene-tree nodes or rendering resources.

Local building/yard changes repair the affected nearest-road distance subtrees.
A distance-guided FIFO pass preserves the exact original source/next-step tie
order, so cached and fresh routing produce identical daily path wear. Road and
terrain changes still invalidate the whole field. Fortification traversal uses
directed cell-edge masks invalidated with wall topology; path compaction leaves
unreachable cached travel fields untouched. On maps without fortifications, large
independent field repairs use at most three participating threads after lazy
step-cost caches have been filled on the calling thread. Workers own their route
arrays; results are published only after joining, and serial/parallel results are
compared exactly in tests. Fortified graphs retain serial repair to avoid
front-loading a complete wall-link cache during a live frame.

The minimap is keyed by physical navigation/terrain changes rather than path wear
or the simulation clock. RGB pixels are uploaded in one buffer, and same-size
updates retain the existing texture instead of issuing a native call per pixel
and replacing the texture every day. Petitions also retain their computed text
until the analysis state or weekly complaint index changes.

Performance is **not guaranteed smooth on every populated scenario**. Early
Debug-siege runs reproduced 600-950ms periodic freezes despite paused drags staying
below 25ms. Isolated updates remove that main-thread daily-update dependency;
background work and its retained time are logged separately. Remaining native
scene reconstruction, cold viewport loading and occasional allocation spikes are
still measured against the original budgets, not hidden behind a good p90.

On the Apple M2 validation workstation, the final normal Debug siege run measured
19-21ms frame p90 during noncombat drags, with worst frames of 60ms at Slow,
115ms at Medium and 43ms at Fast. Combat measured 40.7ms p90 and 72ms worst.
The single Medium overrun exceeded the unchanged 100ms worst-frame budget by
15.2ms; a prior complete Debug run passed every phase. Retained simulation backlog
drained to zero at every phase boundary. Build and 304 coupled core checks passed;
graphical interface, garrison and exact footpath artwork checks passed.

The final supported-map matrix passed camera/control correctness everywhere.
Random medium/large camera runs also passed all performance budgets. Small and
80x48 fixtures retained isolated 131/122ms overruns. Populated LA/SD/CHI/STL
retained worst running frames of 208/183/250/385ms, respectively; cold wide-buffer
crossings reached 249/364/600/413ms. These render findings remain failures against
100ms, not universal smoothness claims. SF running Medium/Fast measured worst
frames of 41/44ms; Slow had one 180ms outlier, while buffer crossing measured 95ms.

The original perspective check retained minimap overruns (large 258ms, SF 508ms
against 250ms) and an SF road-preview overrun (118ms against 100ms). SF batching
remained at 354 render nodes, below the unchanged 512-node limit; large-map
batching measured 320 nodes. Cold scenes passed at SF 1304ms and large 515ms
against 1500ms. Do not classify the larger latency overruns as near-limit successes
or remove them from the benchmark.

Requirements: **.NET 10 SDK** and **Godot 4.7.2 .NET**. The standard Godot edition cannot run C# scripts.
The root [TermCity.slnx](../TermCity.slnx) includes core, Godot and unit-test projects.
The Godot-local solution also remains available for editor integration.

```bash
dotnet build TermCity.slnx
godot --path godot -- --seed 42 --size medium
godot --path godot -- --seed 42 --size small --debug-starter
godot --headless --path godot -- --size SF --seed 42 --dump-map
godot --path godot -- --size small --seed 42 --building-smoke-test --capture /tmp/termcity-buildings.png
godot --path godot -- --size small --seed 42 --milestone-smoke-test --capture /tmp/termcity-milestone.png
godot --path godot -- --size small --seed 42 --woodlot-smoke-test --capture /tmp/termcity-woodlot.png
godot --path godot -- --size small --seed 42 --placement-smoke-test --capture /tmp/termcity-placement.png
godot --path godot -- --size small --seed 42 --perspective-smoke-test --capture /tmp/termcity-perspective.png
godot --path godot -- --size large --seed 42 --perspective-performance-test
dotnet build TermCity.slnx -c Release
dotnet test TermCity.slnx -c Release --no-build
```

### Building depth rendering and comparison

The combined depth treatment is the default in gameplay, placement previews and
rendered model thumbnails: directional shadows on lit terrain, recessed house
openings, deeper stepped eaves, log-built timber defenses and projecting stone-wall details. Logical building
footprints, wall openings, gameplay and saved layouts are unchanged. The shared
default is `DepthStudyArtwork.DefaultTreatment`; original rendering is retained
only as an explicit comparison/benchmark control.

The Debug-only comparison is a private, paused staging scene, not a loaded city.
It does not save or change footprints:

```bash
dotnet build TermCity.slnx
godot --path godot -- --depth-comparison
godot --path godot -- --depth-comparison --capture /tmp/depth-study.png
godot --path godot -- --depth-comparison-smoke-test --capture /tmp/depth-study.png
```

The default 3D treatment applies a darker, less saturated world grade in both
the strategy and founder views. The terminal UI, source textures, and lighting
setup are unchanged.

Compare a timber home, stone home, stone wall/tower/gate assembly, wooden
wall/tower/gate assembly and the canonical Motte and Bailey palisade artwork.
Keys **1–4** switch between original rendering,
lighting only, architectural relief only and their combination (the game default).
The scene starts with the combined treatment. Only one live
3D viewport exists. Switching treatments retains the camera, zoom and deterministic
model variation; changing subjects chooses an appropriate starting zoom.

Use **Q/E** or right-drag to rotate, **T** to cycle tilt, **-/+** or the wheel to
zoom, **R** to reset the camera and **[ / ]** to change subjects. Left-click tests
model picking without editing gameplay. **C** writes four matched, labeled PNGs
for the current subject, named `<prefix>-subject-<1–5>-<treatment>.png`.
The default prefix is `user://depth-comparison/study.png`; `--capture` overrides it.
**Esc** exits the study. Capture controls are temporarily disabled so input cannot
change the camera between images. Capture errors are reported in the footer and
Godot log.
The graphical smoke also writes `-close-subject-4-<treatment>.png` comparisons
of real wooden settlement defenses at normal zoom.

Lighting variants reduce ambient fill, change the sun angle and enable directional
shadows, including a lit version of the existing terrain shader so the ground can
receive shadows. Relief variants use real window/door recesses, deeper stepped
eaves, projecting wall-walk caps and selective stepped stone supports. The palisade
keeps its already-dimensional post geometry as a lighting control. No SSAO,
normal maps or renderer migration is included. Wooden settlement walls and towers
use the same bark tones, coarse grain, shaped log shoulders and rough-cut crowns
as the reference palisade, rather than retaining timber-colored slabs.
Pixel palettes, filtering, antialiasing and the terminal interface are retained.

The comparison smoke checks all subjects/treatments, rotation and zoom picking,
cached camera movement, narrow-window controls, and graphical captures. Run it
graphically to validate images; headless execution cannot validate shadows.
For original-versus-default city-scale measurements, use the existing performance
smoke, adding the explicit Debug baseline flag for the original treatment.
The older `--depth-performance-comparison` flag remains accepted as an explicit
request for the combined default:

```bash
godot --path godot -- --size large --seed 42 --perspective-performance-test --depth-performance-baseline
godot --path godot -- --size large --seed 42 --perspective-performance-test
godot --path godot -- --size SF --seed 42 --perspective-performance-test --depth-performance-baseline
godot --path godot -- --size SF --seed 42 --perspective-performance-test
```

Keep window dimensions and display scaling identical between runs. This measures
the candidate with the same frame, selection, buffered-pan, road-preview and actual
minimap click-to-render budgets as the baseline, rather than benchmarking four
simultaneous comparison viewports.

Pre-promotion prototype measurements on Apple M2 / GL Compatibility, with the performance
harness at 960x800 and canvas scale 1:

| Scene / treatment | Frame p90 (60ms budget) | Minimap click-to-render (250ms budget) | Road preview (100ms budget) |
| --- | ---: | ---: | ---: |
| Large random / current | 15.9ms | 250.3ms | 18.1ms |
| Large random / combined | 16.1ms | 269.5ms | 17.2ms |
| Populated SF / current | 6.0ms | 481.6ms | 163.4ms |
| Populated SF / combined, repeated run | 40.6ms | 412.4ms | 138.6ms |

These are comparisons, not passing performance claims: minimap latency exceeded
budget in all four runs, and both populated-city road-preview runs exceeded
budget. The initial populated combined run reached 843.5ms minimap latency before
the repeat above; retain that first-run finding rather than treating the repeat
as a guarantee. Populated baseline cold rebuild was 2044.2ms against 1500ms;
the repeated combined run was 1237.8ms. No budgets were relaxed.
The isolated graphical study passed all 16 subject/treatment combinations,
rotation/tilt/zoom picking, placement ghosts, visible ground-shadow pixel
comparisons and 640x780 layout. Broader baseline smoke runs separately reported
waterfront-starter placement and Ballista release-timing failures; these are
outside the opt-in art study and are not represented as passing checks.

After promotion, the normal (no comparison flag) performance runs measured:

| Default scene | Frame p90 (60ms budget) | Minimap click-to-render (250ms budget) | Road preview (100ms budget) |
| --- | ---: | ---: | ---: |
| Large random | 16.3ms | 258.9ms | 16.1ms |
| Populated SF | 36.0ms | 428.5ms | 131.9ms |

Frame, selection, picking, buffered-pan and cold-rebuild budgets passed. Minimap
latency remained over budget, as did populated road previews; these findings are
retained rather than weakening the benchmark. Default building rendering, actual
cached submenu thumbnails, graphical depth comparisons and freeform wall-network
checks passed. Promoting relief also exposed reversed clipped wall-cap triangles;
the renderer now normalizes their winding before emission. Original timber walls
resolve their effective material before choosing stone-only supports.
The supplemental woodlot-art smoke still reports a part-count mismatch: its
fixture compares world-sized plots to authored-size artwork. It is not counted as
a passing check.

### Terrain relief, artwork and comparison

The selected production treatment uses balanced materials/terrain-edge relief
everywhere and **3x hills in newly generated random maps** (approximately eighteen
feet maximum). `CityGame.New` assigns the new random-map profile; populated
scenarios retain the original scale. Saves contain an optional `ElevationProfile`;
missing profiles load as `Current`, preserving existing save heights. New 3x
maps retain their profile across save/load and undo. Invalid profiles are rejected
explicitly. This is additive version-two save data, not a rewrite of old maps.

The shared artwork pass also supplies clustered, stepped foliage and trunk
forks/roots, textured rock facets, coarse dressed-timber and masonry materials,
stronger bridge rails/caps/piers/underbeams, recessed workplace/civic facades,
hollow wells and aqueduct troughs, and real forge openings. Roof overhangs remain
pickable. Attached tower projections and disjoint masonry runs avoid coincident
wall/tower faces; canonical model parts are shared by gameplay, ghosts and thumbnails.
Already-dimensional statues, weapon/actor models and completed palisades retain
their established forms. Tree positions/spacing, road widths/centerlines/grades,
logical building footprints, simulation output and terminal UI are unchanged.

Structure picking uses a cached per-owner broad phase followed by the same exact
box/roof tests. Trees and rocks use their actual model boxes and frontmost
occlusion. Feature inspection is separate from terrain-based placement and planar
panning, so leafy crowns do not redirect road/building previews to a trunk cell.
Complete footbridge picking uses actual plank, rail and support triangles.

The Debug-only comparison controls do not change another game or its saved data.
Current building, palisade and natural-feature artwork is present in every candidate:

1. Original terrain and original hill heights.
2. Lighting consistency for roads, bridge decks, cliffs and banks.
3. Balanced broad grass grouping, turf caps and recessed earth strata at current heights.
4. Balanced treatment with 2x hills (approximately twelve-foot maximum hills).
5. Selected balanced treatment with 3x hills (approximately eighteen-foot maximum hills).

```bash
godot --path godot -- --terrain-comparison
godot --path godot -- --terrain-comparison-smoke-test --capture /tmp/terrain-study.png
godot --path godot -- --size large --seed 42 --perspective-performance-test --terrain-performance-treatment DoubleHills
godot --path godot -- --size SF --seed 42 --perspective-performance-test --terrain-performance-treatment DoubleHills
```

The performance flag accepts `Current`, `Lighting`, `Balanced`, `DoubleHills` and
`TripleHills`. It requires an isolated Debug performance smoke and rejects loaded
cities and other comparison modes.

Use **1–5** to select treatments, subject buttons or **[ / ]** for the three
fixtures, **Q/E** or right-drag to rotate, **T** for tilt, **O** for overhead,
**-/+** or the wheel to zoom, middle-drag for planar fractional panning, **R** to
reset and **C** for five matched captures.
The default capture prefix is `user://terrain-comparison/study.png`, separate from
the building comparison. The graphical smoke writes normal and `-close` captures
for terrain/river, village/infrastructure, woodland/outcrop and a nine-model
structures/props gallery, plus a 640x780 narrow-window capture.

Height profiles are per-map `TerrainElevationProfile` values. Debug candidates
can override them with `GameMap.SetPreviewElevationProfile`; the method invalidates
terrain/travel caches and never mutates global constants. Terrain elevation,
maximum picking heights, hill thresholds, bank margins, road grading, foundations
and bridges consume that profile. Fixtures are deterministic private maps.
River/sea levels and logical cell layouts are unchanged. Production profiles
are persisted; private comparison controls do not save or alter normal games.

Lit roads and banks have explicit clockwise-compatible normals. Balanced strata
are inset into existing terrace/shore faces, with turf caps below the unchanged
top planes. Neighboring recessed bands continue across cell seams without internal
fin walls. End-cap continuity uses the same strict inset eligibility as the adjacent
band and its actual land/graded shoulder heights; a cut or a band ending at a
terrace top must close rather than expose the background. Road cut geometry, centerline offsets, widths and grade rules are not
replaced by texture tricks. Actual bank faces participate in candidate terrain
picking. All geometry remains chunked and batched.

The graphical study checks all twenty subject/treatment combinations, visible
terrain picking over rotations/tilts/zooms, overhead, both bridge types, reference
building/feature picking, placement ghosts, cache reuse, profile/save isolation and real
road shadow reception using shadowed/unshadowed pixel comparisons.

The initial fifteen-case prototype measured 16.7-21.2ms
frame p90 against 60ms, at most 0.5ms terrain picking against 50ms, and at most
54 render nodes against 512. The road-shadow pixel comparison found nineteen
darkened road samples outside the reference models' silhouettes.
With the `DoubleHills` candidate, the large random-map performance smoke passed
(237.9ms minimap click-to-render against 250ms; 16.1ms frame p90 against 60ms).
Populated SF remained over budget for minimap clicks (443.0ms against 250ms)
and road previews (151.0ms against 100ms), while its 37.8ms frame p90 passed.
These are disclosed comparison results, not passing claims for the populated
interaction budgets; no thresholds were relaxed.

After the full artwork rollout, the default large-map smoke passed at 16.3ms frame
p90 (60ms budget), 0.9ms picking (50ms), 319 nodes (512) and 229.7ms minimap
click-to-render (250ms). Populated SF retained its original heights and measured
40.7ms frame p90, 4.2ms picking and 353 nodes. Its minimap clicks (430.7ms/250ms)
and road previews (126.7ms/100ms) still exceeded budget. The owner-level picking
index avoids testing every small facade/foliage box for every interaction; no
budgets were weakened.

The full map-art pass passed 147 focused artwork/terrain/road/shoreline tests and
the twenty-case graphical comparison, including the structures gallery, natural
feature picking and smooth panning. A broader persistence/placement/world-scale
selection passed 217 tests with one legacy skip, but retained two world-scale
failures: the old gate-deck assertion requires a centered deck instead of its
actual inward walkway offset, and the large-settlement troll-introduction timing
assertion fails. These checks are disclosed, not counted as passing, and their
unrelated simulation/fortification behavior was not changed by the artwork pass.

### Physical world scale

`WorldScale` fixes one foot at **0.225 scene units**. The unchanged tier-one goblin's
1.0125-unit anatomical crown represents **4.5 feet**; Orc anatomy is 6 feet.
Combat tiers retain existing goblin/Orc health, damage, speed and one-second attack
formulas but no longer enlarge their bodies. `SiegeEnemy` remains neutral attacker
state; `SiegeEnemyDefinition`/`SiegeEnemies` centralize species rules. Wave orchestration
stays in the siege subsystem; there is no generic movable hierarchy.

Building models use their original authored coordinate system at
`WorldScale.ArchitectureScale` (five world units per authored unit). The registry exposes
actual occupied `Width`/`Height` and separate authored `ModelWidth`/`ModelDepth`.
The renderer applies the same conversion to complete models, roofs, openings, props
and picking transforms; foundations use the converted footprint. Floors are authored
independently of population level so stacked homes retain human-usable clear openings.
Do not apply the conversion twice to natural trees embedded in building models.

Material-aware wall barriers are **20/26/30 feet**, with **30/36/40-foot towers**.
`WallDamageLayout` supplies physical widths/depths, damage fragments, wall-walk height
and horizontal bounds to drawing, collision and garrison movement. Main gates use
three shared-health opening cells, a 13.3-foot clear passage and overlapping structural
posts; the passage accommodates grid-aligned human lanes without shrinking bodies.
Gate leaves have raised crossbars and metal fasteners on both faces. They share
damage-aware fragments with rendering and picking and remain below the access deck.
Two-cell corridors reserve future wall thickness, with extra inner access around
towers. Nearby towers shift clear of the gateway rather than leaving a gap in
automatic arrow coverage. Founding validates clear exterior corridors, allowing
grated wall crossings over water while keeping starter sites dry and gate-reachable.
Periodic towers are omitted when their full meshes would overlap a fixed corner
tower; construction reservations use the same placement rule. Pre-fix saves whose
tower flags encode overlapping layouts are rejected explicitly, not silently moved
or rewritten. New or restarted settlements use the corrected spacing.
Archers stand on actual deck fragments, including neighboring tower platforms, not
parapet tops. Guards wait inside gates and corners, leaving ladder approaches clear.
Projectile origins, mounted weapons and placement ghosts share the supported deck
height; actor interpolation includes the previous and current terrain levels.
Deck caps replace the upper body layer instead of sharing its exposed top face.
House plinths and doorsteps use disjoint stone pieces, and hillside supports stop
at the plinth underside. Keep these surfaces nonoverlapping: coincident textured
faces cause striped depth artifacts when the camera scrolls. Settlement smoke checks
foundation overlap, tower-deck picking and cached geometry during fractional pans.
Ground-level timber beams are omitted where the stone plinth already occupies the
same top plane. Checks include differently colored faces, not just stone-on-stone
overlaps, and exercise all four corner towers over 48 fractional pan/rotation cases.
Opaque 3D textures use linear mipmapped anisotropic filtering, retaining their
original palettes and broad patterns without nearest-sampled pixel steps. Closed cuboids cull back faces;
open roof/path meshes remain double-sided. Tree dimensions vary at fine deterministic
precision within the same bounds, rather than repeating five canopy heights that
produce coplanar foliage where neighboring crowns overlap.
Motte and Bailey palisades use individually shaded dark timber posts and interior
braces instead of flat wall slabs. `PalisadeArtwork` varies log girth, depth, inset,
height and five rough-cut crown profiles using a stable building-position seed.
Chamfered shoulders, occasional recessed chinks and notched/broken crowns are real
disjoint volumes, not decals or repeating stacked caps. Thin exposed end grain replaces
the top bark layer; no tip is pasted over a coincident body face. Five bark tones,
coarse elongated scars and broad knots break up repeated wood patterns.
Texture color is applied once, retaining mipmapped filtering and cached material batches.
Models, picking and construction thumbnails share these parts; overhead sprites use
the same darker palette. Wooden settlement walls, towers and gate posts share this log generator. Their
visual parts are clipped to canonical damage fragments; tower skins follow the
outer perimeter instead of creating solid or nested interior slabs. Supporting
log tops remain level below the existing decks, while exposed crenellation crowns
are rough-cut. Decks, gate fittings and water grates retain their physical
positions; inner braces and end grain use the darker shared timber palette.
Drawing, exact picking, selection, wall/founding ghosts and construction thumbnails
consume the same visual parts. Fire surfaces are selected from exposed log tops,
and burned timber retains coarse charred grain. Stone and reinforced-stone walls
keep their masonry treatment. Logical wall footprints, walkway support, heights,
health, damage bands and upgrade rules are unchanged.
The wall-network smoke verifies this path on actual settlement walls, freeform
joins, water crossings, gates, mounted weapons and canonical construction
thumbnails. Its graphical palisade fixture measured 13,987 timber parts in 114
cached render nodes, 0.1ms camera sync, 7.1ms picking and 16.8ms frame p90
(budgets: 512 nodes, 50ms sync/picking, 60ms frames). The current large-map
performance smoke passed, including 205.0ms minimap click-to-render against
250ms. Populated SF still exceeded the existing minimap and road-preview
budgets: 437.1ms against 250ms and 129.3ms against 100ms, respectively; its
35.0ms frame p90 passed the 60ms budget.
New random maps space natural trunks at least 18 feet apart using seeded,
non-row-ordered placement priorities. Woodland clusters remain, but full-sized
crowns no longer grow from adjacent 4.4-foot cells. These are actual feature
placements, not hidden render-only trees; clearing and inspection match what is
drawn. Existing saves and hand-authored scenario woodland are not rewritten.

New default random maps reserve 12.5% of dry land for seeded forest regions and
12.5% for hill terrain. Centers now use approximately one per 24,000 eligible
cells, bounded to 1-32, instead of one per 12,000 bounded to 2-64. The same
coverage is concentrated into fewer, broader irregular regions; small maps can
have one substantial area. Forest coverage describes the regions,
not trunk-cell or literal canopy coverage: candidate density is 55% inside and
0.1% outside, followed by the unchanged trunk-spacing and shoreline rules.
Default water generation precedes regional hills; optional river canyons consume
the same hill budget. Forest/hill masks are generation-only data; no new zones,
region labels or save layers are added. Custom hill/scatter generators retain
their original noise behavior unless `GeographicRegions` is explicitly enabled.

Tree, stone and mud trolls append species IDs. Deterministic `AppearanceSeed` controls
stable 8-11-foot individual stature; `TrollArtwork` emits distinct original silhouettes.
Species profiles vary durability, damage, movement and attack cadence without adding
special powers. Body-aware exterior movement checks terrain, buildings, wall bounds
and swept mixed-species collision; route floods account for each large species'
actual radius. Spawn positions also avoid ground defenders. Only front-rank attackers
can reach a wall. Blocked first approaches and forced goblin-only waves defer pending
monster introductions without producing invalid saves. Troll arm strikes pivot at the
shoulder and match their physical contact distance.
The permanent 1,000-person introduction uses a saved one-time warning/forecast.
Neutral save members retain JSON names **`Goblins`** and **`NextGoblinId`**.
New-layout round trips and undo are supported; pre-scale random-world layout migration
is out of scope. Prepopulated scenarios retain their original building/road definitions
through `GameContent.ForScenario`, without moving or enlarging their placed objects.
Cross-scenario loads copy the definitions rather than mutating the live registry.

Dirt/cobbled/King's Road surfaces are **1/2/4 cells** wide. Canonical offset edges still
drive reservations, cut/fill walls, shoulders, bridges and picking. Mature trees are
roughly 20-34 feet tall, and bridge rails are human-height. The sidebar retains a
visible minimap and scrolls overflowing reports instead of collapsing navigation
to zero height in populated settlements.

Historical examples, not a universal medieval standard: original eastern sections
at [Conwy](https://en.wikipedia.org/wiki/Conwy_town_walls#Architecture) were about
**12 feet**, [York](https://en.wikipedia.org/wiki/York_city_walls) generally has
**13-foot masonry on earth ramparts**, and
[Avila](https://en.wikipedia.org/wiki/Walls_of_%C3%81vila) averages **39-foot walls**
with principal gate towers about **66 feet** high. That example range supports a
20-foot fantasy barrier as plausible scale; it does not prove an 11-foot creature
cannot climb. The explicit game rule requires trolls to breach intact walls.

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --filter 'FullyQualifiedName~WorldScaleTests|FullyQualifiedName~SiegeEnemyDefinitionTests'
godot --headless --path godot -- --seed 42 --size medium --world-scale-smoke-test
godot --path godot -- --seed 42 --size medium --world-scale-smoke-test --capture /tmp/termcity-world-scale.png
godot --path godot -- --seed 42 --size medium --settlement-smoke-test --capture /tmp/termcity-settlement.png
```

The world-scale smoke authors a new 1,000-person populated fixture on a large map,
measures the existing perspective/minimap budgets and a 120-attacker mixed swarm,
then verifies five-species picking over four rotations and three zooms. The ordinary
large random-map performance smoke remains a separate check. Smoke audio is silent.
Paid 10,000-population playthroughs use regional layouts of 480x288, 560x336 and
640x384 cells: small pre-scale maps do not contain enough physical land for that goal.
They retain the original population target, paid purchases, positive-treasury and
no-loan requirements. The guide searches beyond crowded local neighborhoods for
replacement civic sites and restores full service funding when a wealthy mature city
stalls on happiness. It tries smaller service buildings when larger upgrades do not
fit, and retains existing providers instead of removing capacity before distant
replacements have arrived. No population, treasury or unlock values are injected.
Use Release outputs for these long simulation runs. Set `TERMCITY_PLAYTEST_OUTPUT`
to retain progress/complaint logs and final worlds, including failed attempts for diagnosis.

### Settlement and siege validation

The new settlement route is **G > Motte and Bailey enclosure**. Its first click anchors
one corner; pointer movement or cursor keys resize the opposite corner, and a second
click/Enter purchases the complete enclosure atomically. Garrison uses the shared
construction catalog, canonical model thumbnails, statistics and Add/Cancel actions,
with the same terminal framing, tooltips and narrow-window scrolling. Manual zoning
and the existing city scenarios retain their legacy behavior.

The siege debug preset preplaces one Guard Post and one Archer Barracks, using
normal paid placement after establishing its 100 residents and before filling
workplaces. Both have valid interior sites clear of gate approaches and recruit
their ordinary four-person rosters. Their footprints are reserved before spreading
homes; an undersized enclosure fails explicitly rather than omitting a garrison
or reducing the 100-resident population. Plain settlement debugging remains unchanged;
same-seed siege restarts recreate both garrisons.

Desktop `--debug-settlement` and `--debug-siege` launches request exactly 64x64
walls through `SettlementDebugSetup.DefaultWallSize`. Interactive `--debug-siege`
stages a real cave scout sighting, then pauses with the camera on the returning
scout before it reports. Camera and minimap performance diagnostics retain their
existing siege fixture. `SettlementDebugSetup.Create`
discards unsuitable maps and regenerates with consecutive seeds until the complete
preset fits, rather than reporting a terrain placement error or shrinking the walls.
Starter-site and housing-capacity checks use the same gate facing. Only placement
failures trigger retries; invalid dimensions, insufficient starting funds and presets
that cannot fit even on clear land still report configuration errors. The clear-land
feasibility check uses a disposable map, never the played terrain.
Desktop generation runs off the UI thread and can be cancelled by closing the window.
Graphical startup skips Godot's static splash. The cave and looping goblin run
appear together on the first loading-screen frame while the initial city or
debug settlement generates on a worker. The loading frame reports the current
stage and disappears when the map UI is ready.
The accepted seed is stored in the game and saves; regenerated starts log
`TERMCITY_DEBUG_SETTLEMENT_REGENERATED` and show the seed and retry count in the UI.
Explicit siege dimensions and restarts retain their requested/current dimensions.
Restarts use the same regeneration factory and only replace the existing game after
the entire preset succeeds. Normal map creation, loaded saves and manual founding
do not regenerate.
Internal integration fixtures may still use the capacity-checked size search.

```bash
godot --path godot -- --seed 42 --size small --debug-settlement
godot --path godot -- --seed 42 --size small --debug-siege
godot --headless --path godot -- --seed 42 --settlement-smoke-test
godot --path godot -- --seed 42 --settlement-smoke-test --capture /tmp/termcity-settlement.png
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --filter 'FullyQualifiedName~Settlement'
```

Settlement state and siege rules live in the UI-independent core. Save version 2 has
an optional settlement section; pre-scale footprints are not migrated. Combat advances on the
simulation clock and respects pause, focus suspension and game speed. Drawing and
picking never advance combat RNG. Wall/goblin meshes have their own batched scene
roots; combat and health updates must not invalidate terrain or rebuild the city.
`PerspectiveCity.Siege.cs` renders palisades, stonework, gate openings, towers, mounted
weapons, goblins and projectiles; `TerminalMap.Siege.cs` handles health bars, weapon-range
circles and the overhead representation. Minimap combat markers do not rebuild its
terrain texture.

`TowerDefenseArtwork.cs` owns shared oil/stone station geometry, front-hinged
cauldron poses and gravity-driven drops. Towers keep two stations per primary
exterior face and append one station in the forward outer gap of each available
adjacent face. Already occupied faces and the ladder-access face are excluded.
Straight towers have four stations; original corner towers have five. Existing
station indices remain stable, and the saved-attack validator accepts the expanded
bounded index range, including orphaned releases. Each release still uses one
station and the existing damage/reload, not simultaneous extra attacks.
Stations sit between the merlons, with a four-step access flight and connected raised
platforms; ordinary walls retain a single position. Previews, picking and selection
bounds use the same parts as the city renderer.
Generated corner/junction towers use their full tower platform for weapon placement;
their short logical anchor spans are not subject to ordinary wall-span length checks.
Health, unlock, gold and existing-defense checks still apply.
Cauldrons tip over the outside edge and pour a connected sheet that reaches a
ground-level station footprint. `DropAttackLayout` defines oil's 1.5 x 1.5-cell
strip and rocks' 1 x 1-cell area. Stone racks release staggered tumbling stones;
Drop acquisition measures the unchanged reach from the actual station, not the
tower center: full-scale attackers stop at body-aware contact beyond a center-based
2.5-cell radius, which otherwise prevents oil from defending its own tower base.
Footprint membership and obstruction still constrain every candidate and victim.
each attack applies damage once at the first ground contact, not once per stone.
Oil uses a single connected folded-sheet mesh with shared cross-sections, animated
width/edge undulation and a thinning stream. A dark amber, partially translucent
non-emissive material replaces the gold cuboid chain that read as a laser beam.
Three coarse teardrop splashes lift from ground contact while oil is arriving;
they are bounded visual droplets, not projectile hits or extra damage ticks.
The mesh updates with siege actors, not static city/fortification geometry.
Its ground artwork
spreads over 0.18 siege seconds through five connected, disjoint broad bands,
clipping the corners inside the fixed damage footprint instead of popping into
a square decal. Both map views share this pool layout; reduced motion uses its
full static pose. This cosmetic growth does not add damage ticks or change reloads.
`CombatProfiles` and `WallDefenses` centralize fighter/mounted damage and intervals.
`SettlementAttacks` handles fixed drop snapshots, direct swept first-hit projectiles,
arcing trebuchet impacts with 360-to-90 radial falloff and guard contact revalidation.
`SettlementAttackSave` preserves stable attack IDs, world release/landing geometry,
age and applied flags. Source removal retains released attacks; debug reset clears
them. Current network saves without the new list load it empty; old cosmetic traces
are not reconstructed as damage. Save cooldown validation accommodates the new
10/14-second reloads, and fighter windups share the persisted attack lifecycle.
Moving pot parts update cached MultiMesh slots and their pick volumes; attacks
must not rebuild the city or static fortifications. Pause freezes the motion;
reduced motion uses static ground impact guides. `TowerDefenseSmoke` exercises
real attacks, access geometry, connected oil, delayed contact, stone drops and exact footprint sizes.

`CityGame.Development.cs` replaces bailey zoning with demand-driven site scoring.
All trades compete for shared interior land; only constructed footprints receive
internal R/C/I classifications for the existing simulation indexes. Site selection
preserves worn paths, an inner repair alley, gate clearance and flood-reachable access
to every interior building. Land value and crowding choose broad courtyard homes,
compact houses, stacked shanties or inner-wall housing. Shanties are new infill only:
crowding must not automatically replace existing homes with shanty towers. Wealthy
weekly redevelopment preserves households instead of manufacturing population. New building registry entries are
appended, preserving existing save IDs; load migration clears only vacant bailey zones.
`SettlementDevelopmentTests` covers sites, trade mix, wealth, crowding, wall preservation,
artwork and deterministic persistence.

`CityGame.Settlement` derives the map's footpath bounds on founding and load. Bailey
journeys connect building perimeter/yard cells, ignore road destinations, and use a
shortest-edge spanning forest within the reachable interior. Footpaths still wear
gradually and persist; loading older baileys trims outward trails at the wall.
Legacy city and bridge-path behavior remains unchanged when no settlement is present.
Fuel pollution uses the building-aware `CityServices.PollutionRadius` helper in both
simulation and range guides; fuel sources are capped at six cells without changing
smoke intensity, industrial emission ranges or commons cleanup.

`Main.DebugSiege.cs` owns the Debug Siege map-edge toolbar. It is gated by the explicit
session mode, uses `TerminalFrame` and the shared terminal button theme, and wraps at
narrow map widths. Its text input consumes gameplay shortcuts while focused.
Labels, inputs and buttons default to 20 logical pixels. Right-sidebar body and camera
text uses 22 pixels, with 24-pixel headings/zoom controls; its minimum width is 320.
The demand section is removed, but simulation forecasts and growth reports are unchanged.
The minimap yields vertical space before readable city text; unusually short windows scroll.
`--interface-smoke-test --capture /tmp/termcity-interface.png` isolates 960/640 layouts
at 16/20/28 font scaling, enlarged debug controls, duck/rail ordering, camera controls,
friendly picking and rendered sub-tick cadence from the broader settlement art suite.
Core debug wave/clear/repair actions remain Debug-build-gated, use ordinary session
snapshots for paused undo, and only invalidate siege rendering. Forced waves replace
the current swarm atomically, honor the 120-attacker save limit and use the normal
dry-land routing and milestone scaling. Restart uses the existing progress guard and
restores the same-seed preset, including its initial camera focus and population.
The settlement integration smoke covers button actions, keyboard isolation and
960/640-pixel layouts; `DebugSiegeControlsTests` covers gating, validation, persistence
and restart semantics.

Debug wall width/height inputs are applied through the guarded same-seed restart.
Explicit dimensions use exact rectangular placement, not the default 64/56/48/40/36
fallback search. Validation happens before replacement, so rejected dimensions or a
failed dry-land/cost search preserve the live city. Ordinary restarts retain the
current debug enclosure dimensions.

`CityGame.SiegeWaveStarted` switches the simulation to Slow (1x) for every new natural
or forced wave. Remaining fixed-step time is rescaled when that speed changes.
Friendly defenders and death animations request continuous map redraws even when no
attackers, projectiles or repair crews are active. Garrison smoke checks actual rendered
soldier positions between fixed ticks at every speed, frozen pause and city-cache reuse.
Wall purchases invalidate travel/services but preserve road and city-artwork caches when
no natural features are cleared. Feature clearing still invalidates the map artwork.
Stationary wall-pointer updates reuse their preview until money, map or siege state
changes. Collinear enclosure corners are simplified without dropping source wall IDs;
travel relaxation skips blocked-edge work when a candidate cannot improve the route.
Ordinary wall model parts are cached, and coplanar top clipping uses spatial broad-phase
candidates while preserving exact polygon subtraction and original cutter order.

Wall purchases batch topology invalidation across all their span/tower additions and
gate replacements. Defender paths are reset once per purchase; session game-change
notifications wait until the wall action finishes so no intermediate territory state
is exposed. Validation, treasury changes, travel/service refresh, territory, and undo
remain synchronous and atomic.

The renderer keeps stable-ID geometry snapshots, including exterior orientation and
tower ladder dependencies. A net-new addition reuses unchanged wall buffers, picking
transforms and highlights, appending only purchased components. Instance buffers retain
bounded spare capacity (at most twice the used count); animated weapons update both
the rendered buffers and retained transforms. Cap clipping retains ordered spatial
cutters and uploads only changed color surfaces. Changes to existing geometry,
closures that redirect catwalks, gate removal/replacement, damage, terrain, material
upgrades, undo and load take the complete-rebuild path. Tower joins whose ladder
geometry changes also use that safe fallback; these are not claimed as incremental
speedups.

`--wall-network-smoke-test` compares incremental picking transforms, cap triangles,
UVs and actual MultiMesh buffers against fresh full rebuilds, including a first
extension, closure, gates, damage/fire, repair, terrain foundations, gradual/completed
stone, tree clearing, undo and load. Short-click timing measures the first rendered
frame containing visible purchased walls, rather than a preview or buffered pan.
Per-purchase diagnostics separate snapshot, validation/mutation, notification/service
refresh, territory, chained preview/UI, and wall synchronization costs. Service time
is nested inside notification time and must not be added to it again.

### Short-wall optimization measurements

Apple M2 / GL Compatibility, native 1440x900 window, three chained three-cell purchases:

| Fixture | Comparison | Worst click-to-first-render | Wall synchronization |
| --- | --- | ---: | ---: |
| Complex 128x128 wall network | Fresh pre-optimization baseline | 136.1ms | 39.8-41.0ms |
| Same network | Optimized, final repeat | 109.9ms | approximately 5-7ms |
| 256x256 map / 1,000 real residents | Forced full-render control | 310.6ms | approximately 51ms |
| Matched populated fixture | Incremental rendering | 246.8ms | approximately 1ms |

This is approximately 19% less end-to-end latency in the complex fixture and 21%
in the populated comparison. The populated control uses the same new synchronous
simulation code but deliberately rebuilds all wall graphics; it is not an old-build
baseline. Its cloned initial city and purchased wall endpoints match the incremental
fixture. Rendering regenerates three new walls rather than 262-268 existing walls
in the complex scene, or 511-517 in the populated scene.

The first fully checked optimized run measured 107.3ms in the complex scene and
327.5ms versus 263.5ms in the populated control/comparison; retain those observations
alongside the repeat above. The existing **100ms** benchmark remains unchanged.
The final complex result exceeds it by 9.9ms; populated placement still exceeds it
by 146.8ms. Populated service routing (roughly 135-155ms) and territory refresh
(roughly 42-45ms) dominate the remaining cost. Incremental routing and asynchronous
placement were intentionally not included in this optimization.

Graphical geometry equivalence, tower pivots at four rotations/three zooms, timber
thumbnails and narrow-interface/troop-input checks passed. The related unit run
passed 226 checks and skipped seven retired checks; the separate seed-1 starter
battle-duration test still left an attacker alive after its 60-second limit,
including when repeated independently. That test exercises a new siege preset,
not wall purchases; no battle-balance change is part of this work.
The separate large random-map regression measured 17.0ms frame p90 and 251.5ms
minimap latency against 60ms/250ms budgets. Populated SF measured 38.8ms frame p90,
419.9ms minimap latency against 250ms and 123.6ms road preview against 100ms.
Those performance runs remain over budget where stated; no thresholds were weakened.

Before this optimization, the focused three-cell wall regression on Apple M2 / GL Compatibility measured **66.4ms
click handling and 128.5ms click-to-first-render**, against a **100ms** render budget,
in the 128x128 complex-wall fixture at 1440x900. The render check remains over budget
by 28.5ms; it is not a passing performance claim. Geometry, rotated/zoomed picking,
water crossings, atomic undo and actual cached timber thumbnails passed. The separate
960x800 large random-map benchmark passed (16.2ms frame p90, 239.9ms minimap click,
13.0ms road preview). Populated SF retained its existing overruns: 425.9ms minimap
click against 250ms and 111.1ms road preview against 100ms; frame p90 was 39.4ms
against 60ms. No benchmark budgets were relaxed.
`GameSession` forwards/rebinds the cue across game replacement without replaying it
on load or undo; startup and debug restart announce their newly created first wave.
`BattleHorn.cs` synthesizes the original mono horn PCM. Playback shares SOUND mute,
volume and focus behavior with placement sounds, and smoke-test audio remains silent.

Siege simulation remains fixed-step (0.1 siege seconds); at Slow/1x that is five
combat updates per real second. `SiegeEnemy.cs` defines the mutable attacker instance
for both goblins and orcs; `SiegeEnemyDefinition.cs` owns their explicit health,
damage, attack interval, movement speed, body scale and collision-radius rules.
`SiegeEnemies.Get(kind)` provides shared immutable definitions. `SettlementState.Enemies`
owns the live instances; settlement siege code still schedules waves and resolves
combat, while crowd and garrison code retain their distinct movement rules.
Save JSON deliberately retains `Goblins` and `NextGoblinId` through explicit property
names. Founded settlements now require the explicit wall-network schema described
below; the old rectangular settlement representation is not migrated.
There is no general movable base class.

### Editable wall networks and arrival eligibility

Right-clicking an actual enemy model commands the selected living defenders, or every
living defender when the selection is empty. Ground right-clicks still require a
selection for movement; otherwise they retain the ordinary context menu.
Shift-click adds troops and Shift-drag draws an additive, screen-space freehand
selection polygon. It does not pan or edge-scroll the camera; global mouse motion
and release finish the gesture across map boundaries. Esc/focus loss cancels it.
Ctrl/Command-drag remains available for ordinary map areas.
`--interface-smoke-test` checks the drawn circle, additive mixed-unit selection,
gesture cancellation, real enemy picking and selected-versus-all attack orders.

Wall-run clicks on visible towers use the picked tower ID and its exact center,
not the ground cell behind the roof. The originating tower is excluded from
endpoint tower snapping, so the preview can pivot within its footprint. Other
towers still snap endpoints exactly, and ordinary angle constraints are unchanged.
While the pointer is over the originating tower model, its roof-height plane drives
the heading instead of terrain behind the tower; ordinary terrain picking resumes
once the pointer leaves the tower.
The wall-network smoke checks roof clicks and all four pivot directions without
rebuilding city geometry.

Garrison walkways reserve a 1.3-unit inward catwalk with offset actor
positions behind the parapet. Only intact towers have access ladders; gates and
gate wings never do. Ground-to-wall routes use tower ladders, while gate passages
remain walkable at ground level and their decks remain connected wall walkways.
Idle archers face the exterior side of their actual wall or away from the tower's
inward access ladder, not a fixed world heading. Walking, climbing and aiming at
live enemies retain priority. Ground-level idle archers look away from the bailey
center; guards retain their previous idle pose. This is visual-only and adds no
saved facing state or simulation changes.
The interface smoke checks actual visible archer transforms on walls/towers at
four camera headings and both close zooms, live/dead target handling, walking
priority and the existing 12ms actor-update budget. Facing unit tests also cover
all three wall materials and reversed concave extension runs.
Garrison travel uses 3.5 units/sec
and ladder ascent 2.4 units/sec, with nearest-enemy facing and distinct patrol posts.
Shared ladder/rung and climber offsets keep bodies on the exposed side, facing
the rungs. Ground-to-wall and wall-to-ground routes use the same ladder face.
Descent first moves to the ladder at deck height, then lowers vertically before
walking away; ascent uses the same exposed anchor. World-height preservation and
foundation-relative ladder tops handle terrace differences. Climbing limbs reach
toward the rungs, and archers must finish stepping onto supported deck space before
firing. Existing saved paths need no new traversal fields.
Automatic archers distinguish threat acquisition from immediate shot availability:
failure to find a clear in-range shot must not discard a live assigned threat.
Changing threats interrupts stale automatic routes, while explicit player orders
remain authoritative. A screened in-range shot falls through to movement rather
than freezing the archer at its current post. Transient route-target tracking is
recomputed on load without changing save fields. Ladder height steps reserve body
clearance, and already-overlapping saved allies can separate at normal movement
speed rather than mutually blocking forever. Saved archer path validation accepts
fortification-supported walkway cells over water but still rejects open-water
swimming and ground soldiers without an actual bridge.
Automatic archers and guards share weighted threat coverage. Candidate cost is
`(other assigned troops + 1) / ThreatWeight`, with weights 4 for every troll
variant, 2 for Orcs and 1 for Goblins. Equal costs retain an existing assignment,
then prefer distance and stable IDs. This is a preference, not absolute priority:
reachable lower-ranked threats still receive coverage. Explicit attack orders
are never reassigned but count toward coverage; move-ordered units do not.
New archer assignments require an in-range shot or a reachable supported bow post;
guards require reachable interior ground or visible melee contact. Unreachable
high threats do not prevent engaging weaker enemies. Assignments rebalance after
kills and converge when fewer enemies remain.

Peaceful archer patrols reserve reachable supported spots across the connected
wall network: one per corner, then one per remaining tower, then balanced extras
with body-clear deck positions. Connected extension corners qualify; disconnected
fortifications do not. `SettlementPatrol.cs` reuses movement/support geometry and
checks structural routes without treating a passing ally as a permanent obstacle.
Roster, orders, staging, map and topology changes refresh allocation; stalled
routes can retry at bounded intervals. Stable allocations are retained, including
after recruitment finishes; old clustered saves are redistributed on their next
simulation update. Guards keep ground patrols. A breach must not delete living
rosters or invalidate their saves merely because established land is no longer
enclosed.

The first Orc warning stages both rosters along the announced wall, including
both adjacent corners. Guards use interior ground without blocking gate access;
archers use elevated supported posts. Optional `FirstAssaultSide` and
`FirstAssaultLastOrcId` save fields retain that staging through the first assault
and end it when its living Orcs are gone. Missing fields remain valid for old
saves. Later live Orc routes can guide idle staging without filtering out other
combat candidates: weighted targeting and explicit orders remain authoritative.
When combat ends, ordinary corner-first archer patrols and guard ground patrols
resume. The existing one-time warning highlight is unchanged.

The independent Debug garrison smoke avoids running unrelated enclosure
construction checks before exercising troop behavior:

```bash
godot --path godot -- --size medium --seed 42 --garrison-smoke-test --capture /tmp/termcity-garrison.png
```
Ground ladder faces and landings are chosen from the structural enclosed interior,
with lateral offsets at corners and no exterior-ground fallback. Short tower-side
ladders start at connected walkway height and finish at the tower deck; matching
parapet openings, route anchors and climb poses share their geometry. Tower support
takes priority over overlapping wall cells when routing height changes.
Walkway/parapet sides for added walls follow closed structural faces, independently
of drawing direction and mounted-weapon facing. Open runs and internal partitions
prefer the founding town's side; collinear ties use a stable world-axis direction.
Artwork topology and side lookups are cached until walls are added, removed or
structurally changed, so breaches do not flip surviving catwalks. Placement previews
include proposed enclosures. Collision fragments are invalidated with structural
changes, and actor routes use the same inward offset as the rendered decks.
Gate routing distinguishes the ground passage from its upper walkway; only tower
transitions can change between ground and wall travel.
Arrow projectiles include crossed fletching. Transient `SiegeDeath` records capture
arrow, blade, crushing, oil and fall deaths immediately when damage resolves; their
visual playback does not delay combat or become a selectable living actor.
Patrol post IDs survive saves; blocked routes replan without losing body separation.
Corner/junction towers are generated in the atomic run preview and validated before
purchase, with center snapping inside the tower's visible footprint.
The interactive wall tool snaps endpoints to the nearest 0/30/45/60/90-degree
direction in each quadrant, projecting the pointer onto that direction. Nearby
tower centers take precedence for exact connections. Preview and chained purchases
use the same snapped endpoint; low-level construction and saved spans retain
arbitrary-angle support, and gate rotation remains unchanged.
Ladders are part of cached fortification batches rather than per-frame actor work.
Tower parapets/merlons leave a 0.9-unit clear ladder opening. Actor attack poses reuse
`SiegeMotion.AttackSwing` for guards. `ArcherArtwork` instead drives an articulated
bow pose from the unchanged 0.3-second windup and 1.5-second interval: raise/draw,
cheek anchor, release, follow-through, lower and nock. Two-link arm solves preserve
upper/forearm lengths, bow tips keep a constant-length two-segment string taut,
and the held fletched arrow disappears at committed release. Archers use
a side-on shooting stance; ready/reload hand paths stay outside the coat.
Regression checks test the actual oriented arm/hand box volumes against the
rotated torso and head through 1,501 poses, permitting only the shoulder socket
attachment. Limb thickness, hand and torso sizes are shared with the renderer.
The bow is stowed
while climbing; reduced motion uses static ready/aim poses. Actor batches and
correctly oriented pick boxes update without rebuilding fortifications or changing
damage, target assignment or projectile snapshots. Native close-ups cover all
phases at two camera angles and zooms. Death rendering reuses enemy
species artwork and preserves troll appearance seeds; slain actors are removed from
picking immediately while the bounded transient death list animates. Both map views
draw these effects. Clipped extension top faces use Godot's front-facing winding,
covered by native checks and inspected deck captures.

`World/WallNetwork.cs` derives a canonical planar graph from actual straight spans:
T/X intersections split connectivity, collinear overlap is deduplicated and bounded
faces determine enclosure. The road tool's anchor/preview/confirm/re-anchor workflow
is reused, but roads' logical staircases, smoothing, partial placement, bridges and
terrain grading are not reused as wall simulation.

`SettlementNetwork.cs` owns stable wall IDs, spatial and traversal caches, founding
wall affiliation, established territory and gate-accessible arrival eligibility.
The original `Bounds` records founding provenance; `WallBounds` is only a spatial
envelope. Growth does not use either rectangle as membership. Whole plots must fit
eligible land and actual clearance. Separate retained territory keeps existing
households and paths alive after a breach. Both new development and vacancy refilling
are gated; births and ordinary non-settlement scenarios are unchanged.
`SettlementState.ReachableLand` supplies the shared physical flood for both
territory discovery and construction access: traversable gates and nearby dry
land are included, but only connected closed interior cells become arrival plots.
`SettlementAccessError` keeps proposed construction from stranding existing buildings
and identifies the blocked building/coordinates. Its baseline graph, per-plot
checks and inspection results are cached against city and wall-topology revisions.
The production candidate scoring is unchanged. Diagnostics reuse its type, footprint,
land-value and clearance rules without sorting every world candidate on each hover.
`GrowthDiagnostics.ForSettlementCell` describes empty unzoned land, and zone/report
vacancies are nonoverlapping, access-checked sites rather than merely geometric fits.
Eligible-site text explicitly leaves final selection to normal demand/site value.
The settlement native smoke checks real extension households and the existing status
tooltip and Growth report at 960- and 640-pixel window widths.

`CityGame.WallConstruction.cs` validates whole purchases before editing anything,
quotes net new Euclidean length and builds bounded-length health sections.
New runs cost 20/80/200 gold per unit at wood/stone/reinforced tiers, matching the
base cost plus existing material upgrades. New sections during a purchased upgrade
use its target tier and do not reorder the stable upgrade queue. Gate cutting and
removal are temporarily rejected during that upgrade. Explicit gates fit actual road
widths/angles; road gates remain explicit and water-wall crossings use shallow
arched bases with submerged iron grates rather than road bridges.
Corner and non-collinear junction towers are automatic, previewed and checked for
clearance before placement. The one-unit rendered span cadence matches established walls.
Removal and insertion preserve surviving damage percentages rather than healing
neighbors. Undo and new-format saves preserve IDs, geometry, material, health groups,
repair latches and established land. Unsupported old rectangular settlement saves
fail explicitly and are left unchanged.

`WallDamageLayout` supplies oriented collision, fragments and terrace foundations.
`WorldScale.HasDryTowerFootprint` checks the complete tower base, not only its
anchor cell. Terrain-aware founding and junction previews/purchases omit wet tower
sites while retaining ordinary walls and their closed network spans. New saves
preserve these terrain-dependent founding flags; existing saved water towers remain
loadable and are not silently removed or refunded.
`WallWaterLayout` trims only wet body columns to a shared shallow watercourse arch
(0.3-unit clearance plus up to 0.55-unit rise), preserving dry artwork. Iron bars
extend 0.65 units beneath logical water level and use the same rendered/pickable
fragments as collision. Dry-bank foundations must not fill these openings.
Founding previews, purchases and debug searches use the selected gate side and
dry physical flood when choosing starter footprints; no starter may seal the
others' sole route. Water-wall saves retain logical terrain, without new save fields.
These crossings do not add traversable water, erase terrain, change flow, add roads
or bypass bridges; gate placement remains land-only. Territory and construction
reachability seed their physical flood from actual usable gates, not an arbitrary
central island that can become separated by a river.
`SettlementFootbridges.Advance` runs through `TravelRoutes.WearPaths`, with a
resident requirement and one construction project at a time. It searches from
gate-reachable dry land to another bank in the same connected closed region,
limits cardinal crossings to eight water cells and checks every segment against
actual fortifications. The four-increment project preserves water and requires no
gold or RNG. Completed spans integrate with pedestrian/service routes, garrison
ground travel, path wear/links and arrival reachability without becoming roads.
Optional `Footbridges` save records validate alignment, length, terrain and progress;
older saves load with none. Perspective and overhead render planked decks, railings
and supports, with a workman at the unfinished edge. Actual elevated deck triangles
provide perspective ground picking. Inspection reports progress or blocked work.
Rendering, full-surface ray picking, selection, previews, overhead view and minimap
use that geometry. New coplanar top faces use disjoint convex subtraction through
the existing zone/footpath polygon helper; they do not overlap at T/X joins.
Selection uses the picked stable section ID, including intersecting spans sharing
a map cell. Mounted oil/stone stations follow the actual span tangent; R flips a
new span's defended face. Route/spatial caches invalidate on structural passability
changes, not camera movement, selection or cosmetic repair animation.

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --filter 'FullyQualifiedName~WallNetworkTests|FullyQualifiedName~WallConstructionTests'
godot --headless --path godot -- --seed 42 --size medium --wall-network-smoke-test
godot --path godot -- --seed 42 --size medium --wall-network-smoke-test --capture /tmp/termcity-walls.png
```

The native check exercises on-screen diagonal picking across four rotations and
three zooms, selection without geometry rebuilds, actual angled gates, connected
enclosure eligibility, atomic chained purchases and save/undo round trips.
The default render cap is 60 FPS. On this workstation the 30-FPS cap produced
large presentation stalls despite actor/simulation work remaining within budget;
raising the cap avoids those stalls without reducing 2x supersampling or 8x MSAA.
Explicit `--fps` values are still honored. Untextured static box colors share
lit/unlit instance-color batches; textured materials keep their existing sampling.
`SiegeMotion` interpolates transient previous/current
goblin positions and gait per rendered frame. Projectile traces extrapolate their
known flight between ticks and orient to the trajectory. Rendering neither advances
simulation RNG nor changes travel speed/damage. Committed arrows, ballista bolts and trebuchet shots
use a shared visual elapsed clock for windup release and travel in both map views.
Flight progress excludes windup and post-contact retention and clamps at contact;
damage and cancellation remain authoritative fixed-tick simulation decisions.
Legacy projectile lifetime progress and oil/rock drop animation remain separate.
Actor transform lists and MultiMesh
instance buffers are reused; motion does not rebuild city or wall geometry.
Reduced-motion settings retain location/facing but suppress bob, sway and hammer
animation.

`SettlementRepairs.cs` owns deterministic continuous civilian repairs, including during
combat. Health per siege second is `12 + 0.24 * population + 9 * occupied industrial
buildings + 3 * active service buildings`, or zero without residents. Breaches precede
lowest-health-percentage sections; combat may redirect the crew when another section
is at least ten percentage points more urgent. Otherwise targets are completed.
Combat-ending ticks do not immediately heal a fresh breach. Optional saved repair
target/phase fields preserve old version-2 compatibility; fractional wall health
stores work already done. Paid/debug repairs clear stale crew targets.
Walls remain visually intact above 85% health. Civilian repair animations begin at
80% health and stay enabled for that shared section until it reaches 100%, even
after it recovers above 80%. Repair, bucket-water and masonry crew visuals are
suppressed in both map views until the enemy list is empty; health recovery,
repair priorities, paid upgrades and their progress still advance during combat.
After battle, the saved latch shows the crew until the wall is fully repaired.
This visual latch is saved; older saves infer it from
current health. Actual damage, repair speed, priorities and costs are unchanged.
Both perspective and overhead views use `VisibleRepairingWall`; `RepairingWall`
continues to report actual repair work, including invisible minor repairs.

`SettlementGarrison.cs` owns finite building rosters, gate-based ground/wall routes,
automatic combat and temporary move/attack orders. Both recruiting buildings unlock
at 100 souls and have four-person rosters (global limit 64), two-second recruitment
and eighteen-second casualty replacement cooldowns. Troops never teleport to walls;
archers climb tower access ladders and soldiers defend inside gate/corner posts.
Recruitment uses perimeter cells connected to the gate, not isolated pockets beside
large barracks. Soldiers wait outside the opening so archers retain ladder access.
`GarrisonCommands.cs` keeps transient selection separate from persisted simulation
orders. `PerspectiveCity.Garrison.cs` batches troops and uses actual model-volume
picking with building/roof occlusion. Selecting actors never invalidates city geometry.
Selected goblins, Orcs and all troll species show their live species name and health
in the bottom-left inspection status. Selection is transient and clears on map
selection, Escape, death or replacement of the city; defenders retain their ordinary
move/attack commands.
Perspective wall/tower selection frames enclose their rendered geometry rather than
logical anchor cells. Equipped towers frame and tint the mounted weapon itself;
its frame sits at the model's actual base, not above the tower crest. Placement
ghosts share these bounds and mounting origins. Building/yard and road outlines
retain their existing footprint behavior; changing selection does not rebuild city
or fortification meshes.

`SettlementOrcs.cs` plans one deterministic, reachable first-Orc approach from the
250-person milestone. The next natural wave includes Orcs as soon as the permanent
250-person milestone is reached; short warning time does not defer the introduction.
Only that first approach is forecast. Scout scheduling never gates species eligibility,
and pending saves with the former extra-wave delay are normalized when play resumes.
Explicit forced Goblin waves remain Goblin-only, and physically blocked approaches
still wait rather than spawning Orcs through obstacles or beyond the map.
Forecasts and actual Orc spawns share body-clear route checks through the first
physical melee contact. A corner tower cannot be walked through or counted as a
different wall frontage. Orcs need the normal six-cell exterior arrival run and
do not use the legacy near-wall fallback; Goblin/Troll behavior is unchanged.
Clear breaches remain valid routes. Pending forecasts are rechecked after load
or map/topology/wave changes, without re-running the scan every frame. Invalid
forecasts are revised to a viable side or withdrawn with a scout report; saved
wave/side fields keep their existing format.
Explicit species control health, body radius, movement and attack damage independently
of population tier; mixed swarms remain under the existing 120-attacker cap.
`SettlementGarrisonSave.cs` and optional fields in `SettlementSave.cs` validate
unit ownership, rosters, commands and species and retain legacy version-2 defaults.
`SettlementGarrisonTests` proves three-seed early recovery, directional Orc defense,
rosters, walking/climbing, orders, warnings and exact persistence.
`SettlementUpgrades.cs` purchases the whole next material atomically, then upgrades
one shared wall section every three siege seconds. Stone unlocks permanently at 250
souls and reinforcement at 1,000; another purchase is rejected until the current pass
finishes. Existing material and health remain until each section completes, at which
point its shared health pool is rescaled once, preserving damage percentage and
breaches (200/450/800 health per constituent cell). Construction runs without residents, before the first wave and during
combat, but pauses with the simulation. Optional save fields retain target material,
completed sections and fractional work; undo restores both payment and construction.
`MaterialFor`/`ProgressFor` and cell-query equivalents expose mixed-material walls.
`WallUpgradeArtwork` adds broad courses of stone over the existing wood, followed by
iron reinforcement over stone, using the existing box batches and damage fragments.
Graphical smoke captures walking and repair poses and measures active
120-goblin frames against 12ms actor-update and 60ms frame-p90 budgets.

`SettlementCrowd.cs` shares the exterior route flood between spawn planning and
legacy-save separation. Spawn positions honor tier-scaled body radii; requested
debug counts fail atomically if the reachable ground cannot fit the swarm.
Front-to-back, ID-stable movement uses swept relative-motion checks, including
already moved neighbors, so interpolated poses cannot cross or overlap at merges.
Blocked units wait behind the front rank instead of attacking through it. The
saved route format remains unchanged; load-time migration preserves attacker IDs,
health and simulation RNG while relocating old overlaps onto valid exterior routes.
The melee pose has strike/recoil/rest/wind-up phases, with a pivoted weapon and body
lunge rather than a barely visible arm oscillation. Existing damage cadence is unchanged.

`WallDamageLayout` provides deterministic, health-banded wall/gate/tower fragments,
ragged crests and rubble. Perspective picking uses those fragments rather than an
intact wall box. Mounted weapons follow the surviving crest. Flames begin strictly
below 0.33 health fraction (including zero), are batched separately from static walls,
freeze when paused and retain a static pose with reduced motion. Repairing extinguishes
them immediately at the threshold; fire has no simulation damage or spread.
Repair civilians use doorway-scale bodies with separate hammer handles/heads and
carried boards. The settlement smoke checks damage stages, all three materials,
fire thresholds, pause/reduced motion, restoration and city-geometry cache reuse.

`GameSession.AreaOverlaysVisible` defaults false; VIEWS / AREAS enables vacant zoning
and service/weapon guides consistently in perspective, overhead and the minimap.
Simulation zoning and independently selected map tints are unchanged. Smoke fixtures
that inspect area geometry explicitly opt in.

Debug Siege searches capacity-checked 64/56/48/40/36-cell enclosures unless dimensions
are explicitly requested; explicit dimensions never silently fall back.
`WallSections` enumerates shared-health anchors; `Walls` retains per-cell geometry,
picking, reservations and weapon slots. Original ordinary runs share health across three cells and stop at every
tower/gate. Shared pools preserve the combined per-cell strength. New saves validate
matching member health; legacy saves preserve the lowest member health fraction so an
existing breach never disappears. Repair/upgrading work converts shared pools once.
The map draws one health bar per section and raises selection/defense placement outlines
above tower crenellations. These indicator changes do not rebuild city geometry.
Selected structures reuse their exact box transforms and roof triangles in a separate,
depth-tested warm highlight pass. This covers the full selected wall span and mounted
weapons without tinting neighboring structures or rebuilding city/fortification batches.
The pass is cached until the selection or relevant geometry changes. Overhead sprites
and wall sections use the corresponding subtle tint; placement previews remain separate.

Blocked goblins periodically search collision-clear cardinal exterior routes to a free
wall frontage. Actual melee reach, rather than only the original route destination,
determines their attack target. Swept body separation remains authoritative during
movement; reroute cooldown and longer exterior routes persist in siege saves.

Replace `godot` with the executable path when needed; on macOS it is often
`/Applications/Godot_mono.app/Contents/MacOS/godot`.
Game arguments follow `--`; [GodotOptions.cs](../godot/GodotOptions.cs) handles seed, size,
load, frame cap, map dump, help, smoke tests and optional screenshot capture.
`--help` and `--dump-map` are headless-safe and exit without creating music/UI resources.

All projects target `net10.0`, with nullable references and implicit usings enabled.
Godot uses `Godot.NET.Sdk/4.7.2`; tests use VSTest/xUnit v2.
Generated `bin`, `obj`, `.godot` state and export outputs are ignored.

`GameSession.MapNavigationAllowed` distinguishes non-modal placement tools from modal
confirmations. Building, road and traffic-circle tools retain camera zoom/rotation/tilt,
minimap navigation, pan gestures, overlays and edge scrolling; ordinary dialogs and
confirmation previews still block map navigation. During building placement, brackets
rotate the building and Shift+brackets rotate the camera. Middle-drag takes precedence
over pointer-following placement, so panning cannot move or accidentally place the ghost.

`--debug-starter` is an opt-in Debug-only preset for a new random map. It places one
Town Well and one Woodlot within 32 cells of the generated starting spur, designates
18-20 complete realistic residential plots nearby, suppresses the initial guide, and starts
unpaused. The initial camera is centered on the residential rectangle and retains that
focus through startup viewport/layout changes without adding a selection highlight.
User camera navigation releases the startup target. It uses normal placement checks and
gold costs without altering terrain or roads.
An invalid or cramped setup fails explicitly; the flag cannot modify a loaded city or be
combined with populated scenarios, map dumps or smoke tests. Normal startup stays unchanged.
After validation finishes, launch the final passing Debug build without smoke-test arguments
so the interactive game remains open rather than exiting with the validation process.

### Windows rendering and resize checks

[project.godot](../godot/project.godot) keeps the Compatibility renderer, with
`rendering/gl_compatibility/driver.windows=opengl3_angle` selecting ANGLE / Direct3D11 only on Windows.
This reduces the native OpenGL resize stall without adopting the Vulkan path that crashed during
live resizing. Other platforms retain their default drivers. Native OpenGL remains an explicit
fallback via `--rendering-driver opengl3`, placed before the game-argument separator.

The graphical smoke test checks large resizes and maximize against a one-second budget on ANGLE.
[WindowsResizeSmoke.cs](../godot/WindowsResizeSmoke.cs) also exercises native enter/sizing/paint/exit
messages and window-size changes on the test window, without moving the system cursor or interacting
with other applications. It restores the original bounds, checks city data is unchanged, and emits
`TERMCITY_WINDOWS_RESIZE_OK`. Headless and non-Windows runs skip native Windows calls.

These checks do not establish stability during physical edge dragging. Rapid live resizing has
also been reported to hang with ANGLE: mouse input remains captured, opening Task Manager releases
the mouse, but the game stays frozen. No managed exception or graphics-reset event was found in
the observed logs. A native rendering/driver wait and a UI-thread deadlock remain unconfirmed
possibilities. Avoid aggressive automated GUI stress on an interactive desktop.
For diagnosis, keep the frozen process alive and use Task Manager's Details view to create a
memory dump of the specific game process before ending it. Keep dumps local; they contain process
memory. Inspect native and managed thread stacks rather than inferring the cause from resize timings.

## Architecture

| Area | Responsibility |
|---|---|
| [src/TermCity.Core](../src/TermCity.Core) | World layers, content registries, terrain generation, scenarios, simulation, session workflows, rendering data and saves |
| [godot](../godot) | Scene tree, desktop UI/input, map/minimap drawing, display settings, synthesized music and engine integration checks |
| [tests/TermCity.Tests](../tests/TermCity.Tests) | Simulation, generation, scenarios, persistence, session, rendering, grid/options and music synthesis tests |

`CityGame` owns rules, money, calendar, growth and lazily cached statistics/road service.
`CityProgression` owns the shared City Grew! stages, permanent building gates, unlock descriptions
and next-step coaching. `CityGame` records peaks independently of any session or guide setting.
`GameSession` owns cursor/camera/selection, zoom level, messages, previews, undo, prompts,
save/load/autosave guards and feedback. It has no Godot dependency.

Accelerated default-rules gameplay regression tests cover two seeds on each random map size,
using paid actions, no loans and a mid-play save/load. They take up to about an hour on large maps, so CI
skips them as part of the `Extended` test tier; run them locally. The target is the final 10,000-person milestone:

```bash
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --filter 'Category=Playthrough' --logger 'console;verbosity=detailed'
```

See [the playtest report](PLAYTEST.md) for measured game-time equivalents and balance decisions.

`Main` connects session events to desktop controls. It remains one Godot `Control`, attached through
[Main.cs](../godot/Main.cs) in [Main.tscn](../godot/Main.tscn), with cohesive partial files:

| File | Responsibility |
|---|---|
| [Main.cs](../godot/Main.cs) | Startup, frame processing, session notifications, focus, shutdown and smoke-test orchestration |
| [Main.Audio.cs](../godot/Main.Audio.cs) | Streaming music, placement sounds, volume/mute controls and audio resource cleanup |
| [Main.Display.cs](../godot/Main.Display.cs) | Preferences, font/window sizing, layout, HUD/status refresh and city-name editing |
| [Main.Dialogs.cs](../godot/Main.Dialogs.cs) | Menus, modal construction/sizing, tabbed prompts, choice help and dialog keyboard navigation |
| [Main.Construction.cs](../godot/Main.Construction.cs) | Left construction icon rail, category catalogs, statistics/description panels and placement entry |
| [Main.Input.cs](../godot/Main.Input.cs) | Gameplay keys, pointer/trackpad/pinch gestures, selection, panning and edge scrolling |
| [Main.Effects.cs](../godot/Main.Effects.cs) | Effect setup, level/celebration controls and redraw scheduling |

Fields live beside their owning behavior. The partials share the same scene instance and private state;
they do not introduce extra nodes, controllers, subscriptions or a second lifecycle.
`LoadPreferences`/`SavePreferences` handle the shared display/audio settings file.

`TerminalMap` and `TerminalGrid` implement the terminal-styled cell display; they are Godot presentation
components, not a console frontend.
`CityPanel`, `CityMinimap`, `CitySplit` and `TerminalFrame` provide sidebar sections, overview,
bounded divider resizing and closed double-border rendering. `SidebarReport` supplies the reduced
City table and semantic colors without a Godot dependency. `CityReport.ZoneDetails` is shared by
Demand hover tooltips, weekly/growth reports and the full-rules health report.

## World and content

`GameMap` stores flat layers indexed by `y * Width + x`: terrain/feature/road type/building IDs,
road booleans, zones, households and path wear (0-12). Sparse road/zone index sets keep simulation work proportional
to built cells. `SetRoad`, `SetZone` and `ClearCell` maintain them; loading rebuilds them.
`BuildingType.Width/Height` define player-placement footprints. `PlanBuildings` tiles the
expanded selection, rejecting blocked buildings atomically. `GameMap.BuildingFootprints` and a
sparse cell-owner lookup associate occupied cells with one building; `ServiceCells` contains
only its anchor. Zoned buildings also register complete footprints: new homes
normally use 1x1 plots, as do stalls and workshops in both rule sets. Deterministic
appearance-size preferences are 80% 1x1, 8% 1x2, 8% 2x1 and 4% 2x2, falling back to
the registered minimum when space is constrained. All default zoned building tiers fit
within 2x2; civic footprints remain independent.
Woodlots render as fenced, packed-earth firewood yards rather than tree groves.
`WoodlotArtwork` supplies shared block-built geometry with low rails, a front gate,
stacking pallets, and stepped cords with contrasting bark and cut ends. The canonical
menu thumbnail and city renderer use the same model; the legacy pixel sprite also
shows the fenced stacks. Footprints, clean-fuel capacity, costs and upkeep are unchanged.
Residential models choose a stable coordinate-derived medieval archetype: thatched cottage,
timber gable, stone croft, burgage, longhouse or weaver's house. These share coarse
clean half-timber walls, with three or four thick
roof steps assembled from small blocks instead of smooth pitched faces or long strips.
`HouseAppearance.Parts` supplies four square corner posts, joined sill/floor/eaves beams,
intermediate bay posts and uniform recessed plaster panels. Frame pieces meet without
intersecting duplicate trim; no diagonal braces or checker-colored wall tiles are used.
The frame and openings share `HalfTimberFacade` and `HouseBlock.WallPanel` so doors/windows
remain centered and clear the structural beams. Broad corner timbers, floor bands, square windows
and a single door replace fine trim, dormers and awnings.
One-cell houses remain the norm; 1x2/2x1 homes extend their roof ridge along the long axis.
Selected 2x2 styles add a low adjoining block around an open courtyard corner, without
overlapping wall masses. Larger plots never increase wall height or roof pitch.
Their open plot margins contain dirt approaches; facade layout favors a few readable windows
and structural beams over dense repeated trim. `HouseYardLayout` assigns each home one whole
adjacent free cell for a decorative lawn, stepping path, flower bed, vegetable bed and low fence.
Assignments are deterministic across saves, mutually exclusive, and stay within designated
residential areas; unzoned land, water, trees, other buildings, actual road shoulders and
existing footpaths are never chosen for a new yard. Established gardens take priority over
later footpaths: general wear cannot cross them, and shared ribbon/cap polygons are
clipped at the garden edge. An owned front garden may provide its existing central
walkway to the house entrance; beds remain in their assigned cell, clear of the
0.56-world-unit aisle and matching fence gap. Any sideways approach bend occurs
inside the building plot rather than across the planted beds. Old wear is retained in saves
without being painted over a garden. The yard's graphical
elements pick their owning home. Yards do not change saved footprints, growth rules, capacity
or household counts. The first chosen yard cell is stored per house in `GameMap.HouseYardCells`
and persisted in saves; it never relocates when neighbors, roads or footpaths change. A blocked
or dezoned yard hides rather than selecting a replacement cell, and can return only in its
original location. House upgrades preserve the assignment, even if an expanded footprint
covers it; demolition clears it. Older saves without yard metadata assign a fixed cell when
first rendered. Their grass replaces the vacant-zone overlay only in
the rendered yard cell. Yard assignments are cached until the map changes; camera movement
and selection changes do not recalculate them across the entire city.
The reverse yard-owner index makes route blocking constant-time; assignment, demolition
and garden visibility changes invalidate cached footpath routes.
Natural footpaths avoid all hill terrain, including level terrace tops and collapsed hill
remnants beside roads. Ordinary roads on hills and general service travel remain usable.
Footpath routing also rejects off-road transitions across height changes above 0.12 world
units and checks actual road-deck heights before choosing an approach. Legacy worn paths
are hidden on hills and split at those barriers instead of reconnecting across
cliffs. The renderer also rejects any ribbon triangle whose sampled ground-height span
exceeds that threshold, preventing steep strips on road cut walls or terrace faces.
General service travel, road grades, bridges and terrain geometry remain unchanged.
Selecting any part of a house or its yard outlines the whole property, including all cells
of larger saved houses. `HouseYardLayout.Outline` removes shared cell edges, so the highlight
is one closed outer boundary rather than separate boxes or an oversized bounding rectangle.
Dragged area selections retain their rectangular outline; property highlights only rebuild
the indicator layer, not city geometry.
Households live only at the anchor,
and population, jobs, taxes, supply demand and pollution count each building once.
Land is walkable without road access. Area effects originate at the anchor.
Saves retain explicit footprints; service buildings without them are rejected on load.
`BuildingType.FootprintAt` swaps width/height for odd quarter-turn rotations. Placement validation,
quotes, hill costs and confirmation all use that same rotated footprint. Building previews retain
their rotation when moved; `[` / `]` rotate the building while placing it, not the map.
Nonzero orientations are stored sparsely by anchor in `GameMap.BuildingRotations`, persisted as an
optional save dictionary and removed with the building. Older saves default to zero rotation.
The perspective renderer rotates the original model around its footprint center without stretching
its proportions; roofs, walls and picking volumes share the transform. Foundations follow the
actual occupied terrain cells, not the rotated model's local coordinates.

Vacant zones reuse `CellRenderer.RenderZone` for the foreground/background palettes,
reachability dimming and active map-overlay tint, not its legacy shade glyph. The perspective
renderer uses a cached 8x8 texture with solid 2x2-pixel checker blocks, repeated as four checks
per world-cell side. Terrain-following surfaces are independent of cursor selection or placement
indicators. Colored checks alpha-blend at 58% opacity; alternating gaps remain about 11% opaque.
The terrain stays visible without stippling, fine linework or a heavy solid backing.
`ZoneOverlayArtwork` shares the legacy colors, including dimming and overlay tints. Occupied and
dezoned cells have no vacant overlay.
Perspective smoke checks real zoning/dezoning actions, saved designations and actual marker pixels
at all four camera headings, including raised plots; it also checks building fronts and picking
at all four building orientations.

Residential perspective models use `HouseAppearance.At` for deterministic palette, proportion,
roof-direction and stepped-roof variants, with occasional low wings and broad chimneys.
Visible residential walls use dark, flat-colored half-timber frames and a single muted
plaster color per house. Square posts span the wall height and horizontal beams stop
at the posts, keeping corners clean. Roofs retain batched cuboids about 0.20 cells across,
with muted whole-block color variation rather than repeating fine textures on each face.
The existing 32x32 plaster, roof and masonry textures remain available to workplaces and foundations.
Broad timber corners/eaves, square window surrounds and solid roof
caps provide depth without fine facade framing. `BlocksOnPlot` supplies the same wall masses
to the model and hillside foundations; every roof step uses batched boxes. Picking uses the
actual recessed panel, frame and wall-core boxes, plus the exact solid union of each tiled
roof course. Step edges remain accurate without ray-testing every roof voxel; openings
and yards retain their own picking volumes.
Appearance depends on anchor and
building level, so reloads do not shuffle house variants. Other building models are unchanged.
On hills, residential foundations follow the inset house/wing walls and intersect the existing
terrain as stepped stone lower levels. Deep exposed sides have lower windows; shallow changes
remain masonry footings. Houses no longer receive full-plot wood supports or floating plot slabs.
Upper floors remain level, and terrain, simulation capacity, placement rules and costs are unchanged.
Perspective smoke checks lower-level support/picking at four camera headings, rotated foundation
alignment and unchanged terrain heights, and captures a hillside house for visual inspection.

`GameContent` combines terrain, feature, building and road registries. Types receive compact byte
IDs in memory; saves resolve their names instead, allowing content reorderings.
Default zones are Residential, Commercial and Industrial. A residential household stores adults,
children and seniors; occupied businesses contribute income but not population.

`CellRenderer` composes terrain, features, zones, buildings and roads into glyph/foreground/background.
The road tool (T) draws a line at any angle between its two ends (`CellLines.Between`, four-connected so the simulation can follow it); the preview carries just the cells on the line. Straight runs and diagonal staircases are drawn as straight lines (`RoadCurves.Straighten`), rounded only at real bends.
Road clicks commit the hovered stroke immediately on left-button press; they do not reset
its anchor and silently discard the shown segment. A held click can preview a further
extension, committed on release only when the pointer moved; an ordinary click release
never charges or commits twice. Pointer motion and arrows update the endpoint and Enter
supports keyboard construction. Successful strokes retain `_lineRoad`
and reanchor at the endpoint instead of exiting the tool. Esc/Finish exits; right-click resets
the starting point without leaving placement. Fixed traffic-circle placement also persists.
Each stroke remains separately quoted, validated and undoable; failed placements keep
their preview/type and spend nothing. Area-road confirmations transition into the same tool.
Pointer starts/endpoints over a highway's outer selectable band resolve to its actual
logical road owner in construction mode only; ordinary cell selection remains physical,
and keyboard endpoints can traverse both bands without snapping back.
Nearly parallel strokes within the combined rendered road widths and shoulders are
rejected atomically (15-degree tangent tolerance). Collinear endpoint extensions and
logical-cell upgrades are exempt; regular crossings and angled junctions remain legal.
The explicit rejection reason is shared by live previews and `BuildRoad`.
Paused undo is available while building and resumes the selected tool after restoration.
Perspective previews extract the prospective network with planned road overrides and reuse
`RoadMeshLayout` plus `RoadSurfaceMeshes` for actual type colors, pixel textures, raised
borders, widths, joins, grades and bridges. Preview meshes are indicator-only, slightly
raised/translucent, and limited to affected visible chunks; they never modify map layers
or rebuild the existing city while the pointer moves.
Preview triangles are clipped to prospective footprint/type/bridge/grade differences
from committed roads. Existing road meshes are never repainted as translucent ghosts;
no-op strokes emit no preview geometry. The preview remains separate from picking.
Planning is computed once per endpoint update and reused for the quote. Prospective
clearance and preview mesh generation retain complete nearby paths while excluding
distant roads, so joins/curves stay exact without rebuilding unrelated city geometry.
The perspective performance smoke measures live road-preview endpoint updates against
a 100 ms budget and asserts that they do not rebuild existing city geometry.
Roads may cross and branch but never run side by side: `CityGame.PlanRoad` (via `RoadRules.Plan`) lets a stroke touch another road only where it runs into it or at its two ends, and never completes a 2x2 block of road (`CompletesRoadBlock`). It also refuses a new junction within `RoadRules.JunctionSpacing` cells of an existing one. Quote, build and the line preview all use that plan, generated maps lay highways first and then the street grid as strokes through the same rules (`CityMapGeometry.Grid`), `RoadSeparation.RemoveFragments` drops tiny detached scraps, and `RoadSeparation.Apply` clears generated roads that form 2x2 blocks (dropping the humblest road where the neighbours stay connected). In `RoadCurves`, `Pair` decides which arms of a junction run through it (highest rank first, then straightest), so a diagonal highway stays one curve; `Join` moves each branch end onto the host curve and, unless the meeting is nearly square, `Ramp` bends it into a quadratic merge along the host. Zoomed out, `RoadVectorLayer.Weight`/`Opacity`/`Shown`/`RankOpacity` thin, fade and (at stride 8+) drop the minor roads, while top-rank highways always keep a narrow bed and a thin double line (`HighwayBedHalf`, `HighwayLineOffset`, `HighwayLineHalf`) so they stay a backdrop.
At four-way junctions where pairing would create opposing bends, only the main road continues
through; the other arms join it as branches. This prevents independently rounded curves from
pulling apart despite connected map cells. `RoadCurveTests` flood-fills the rendered road pixels,
including seed 1981019679 at 160x96 in normal and 2x zoom, to check visible connectivity.
Road glyphs use cardinal neighbor masks; generated highways leave each interchange along a compass arm and then run at any angle as four-connected staircases.
Every road type is drawn as a curve when `vectorRoads` is passed (any zoom level, no overlay; `BlockSampler.VectorRoads`
and `TerminalGrid` pass it, the minimap does not and stays glyph-based): the cell is left blank and
`RoadCurves`/`RoadVectorLayer` supply the picture. Network connectivity remains four-connected.
Where roadbeds overlap at a merge, the higher-ranked road retains its pavement and
line colors, including the smooth-min fillet and antialiased outer edge. This prevents a minor branch's smoothing ramp from painting a gray
patch along its highway host; equal-ranked overlaps still use the nearest path.
`Rendering/RoadGeometry` is built once per `RoadNetwork` revision from shared `DrawnPaths`, also reused
by `RoadVectorLayer`. It reserves whole cells intersecting the actual `RoadMeshLayout` surface
polygons, for every road type including disconnected roads. `RoadType.WidthCells` is one for dirt,
two for cobblestone and four for King's Roads; shoulders, cut/fill edges, bridges and picking derive
from those same offsets. Width is measured in square world-cell space, not terminal pixels.
King's Roads use tangent circular arcs with an eight-cell target radius in world space for broad highway bends; minor-road
curves use a compact one-cell radius so right-angle local roads retain straight, grid-aligned legs.
Mesh simplification pins transitions into and out of cardinal straight sections; it cannot
replace a straight leg with a slightly diagonal chord that blocks neighboring plots.
Junction joins intersect the host along the approaching road's existing cell axis instead
of moving a whole straight leg toward the nearest point on an angled host. If the host
does not cross that axis, only a short junction connector may leave it. Cell-straight mesh
sampling preserves constant coordinates exactly, avoiding floating-point spill into a
neighboring cell's placement clearance.
Intersections remain ordinary intersections. Automatic growth and player building placement reject
partially occupied cells. Road placement and widening check prospective curves against occupied
and zoned plots before quoting, previewing or committing. Existing overlaps are not demolished.
Even-width centerlines are offset by half a cell so straight road edges coincide with whole-cell
boundaries. A single highway anchor covers a 1x2 or 2x1 band, not three partly occupied bands.
Road costs, upkeep and weekly capacities (6/20/60) remain per centerline cell, not per width cell.
`RoadCurves.Extract` traces roads as paths that run straight through junctions, cuts a path where the road type changes
(`SplitByType`, so each stretch keeps its own colours and the seam is hidden by a one-cell overlap), then straightens,
resamples and smooths each (a branch reaches the host centreline so three-way junctions merge without a separate end cap). `RoadVectorLayer`
rasterises 16x16-cell chunks with a signed-distance field per path, blended across paths with a smooth minimum so
junction corners get fillets. The bed is opaque out to the outer edge of the two edge lines (`BedHalfWidth`), so it hides
terrain glyphs and water; chunks are drawn after the terrain glyph pass. When zoomed out (`Stride` > 1) chunks are
rendered at `Render(chunkX, chunkY, scale, stride)`, covering stride times the map area at the same on-screen width.
Ambient sprites (cars, walkers) follow the drawn curve: `IAmbientWorld.Snap` projects their position onto `RoadGuide`'s
segments (filtered with `FollowRate` so they glide), and speeds are the `AmbientLife` `*Speed` constants.
`godot/TerminalMap` caches the chunks as textures and draws them between the cell backgrounds and the glyphs.
Player road strokes accept water cells and render them as bridges instead of
silently skipping the crossing. Buildings and zones still reject water.
Interrupted water-crossing strokes quote zero cells and show no valid preview cells;
confirmation reports the blocked bridge without charging or laying a partial crossing.
Selected areas that cross water use the selected start/end cells as one ordered
road stroke, not a rectangle of scattered road strips. Preview, quote and commit
share that stroke. A blocked water crossing fails before changing any cell or
charging gold; it never builds disconnected approaches or an isolated deck.
Perspective crossing previews outline the stroke cells, with blocked cells marked
red, instead of outlining the entire enclosing rectangle.
Local roads retain their normal colors and speed benefits.
`BlockSampler` chooses representative visuals for coarse zoom, prioritizing buildings, zones,
roads, water, hills, features and open ground. `CellInspector` supplies bottom-line details.
Recurring week-summary messages are not displayed in the bottom bar; completed-week
results remain available in Weekly Report. Cell details, action feedback, important
warnings and save-path metadata retain their normal status displays.
Session saves and autosaves include map camera coordinates and zoom. Loading
restores that view, clamped to the current viewport/map bounds, without following
the old cursor. Older saves without view metadata retain the previous default behavior.
Placement ranges appear only on valid building locations; existing-building
ranges are suppressed during placement so occupied/blocked cells show no coverage preview.
Selected/previewed building ranges use a cached radial texture with a uniform 32%
opacity throughout the defined coverage area. The fade starts at that boundary
and reaches transparency at 125% of the radius. For services these are approximate
timely-response guides, not coverage limits. Pollution and air cleanup alone retain
the circular screen-space falloff, accounting for the 12x22 cell aspect ratio.
Pollution cleanup is applied after all sources, independent of map order.
Selected buildings show the concise `Active` status in green. Disconnection, missing
Right-clicking any building footprint cell opens a terminal-styled Building Status
table. It shows connection, status, upkeep, capacity and coverage, with Area menu
and Close actions. Granaries also show active storage, city reserves/storage limit,
food consumption, hunger/famine, purchases/import capacity, season and harvest.
Right-clicking empty land retains the usual area menu. Disconnection, missing
Table-dialog footer actions reserve at least 96x36 pixels and their full label
width plus style margins, preventing clipped buttons from collapsing in horizontal rows. Disconnection, missing
Shift-click selection retains the original anchor but replaces its opposite
endpoint, allowing shrinkage or changing direction instead of unioning old bounds. Disconnection, missing
supplies or zero funding show their specific problem in red; reduced funding/service
and scheduled removal show yellow warnings. Current error/warning messages retain
precedence, and Game Menu metadata keeps its neutral color.

## Generation and scenarios

Random `MapGenerator` stages are deterministic from the seed:

1. Terrain generators ordered by generator order and type ID: hills, then water.
2. Highway/interchange generation.
3. Natural-feature generators: trees and rocks.

`GameRandom` uses independent seeded stage streams so changing one stage does not shift another.
Perlin noise controls terrain coverage. The default hills cover about 17%; water generators
produce sea edges, bays, lakes, deltas or meandering rivers plus smaller bodies.
Random highways are long intercity through-routes spread across potential settlement regions,
not short spokes radiating from a hub. Primary routes follow coverage envelopes along the longer dimension, with stronger
meanders and individually randomized bend locations rather than visible fixed lanes.
Candidate scoring favors substantial curvature instead of the shortest nearly straight
line. Secondary intercity corridors enter from varying edges, select scattered land joins,
and end on an existing trunk; they do not all cross every primary route into a Cartesian
lattice. Crossing and terminal approaches share the ordinary road rules. Diagonal approaches
to water are adjusted into straight bridge reaches and then resume their intended corridor.
Standard square small/medium/large maps normally use 3/4/6 corridors.
The explicit coverage target is at most 96 logical cells of unobstructed Manhattan distance
from every buildable cell to the nearest highway centerline. This fixed two-screen reference
does not depend on the user's current viewport, zoom or monitor, and does not create a
simulation connectivity gate. Coverage checks include corners, center and all other land.
Highway-centerline density budgets are 2.5% for maps up to 15,360 cells and 1.5% for larger maps,
with a minimum budget of the long dimension plus 16 cells for thin maps.
Candidates commit atomically through `RoadRules.Plan`, rejecting blobs, near misses and
crowded junctions. Water crossings stay straight; a bounded straight fallback within a
primary band preserves coverage when curved candidates cannot cross water.
Seed determinism and named-city scenario layouts are preserved.
After rasterizing random highways, the generator aims for three to six spaced waterfront
dirt-road spurs, scaling with map size, with each end within six cells of any water body and a
clear, level 4x4 settlement plot beside it. Short straight spokes are preferred; a bounded
land-only search can reach a shoreline around obstacles. The whole stroke must pass
`RoadRules.Plan` before it is committed, preserving junction spacing, connectivity and
the highway count. Spur length is separately bounded; adding dirt spurs does not increase
the highway density budget. New routes preserve the clear settlement plots of prior spurs.
Candidate scoring favors shorter, more central usable sites without imposing a center gate.
Waterless or unsuitable all-water/all-hill maps retain ordinary stubs.
`HighwayGenerator.StartingSpur` selects the most central water-adjacent dirt-road tip.
Fresh sessions/restarts center there; the initial viewport resize preserves the target
instead of moving it to a screen edge. Explicit camera movement, loading and undo clear
the one-shot startup target, so saved camera state and user navigation remain authoritative.
Generated starter streets remain minor-road spokes beside the long trunks. Bridges never bend.

Water generation follows lightweight landscape rules rather than a fluid simulation.
Most river sources favor approaches across the short axis of their receiving lake or normal
to an edge shoreline. The last part of a river can widen laterally into its mouth; receiving
water keeps its body identity, so an inlet cannot consume a small lake or bay.
Existing flow fields keep river travel downhill, avoid cycles and leave lakes/seas level.
About 30% of river-bearing random-map opportunities add broad hill banks around a river
reach. Hill terraces can remain high on both sides of a classified river, forming a steep
canyon without raising the water or creating repeated waterfalls. Ordinary lake and sea
shores retain their existing hill-boundary treatment. Canyon terrain and river flags persist
through the existing map layers; named-city layouts are not rewritten.

`MapSize` accepts square random presets small 320x320, medium 480x480, large 640x640,
and rectangular or square custom maps from 80x24 through 640x640,
and case-insensitive city presets **SF/LA/SD/CHI/STL** (San Francisco, Los Angeles, San Diego, Chicago, St. Louis).
City presets set `GameConfig.Scenario`, normalize new maps to the independent
`MapSize.ScenarioWidth`/`ScenarioHeight` dimensions (640x384) and use `CityScenarioMap`.
The default `GameConfig` matches square Small. Existing saves keep their serialized
dimensions, including older rectangular maps. Session New city and Restart copy
the current configuration rather than applying the new default dimensions.
San Francisco delegates to `SanFranciscoMap`; shared `CityMapGeometry` handles polygons, ellipses and
orthogonally connected road paths.

These are hand-shaped, north-up regional approximations, not GIS/current land-use datasets.
The layouts include city-specific coastlines/rivers/hills/parks and road-served occupied R/C/I
districts. They keep the medieval setting's vocabulary and economy. Households use independent scenario RNG stages.
Scenario road strokes cross water only when the crossing has land approaches at both ends.
Crossings are checked against the accepted road plan, including both banks, before any
new water cells are committed; a rejected bank cannot leave half a bridge. Random highway
routes reject wet endpoints, and fallback straight highways omit leading/trailing open water.
Water-starting/ending road spurs are skipped, street grids stay on buildable land and cannot
branch directly onto bridge water cells. Chicago and St. Louis highway bends stay off their rivers,
while deliberate bridges (including Golden Gate and Bay Bridge) remain. These rules apply to
new/restarted scenarios; loading does not rewrite a saved city's roads.
Scenario generation first zones districts, then reserves complete service footprints on clear buildable
land, then populates the remaining district plots. Utility capacity is planned against those future
occupied plots. Existing services and road beds are not overwritten.

Named cities start paused without automatic onboarding. Explicit F6 guide requests still work.
Saved dimensions/layers remain unchanged on load. Scenarios use only the current `CityScenario` names
and `GameConfig.Scenario`; there are no historical aliases or per-city configuration flags.

## Simulation

`CityGame.Update` advances real time, capped to 0.5 seconds per call to prevent catch-up after stalls.
Paused updates do not advance gameplay. A game week has seven days and a year has 52 weeks.
New games capture the local starting year; saves must contain it.

Growth is planned weekly and distributed across days. Clear multi-cell zoned plots fill up to their daily
allocation. Candidates are sorted before random selection so results remain stable after loading
sparse indexes. Base weekly caps are 3 homes, 1 shop and 1 factory, plus 2% of existing capacity.
Single-cell session zoning expands to the minimum growth footprint, clamped inside
the map. Full-rules residential clicks reserve 2x2; deterministic coordinate-based preferences
choose wider/deeper homes up to 4x4 when clear zoned land permits, then fit down to 2x2.
Narrow strips cannot grow new full-rules homes. Existing small homes and classic growth remain
compatible; building capacity and household counts do not scale with plot area.
Core `Designate` retains exact selection semantics. Cell/zone diagnostics distinguish
incomplete plots from low attraction and missing starter fuel/water dispatch.
Commercial/industrial growth unlocks at 10 occupied residential buildings, with one supported shop per
20 homes and one factory per 10 homes.

The medieval layer lives in `TermCity.Core/Simulation`: `Seasons` (the farming year), `Harvest` (grain, famine, buying
grain), `Feasts` (pilgrim feast days), `Disasters` (fires, raids, plague, floods, earthquakes), `Settlement` (town rank and the
crown's tribute) and the castle tiers in `CityServices` (`SeatRank`). Each runs from `PopulationEngine.RunWeek` or
`CityGame.AdvanceWeek` in a fixed order and draws only from `game.Rng`, so a seed stays reproducible. See
[POPULATION.md](POPULATION.md) and [MEDIEVAL.md](MEDIEVAL.md).

Taxes arrive weekly. Occupied R/C/I buildings have base weekly values 200/350/500 before the default 9% tax rate.
Dezoned occupied buildings retain population/tax income until their random 14-21-game-day deadline.
Restoring their original zone cancels removal. Demolition is immediate, free and unreimbursed.
Service tiers retain their construction/upkeep prices and strengths; response quality now depends
on travel and staffing rather than summed radial coverage.

Statistics visit sparse zones/removal queues and use stack counters. Road connectivity is cached
separately from growth; road changes invalidate it. Utility demand and pollution refresh when
buildings grow, disappear or change zone, before subsequent statistics and weekly settlement assessment.
`RoadNetwork.IsServed` means walkable land or a bridge; `AccessRank` is an optional nearby-road
bonus, including local roads. `TravelRoutes` uses deterministic multi-source Dijkstra fields:
open ground costs 6 units per step (scaled by terrain), compacted paths 2, roads 1/rank.
Twenty-four units are one game day. Sources and topology cache route fields; road/terrain
changes and path compaction invalidate them. First service arrivals compare journey time
against a persisted building establishment day. Older services without that metadata are
already established. The timely target is `radius * 6 / 24` days (ordinary walking distance);
roads reach farther within that same target. Longer trips remain eligible, with quality proportional to target/travel time.
Default area-service radii are 50% larger than before, rounded up; their response targets,
range guides and radius-based staffing increase together without changing prices or upkeep.
Pollution and cleanup keep their prior spatial radii.
Nearest providers share residents by least-time routes. Area staffing capacity is
`max(300, radius * radius * 6) * effective funding`; excess workload lengthens response
time and reduces service quality. Fuel/water retain their city supply/demand limits and
also require deliveries to have arrived.

Each day, buildings wear one new path segment along their least-distance reachable
road approach from a reachable entrance-side cell. Cached deterministic multi-source breadth-first fields are seeded by
the actual rendered road footprint (including both highway bands), avoid building
interiors/unbridged water and established gardens, and choose among actual entrance
accesses, including a home's usable front-garden walkway.
`BuildingEntranceLayout` shares authored thresholds, directions, opening widths and
access kinds (door, gate, open bay or public space) with the model artwork. It transforms
them using actual rotation, foundation height, special offsets and fitted model scale.
Legacy undersized saved plots retain their footprints; model and doorway scale fit
those plots together. Courtyard approaches reach the recessed entrance-bearing block,
not an imaginary door at the overall plot front.
`RoadWearApproach` is deliberately separate from the original `RoadApproach`:
`RoadDistance`, growth classification, dispatch, service capacity, travel costs and
arrival formulas retain their existing perimeter-based behavior. Door-aware journeys
only change where new wear develops. An obstructed entrance yields no invented rear
connection and adds an inspection diagnostic, not a service or settlement gate.
Bridge decks and their parapet/approach footprints are never footpath targets, including
raised spans over dry valleys. A cached bridge-cell mask keeps new and saved path
connections on ordinary land roads; rendered ribbons and caps also subtract actual
bridge corridors so they cannot paint onto a deck. General travel and service routes
still cross bridges normally.
Buildings that can reach a road do not also wear direct links to neighboring buildings.
Roadless service/workplace journeys remain available, but residential-to-residential
journeys are excluded. Roads remain optional settlement/travel boosts, not gates.
Residential arrivals prefer the shortest reachable approach to an actual road footprint.
Both vacant homes and new plots are considered in nearest-first distance bands, with
randomized choices within a band and the existing land-value choice for vacant homes.
Invalid nearer plots do not block farther plots; roadless and unreachable-road plots
remain eligible. Commercial/industrial growth and weekly arrival quotas are unchanged.
Repeated traffic compacts segments at wear 3; wear caps at 12. Paths are not roads,
cost nothing, do not require edge connectivity, and survive saves and undo.
Perspective footpaths follow the same cached building/road journeys that sims wear, rather than
joining every adjacent worn cell. `FootpathLayout.Strokes` clips unworn gaps and rounds corners
inside their traveled cells, so neighboring routes do not acquire artificial ladder rungs.
Each actually traveled step records a reciprocal north/east/south/west mask in `PathLinkLayer`.
The optional compressed `PathLinks` save layer preserves that topology when journeys change;
loading rejects invalid or asymmetric links, and clearing wear removes incident links.
Legacy saves without edge metadata retain straight trails and real branches, but reconstruction
does not join parallel lanes merely because their worn cells touch. Current journeys take
precedence over historical corridors; redundant old connectors are removed as whole corridors
instead of leaving ladder-rung stubs. Raw wear is retained.
`FootpathArtwork` supplies lit, rough earthy block patches with mipmapped anisotropic
filtering. Its deterministic 256-pixel tile uses irregular, low-contrast four-tone
earth patches rather than a small repeating band pattern. World-space UV scale
0.0875 preserves the broad cluster size while extending the repeat to about 11.4
world units; mipmaps average the muted patches at distant zooms instead of producing
striped trails. Texture tests bound contrast and short axial/diagonal correlation.
Fresh and worn palettes remain distinct but muted. Emerging trails are 0.45 world units wide and worn trails 0.60
(about two to three feet), subordinate to the 1.0-unit Dirt Track. Short doorway
approaches flare only to the actual opening and use the same earth artwork and world texture scale
instead of untextured yard-color boxes; other yards and gardens retain their materials.
Material batching is retained rather than adding a node per path or entrance segment.
Terrain-following mesh ribbons replace overlapping rectangular bars. `RibbonSections` samples
the centerline and smoothly flares its width at road contacts; targets project onto the actual
road centerline, including diagonal roads. Ribbons are clipped against the road polygons, so
their curved mouths meet the road edge without painting dirt over it. Free ends of connected
strokes retain rounded caps. Persistent wear that no longer belongs to a current journey
is reconstructed into cardinally connected ribbons and branches, reaching neighboring
buildings/roads; isolated wear cells are not rendered as scattered dots. Unworn gaps and
water are not bridged, and active parallel journeys remain separate. Obsolete residential-only
links and near-road contour edges are omitted from persistent fallback rendering without
deleting saved wear. Wear rates, costs and save data are unchanged;
the overhead glyph renderer retains its existing cardinal connectivity.
`FootpathSurfaceLayout` caches exact ribbon triangles, turns, flared mouths and caps once
per scene rebuild. Both `DrawFootpaths` and `ZoneSurfaceLayout` use those same polygons,
so checkerboards clear only the actual path surface while residential zoning stays intact.
The same clipping is applied to other zone colors for consistency. Opt-in
`MeasureZoneFootpathOverlap` verifies emitted zone triangles against the shared path polygons.
Roads remain useful travel boosts, not prerequisites for settlement or redevelopment.

`FootpathReliefMesh` adds a 0.015-world-unit shallow crown with 0.12-unit shoulders above the existing 0.014
surface lift. Exposed polygon edges and road contacts taper back toward that lift;
the shared polygon index avoids treating internal triangle diagonals as shoulders.
Exposed union edges are split and spatially indexed lazily once per layout, so relief
queries do not repeatedly probe every polygon for every emitted vertex. Occupied
building cells are clipped out of exterior wear; plot-local entrance geometry takes over.
Each supported base triangle is subdivided into six triangles without expanding its
2D footprint. Shared vertices use the tightest incident grade allowance, keeping the
actual emitted rise within the existing 0.12-world-unit limit. Unsupported terrain
triangles remain rejected. Normals follow the resulting geometry rather than always
pointing vertically, so the existing sunlight and building shadows reveal the relief.
There are no new terrain levels, curbs, route rules, wear rates or save fields.

`PerspectiveCity.Entrances.cs` builds plot-local approaches and threshold-height
steps for all entrance-bearing families. It replaces the old independent house
doorstep/approach, clears directly obstructing front props and preserves picking,
highlights and preview tinting. Completed world-space dirt vertices, normals, UVs,
steps and threshold diagnostics are replayed by the building geometry cache; its key
includes the owned yard. Derived entrance accesses are invalidated with travel topology,
building/yard assignment, visibility and zone changes. No entrance fields are saved,
and historical wear and reciprocal links are retained.
`PerspectiveCity.Footpaths.cs` uploads dirt triangles as material-batched array meshes
instead of issuing per-vertex native calls during cache replay.
The focused `--footpath-art-smoke-test --capture /tmp/termcity-paths.png` covers fresh
and worn actual journeys, all five zooms/four headings, real doorway picking, exact
cached/fresh dirt buffers, upward normals/world UVs, actual building-shadow pixels,
road-mesh clipping and unchanged serialized city state. Its entrance catalogue also
checks 220 building/rotation cases against actual rendered door panels, step tops
and exact cached replay. Core entrance tests cover legacy plots, recessed doors,
blocked access, garden walkways, persistence and unchanged service/travel formulas.
The final focused core runs passed 151 entrance/path/yard/service checks and 58
placement/rotation/persistence checks. Graphical building/interface smoke checks
and headless artwork/interface checks passed; the headless interface process
reported two leaked ObjectDB instances during shutdown, despite a successful exit.

On Apple M2 / GL Compatibility, the earlier shallow-relief implementation changed
the four-house/six-journey fixture from 620 to 3,720 generated path triangles,
79 to 80 render nodes and 81.2ms to 122.6ms worst cold scene build. Entrance-aware
routing now produces five longer journeys in that fixture: 7,200 triangles,
80 nodes and 129.5ms worst cold build. These added artwork/route costs are retained
as findings, not represented as performance improvements. The exposed-edge index
reduced the entrance fixture's earlier 360-372ms cold builds without changing its mesh.
The final populated SF continuous-scroll check measured 20.1ms frame p90 and
93.0ms worst frame, reusing 1,897 buildings (pre-entrance result: 18.1ms/68.7ms).
The large random-map drag measured 18.0ms p90 and 24.5ms worst frame; its minimap
passed narrowly at 247.0ms against 250ms. Existing populated-map performance
failures remain: SF minimap 466.5ms against 250ms and road preview 115.4ms against
100ms. No budgets or rendering quality were reduced.

The low-repetition texture/0.75x follow-up passed 340 targeted core checks (six
retired checks skipped), graphical five-zoom artwork/catalogue checks, actual
placement zoom controls (keys, sidebar, wheel and pinch), and 0.75x sidebar layout
at 960/640 widths across all font scales. The artwork fixture retained 7,200
triangles/80 nodes and measured 139.6ms worst cold build. Large-map drag measured
16.8ms p90/17.5ms worst with 239.4ms minimap latency; populated SF drag measured
17.6ms p90/86.2ms worst, reusing 1,897 buildings. SF minimap (485.8ms/250ms) and
road preview (135.8ms/100ms) still exceeded their unchanged budgets. These checks
used separate runtime assemblies while preserving an existing user game window.
The broad perspective smoke still fails its terrace lower-stone/plinth assertion;
the untouched pre-change Debug build reproduces the identical assertion and
geometry, so this is not reported as a passing suite or a texture/zoom regression.

`Changed` notifies possible UI changes; `MapVersion` advances only for map-visible changes.
Renaming, taxes, speed, pause and guide preferences raise non-map change notifications, allowing
dirty/autosave tracking without changing the map version or discarding road geometry and service caches.
Failure results carry user-visible explanations.
`CityProgression.IsServiceUnlocked` gates service needs and petitions by the cheapest
population gate in each registered family, using current population or permanent peaks.
Locked care has zero unmet-service happiness penalty; reports show its gate without
asking residents to demand unavailable construction.
Growing Hamlet (250 souls) permanently unlocks Fire Watch, Watch House, Sheriff's Hall,
Apothecary and Chantry School, with the same shared milestone grant/report workflow.
The 100-person Hamlet milestone now focuses on starter supplies and jobs; grain remains
gated at the 500-person Village milestone.

## Session and zoom

`GameSession` supports camera pan/scroll/jump, cursor movement, rectangular and keyboard selections,
preview quotes, straight road-line endpoints and confirmation. Camera and selection changes have
separate events. A successful placement clears its selection; failed/cancelled actions retain the
existing undo boundary.

Zoom levels are -2 (0.25x), -1 (0.5x), -0.5 (0.75x), 0 (1x), and +1 (2x).
Controls traverse that ordered list; reset goes directly to 1x. The fractional step
uses 75% of normal perspective magnification and retains individual-cell selection,
not coarse block sampling. Saved views accept the fractional level while existing
integer zoom values retain their old meanings. Whole negative levels sample square
blocks of four or two cells. At +1, `TerminalGrid` doubles **both** pixel dimensions and `TerminalMap`
doubles glyph size; logical cells are never horizontally duplicated.

`Grid.Fill` sets the session viewport using fully visible-cell counts so keyboard navigation stays
on whole cells. Its buffer includes partial edge cells to paint the entire viewport, clipped by
`TerminalMap`. Pixel hit testing rejects coordinates beyond the actual viewport, including unused
parts of clipped cells, and uses
`PixelWidth`/`PixelHeight`; `TerminalMap.ZoomBy` remaps the world anchor after resizing so pointer
or center zoom stays anchored. Coarse cameras/selections align to whole sampled blocks.
The map's content margins follow its visible inner borders as they join the header,
construction rail and sidebar. All four visible padding gaps remain equal instead
of measuring a fixed inset from control bounds that differ from joined borders.
The right sidebar also follows its visible inner borders, using the same compact
4-pixel visible-padding treatment as the left construction rail on all four sides.

Undo caches up to ten serialized full-city snapshots for successful placement,
zoning, dezone and demolition actions, evicting the oldest when full. Undo requires
pause and confirmation and preserves older remaining snapshots after each restore.
It restores money, residents, random state and calendar. Failed/cancelled actions
do not consume history; load/new clears it. macOS uses Command+Z and other platforms
use Ctrl+Z; help displays the matching shortcut.
Session prompts/previews suspend simulation. Autosave still tracks elapsed real time and changed cities.

## Godot UI and input

Debug runs start maximized (not fullscreen), except headless runs and smoke tests, which retain their
controlled window sizes. Release runs retain the normal windowed startup. Changing
font size while maximized preserves maximized geometry.
The default window is 1440x900 with a 640x780 base minimum, capped to the usable desktop. Display font size defaults to 20,
supports 16-28, and sets shared content scale `font size / 16`. Window sizing stays within usable
desktop bounds. F3 opens live font controls with OK/RESET.

The top header is one row with uniform base font size 24, fitted on narrow windows. TermCity/name,
date/progress, population and funds have separate double-white frames. The time
section has 12-pixel spacing between its fields, with a rightmost speed label:
1x (Slow), 2x (Medium), 3x (Fast). These are speed-level labels; the underlying
configured day/week durations are unchanged.
Funds show the gold amount and weekly balance without a TREASURY label.
The weekly balance uses brackets without `/wk`, e.g. `50,000g [+100g]` or
`50,000g [0g]`; only positive balances have a plus sign.
REPORTS has its own frame between population and funds and opens the weekly report
on click, respecting the same editing/prompt/preview guards as other header links.
POP is display-only and does not open the city menu; its tooltip shows the population.
The icons use shared rendered construction artwork and hover/click pulses rather
than font glyphs, with dedicated clear, pollution, land-value and happiness drawings.
VIEWS opens a horizontal terminal icon rail inside the map, aligned to its top left.
All overlay views retain curved rendered roads; selecting a view never switches
the map back to terminal road glyphs.
Icons select every overlay, including a clear-overlay action. Only clicking VIEWS
O cycles overlays; Shift+O toggles off/on while remembering the last selected
overlay (fuel if none has been chosen yet). Clearing via VIEWS also preserves that choice. Clicking VIEWS again or pressing Esc closes the rail without clearing the overlay.
Outside clicks keep it open. When a dialog is on top, Esc dismisses that dialog first. Below 900 logical pixels,
REPORTS and GUIDE hide to prioritize readable header text; F7/F6 remain available.
The aggregate Services row is omitted from the sidebar; detailed services remain
available in Weekly Report.
Complaint is also omitted: needs become varied medieval petitions at bottom right.
Multiple complaints cycle once per game week in descending severity order and
wrap; the message remains stable while paused.
Needs costing at least 15 happiness points, essential shortages costing at least
5 points, or miserable city happiness show red; milder needs show yellow.
Placement warnings, save metadata and dialogs take priority; full messages are available on hover.
Petitions can use remaining bottom-bar width beyond half the screen while reserving
space for left-side information. Hover shows the full petition and a complaint-specific
remedy, including relevant buildings, road access, funding, taxes or food imports.
While a building catalog is open, the bottom-right message instead shows its
selected service's coverage, supply or grain storage/reserves as a stable label.
Color indicates service level; changing percentages and quantities appear only on
hover. Switching buildings/categories updates the label immediately, without
rewriting it on every UI refresh.
Displayed service level/color and hover details refresh every three Fast weeks,
scaled by configured speed durations to the same real-time interval (one Medium
week or half a Slow week with defaults). Opening a catalog or changing its selected
building refreshes immediately. Paused clocks do not advance the refresh interval.
Gameplay coverage and Add affordability still update normally.
City sidebar table rows open the matching Weekly Report tab when either cell is
clicked: demographics/Mood open Population, Season/Grain open Food & Seasons,
and Fuel/Water/Services/Complaint open Services. Existing dialogs and placement
previews block these links.
Fuel and Water show read-only terminal gauges with white block markers and raw supply/demand
percentages on hover. Their colored bars are 14 pixels thick with no white outline;
the white marker extends two pixels above and below the bar.
Percentages are not capped at 100%. Red is below 95%, yellow is 95%
to below 105%, and green is at least 105%. Tracks span 50-150%; levels at or below
50% pin the marker to the left edge without reserving a lower segment. Higher supply keeps
its exact numeric value while the marker stops at the end. No demand shows 100%.
Fuel/Water cells show only the gauges; percentages and supplied/required units
appear on hover. Gauge clicks retain the row report link.
Grain uses the same gauge with a two-week reserve target (100%). Its tooltip
shows actual reserve weeks, percentage of the target and hunger/famine status.
Clicking Grain continues to open Food & Seasons.
GUIDE sits between REPORTS and funds in its own terminal frame and opens the guide
on click. Below 900 logical pixels of window width its entire frame is hidden and
the other sections reclaim its space; F6 still opens the guide.
Clicking outside an open Guide closes it (or returns to its parent menu), consuming
the click without triggering gameplay underneath. Gold opens economy only when its rendered text is clicked, not when
empty space in its reserved label slot or frame is clicked.
On narrow windows, the gold slot reserves only the width of `99,999g [999g]`
instead of the full large-balance/empty-coffers sample, favoring a larger header
font. Longer values clip with ellipses and remain available in the tooltip.
Header gold amounts above one million use two-decimal millions, e.g. `1.01M`.
Exact gold amounts remain in reports and the header tooltip.
The weekly Reports dialog targets 720 pixels of content width, clamped to the
available map/window area. It uses the shared black/double-white terminal frame,
equal compact padding, wrapped scrollable text, and a bottom-right Close action.
Its summary and zone details are label/value tables using the same
shared single-white grid-cell styles, alternating neutral fills and data colors
as the City sidebar. Values wrap rather than being truncated.
Each table's label column is sized to its longest label so multiword labels stay
on one line, while the value column uses the remaining space.
The main title is `Weekly Report`; each table subheader uses a closed double-white
terminal frame on black, matching the sidebar section headers.
The Milestones report tab shows current settlement size and a green progress bar from the current
achieved size threshold to the next one. Population losses clamp progress at zero
without revoking achieved sizes; Great City shows a full bar and completion text.
The current milestone appears first, followed by a vertically scrollable list of the
other reached and upcoming milestones with their unlock tables, model previews and advice.
The next milestone indicator lives here rather than on Overview. The guide retains
its milestone summary; the growth announcement has Continue only, without browsing controls.
Weekly Report has Overview, Population, Economy, Services, Growth, Food & Seasons
and Events tabs, followed by Milestones. Food & Seasons prominently shows famine/food status, reserves,
storage/consumption, merchant grain purchases/prices, harvest quality, current
season and all four seasonal modifiers, plus recent food events.
Shared `ReportContent` supplies both session text and Godot tables from actual city
statistics. Overview includes map/calendar details and the current size. Population
includes demographics, jobs and last-week changes. Economy separates projected
itemized weekly income/expenses from the last completed week's figures. Services
shows supply, health, coverage/funding and complaints; classic rules explicitly omit
unsimulated service data. Growth shows zones and blockers. Events lists the latest
20 recorded events, newest first. Missing history is stated, not fabricated.
Dialog scrollbars use square white-outlined black tracks and gray block thumbs,
highlighting white on hover and yellow while dragged. Native arrow icons are
hidden; wheel, dragging and keyboard scrolling retain their normal behavior.
Dates place
the padded week/feast label before `AD` and the year, e.g. `Week the 17th AD 1289`.
Header text uses reserved slots and fits to window width independently of current
values, preventing movement when weeks, feasts, pause/speed, population or treasury change.
Exceptionally long values are clipped with ellipses; hover shows full date or financial text.
Ordinary weeks display
`Week the 1st` through `Week the 52nd`, with correct ordinal suffixes. In the standard
52-week calendar, fixed medieval English feasts replace the week label: Candlemas (5),
Lady Day (12), May Day (18), Middsommer (25), Lammas (31), Michaelmas (39),
All Hallow's (44), and Christmas (52). These use January-based seven-day week buckets,
not ISO weeks; movable feasts are not modeled. A pixel icon accompanies the date:
a calendar ordinarily, or a candle, flower, maypole, sun, wheat, angel, skull or tree
for the corresponding feast. Custom-length years retain ordinal weeks.
This is presentation only; the simulation calendar is unchanged.
Desktop new maps opt into the current approximate week using January-based
seven-day buckets capped at the year's last week. The date then advances with game
time, so season and feast labels remain consistent. Loaded saves retain their date.
Core callers and smoke/map-dump runs retain week-one startup unless a starting date is supplied.
The day bar comes from `Fmt.WeekBar`. Speed hotkeys still work without a header indicator.
While paused, yellow `[PAUSED]` replaces the week-progress bar in its existing centered
slot; resuming restores the cyan day bar without moving other header fields.
The indicator also reflects clock suspension by any prompt, placement preview or
name editor, without changing the player's manual pause state.
Space toggles pause globally outside text entry, including dialogs and placement.
P remains a menu mnemonic while dialogs are open and toggles pause during gameplay.
Explicit resume allows simulation to run with the current dialog or
preview still open; newly opened dialogs retain automatic suspension. Enter
activates dialog buttons (Space is reserved for pause). Ctrl+P, or Command+P on
macOS, toggles pause even while typing; plain P/Space still enter text.
No pause dialog, facts or artwork are instantiated, leaving the map and controls
unobstructed. Space/P toggles pause; Escape opens Game Menu without changing pause.
The former dialog/animation implementation remains inactive for possible later use.
Top-bar frames use 4-pixel visible top/bottom insets and vertically centered text.
Their layout margins follow the actual inner border positions, including shared
bottom joins, rather than centering against the container rectangle.
There is no shortcut toolbar. Function-key actions remain available through keyboard input.
All modal dialogs, including save-before-quit/continue confirmations, use `TerminalFrame` for
the black background, two white border lines and shared 12-pixel inset.
Popup frames disable adjacency joining so their borders stay closed and do not
extend into neighboring headers. The game menu uses an all-caps GAME MENU title
and option/action labels, with existing keyboard mnemonics and no description text.
The modal's local Button theme gives every clickable action a single square white
outline in all states, including tabs and save controls. The green construction
Add button uses green text on a gray fill and the same one-pixel outline.
Construction type rows use `MnemonicButton` with the prompt's shared `MenuShortcuts`
assignment, including locked choices. Underlines respect asymmetric content insets
so capacity subtitles do not displace them. Enter/keypad Enter on a type row activates
Add; a focused Cancel retains its normal keyboard action. Row focus updates the model,
statistics and actual selected purchase together.
Right-click construction context records both the map cell and game identity, survives
submenu navigation, and is consumed on placement. A valid building/defense uses the
ordinary preview and confirmation transaction immediately at that cell. Invalid
footprints remain unpaid movable previews with an explicit error. Closing the menu,
opening a fresh sidebar catalog or replacing the game prevents stale automatic placement.
Cancel button text is centered; construction Cancel buttons match Add in width.
Save-confirmation action text is centered. Save and quit is green; Quit without
saving is red. Descriptive text is omitted, while the title and errors remain.
Godot debug builds quit immediately without confirmation. Release builds retain
the save confirmation; smoke tests explicitly retain it to validate that flow.
Construction actions have equal space above and below, with additional top padding.
Dialogs reserve the construction rail's width. Construction catalogs anchor at
the map's top-left; other dialogs center on the map, clamped to the available
window area when too large to fit inside the map.
The game menu targets a compact 420-pixel content width.
Its bottom-left SAVE button (underlined S shortcut) writes the existing quick-save file and
keeps the menu open. Save errors remain visible through the normal modal error display.
While it is open, the bottom status row shows seed and map dimensions on the left
and the quick-save path on the right, clipped without overlap with the full path
available as a tooltip. Closing the menu restores the usual gameplay status.
Its content uses equal padding on all sides: the shared 12-pixel frame inset plus
2 pixels, matching the existing top/bottom spacing rather than adding wider side gutters.
Music and Sound volume sliders and mute buttons appear directly below the display
options, without a separate audio dialog or increasing the game menu's width.
Each channel has a single-white border with 4-pixel padding and an uppercase label.
Volume sliders share a row with their mute buttons and omit percentage readouts.
MUSIC and SOUND labels occupy separate single-white bordered cells in those same rows.
Each slider has 12 pixels of additional left/right padding to separate its track
and block handle from the channel frame and mute button.
Slider tracks use square, single-white outlines on dark fills and crisp white block
handles instead of rounded native styling, retaining native pointer and keyboard input.
Mute buttons show pixel-stepped white speakers: unmuted channels have two sound-wave
lines, while muted channels show only the speaker, without a slash. M and U toggle music and sound.
The game menu has no separate column-header row or frame.
Effects and Celebrations are omitted from the game menu; the effects keyboard shortcut remains available.
The NEW MAP button to the right of the bottom-left SAVE action uses green text and the existing unsaved-progress
guard before creating a fresh random map of the same configured size.
Back to game and Quit are not menu rows. Bottom-right Quit and Cancel buttons use
the same action layout as construction catalogs, with red Quit text. Quit opens
the existing confirmation; Cancel closes the game menu. Q and C activate Quit and
Cancel respectively, with their initial letters underlined. City management is
not a game menu option; city-action keyboard shortcuts remain available.
Cancel receives focus whenever
the game menu opens or returns from a submenu, with a subtle blue-gray focus fill
that remains visible when the pointer moves away. Keyboard navigation can still focus other actions.
Titles and section headers use 24-point text with compact vertical frame insets.
Catalog choices use 22-point names and separate 30-point icons, with single-white
name borders and one enclosing single-white border around the list.
Buildings with a capacity also show it directly beneath their choice name in
14-point text and near the top of the details table, after cost and upkeep.
Capacity units distinguish fuel, water, grain measures, residents and jobs.
Area-service buildings without a capacity retain their radius/strength information.
Starter fire, sheriff, physic and learning services unlock at Growing Hamlet (250 souls);
higher-tier service gates remain unchanged. Locked catalog choices show a red
padlock to the right of the name. Unlock details show the milestone name and
remaining population, e.g. `Growing Hamlet (40 souls to go)`; permanent unlocks show zero.
Village Green requires Village (500 souls); Tavern requires Market Town (1,000 souls).
Construction Add is disabled for both locked buildings and insufficient base-cost
funds and refreshes while the submenu stays open, including after income, expenses
or unlock changes. Selection and focus are preserved; disabled Add text is gray,
and affordable/unlocked Add text is green.
The shared session purchase guard also rejects keyboard/direct preview
entry, retaining the menu and showing required/current gold. Terrain-dependent
placement costs remain checked at the chosen location.
Every catalog uses the same name-column width, sized to the longest placeable
building or road name across all categories. The duplicate
selected-building heading is omitted.
At minimum window widths, detail labels and descriptions can wrap within words
to preserve this shared name width without overflowing the window.
Details table cells use uniform one-pixel white lines, drawing shared edges only
once. Cell padding is 6 pixels horizontally and 3 vertically.
An outer single-white description box encloses the text without a description header.
Description text uses 20 points; the box reaches at least the first name row's bottom
and grows for wrapped text.
Catalog category headers also use a single-white border; the main dialog retains its double border.
Enclosing catalog boxes use even 4-pixel border insets, matching the icon rail.
Stacked catalog sections and names use 3-pixel separation for 4-pixel line-to-line spacing.
The name list fills the catalog height and shares its right border with the description
and details table, forming connected intersections without adjacent duplicate vertical lines.
The text body has padding but no separate border.
Each newly achieved milestone awards a one-time gold grant based on the two
cheapest newly unlocked buildings, with a 5g-per-threshold-soul floor and grants
never decreasing at higher milestones. Skipped milestones each pay their grant;
the persisted highest milestone prevents repeat payment after decline or load.
Grants appear in the announcement and guide and do not count as recurring tax income.
Your City Grew! announcements explicitly pause the game and target 720 pixels of
content width, clamped to available space. The reached milestone is selected, with
tables of newly unlocked buildings, summaries, costs/upkeep, footprints and key
capacity/coverage features. Continue is the only action; arrow keys cannot browse
other milestones in this announcement. Reports > Milestones opens at the current size,
with progress to the next milestone and a scrollable list of all other milestones.
The announcement lists only that milestone's new unlocks,
not all currently available buildings or higher service tiers.
Milestones with no new building/service unlocks omit the New Services header and empty
availability tables; their population, grant, status and advice remain visible.
The focused `--milestone-smoke-test` crosses 250 population, verifies exactly the five
care unlocks and their thumbnails, verifies the Continue-only announcement and
scrollable Milestones report with its relocated progress indicator, and checks the
shared terminal dialogs at normal and 640-pixel window widths.
Continue closes the dialog but leaves the clock paused. Placement feedback does
not overwrite a newly raised milestone banner.
The growth title is centered yellow, the city-size heading is green, and New Services
precedes the unlocked building tables. Left cells are blue and right descriptions
are gray.
The city-size and New Services headings use matching 24-point text, with the city
size centered. Each building section shows its footprint artwork (or fallback
icon) in a bordered cell to the right of its feature table.
The shared square terminal scrollbar is reused; the modal and scroll
viewport clip overflowing content to prevent frame/text drawing outside the dialog.
Area effects are written in one combined Effect row, including service coverage,
clean air, pollution and their radii, alongside other effect text.
Descriptions are unchanged; there is no separate area-icon row or hover icons.
Each effect shows its bounding width x height in cells (2 x radius + 1 on each
axis); the simulated area remains circular. Upkeep omits the funding suffix, and
the redundant Operation row is omitted.
Buildings without an actual area of effect omit the Effect row entirely; capacities
and other non-area details remain visible.
Catalog descriptions appear above statistics/effects at every window size, with
both sections filling the information column. The statistics/effects heading is
omitted. Road details also omit Needs. Details omit Does and Placement, show Cost as only the gold amount,
omit "cells" from Footprint, label area icons "Area of Effect", and capitalize
values beginning with letters. Cost comes first, followed by Upkeep.
Dialogs never cover the construction icons.
Adjacent terminal frames share one double border through the midpoint of their gap.
At three-way intersections, the upper horizontal line continues straight. The lower line
breaks between the vertical stem's two lines and turns downward instead of crossing the branch.
At the bottom edge, vertical stems stop at the inner horizontal line so they do not cross
the double-border channel. At the left and right window edges, the outer vertical
line stays continuous and horizontal branches stop at the inner square corners.
Only the map/city-sidebar drag handle shows a resize cursor;
the construction icon rail is fixed-width with a 4-pixel outline-to-outline inset,
matching the spacing between its double-border lines, not the container rectangle.
Individual icon frames use a compact 6-pixel inset, 40-pixel square buttons and
24-point glyphs. The 3-pixel container separation gives stacked icon outlines the
same 4-pixel line spacing, so every category fits the minimum window height without a scrollbar.
`ConstructionIcon` draws shaded illustrations with up to four palette colors inside
the existing buttons: a warm-toned isometric road with two shaded lanes and a dashed
center divider (no curbs, wheel tracks or tile pattern), water droplet, campfire,
Fire Watch tower with a red warning flag,
sheriff star, health cross, open book, tree, shield, chapel, market stall and wheat.
The trade stall has a red-and-cream striped awning.
Granary wheat uses rounded kernels on thin stalks rather than pointed chevrons.
Education has cream pages and a red bookmark; commons has a brown trunk with
shaded green foliage; granary has golden kernels, green stalks and a brown tie.
Faith has cream walls, a red roof and a blue window.
Hover and click trigger a short pulse in the artwork's main color.
Hover also rocks only the artwork left, right, then upright in three 0.25-second motions,
starting with the top tilting left, then returning upright. This works while a
construction catalog is open as well as during normal gameplay.
Each icon has one white outline, not another double-line frame. The rail's outer
border participates in the shared double-line layout coming down from the header.
Icon buttons have square bounds and zero additional theme-style margins inside
their equally padded outlines.
Border joins refresh with layout and visibility changes. The rail opts into
`VisibleContentPadding`, adjusting its layout margins to preserve equal visible
spacing when shared borders extend beyond its container rectangle.
Hover tooltips use the same treatment through the inherited `TooltipPanel` theme:
`TerminalFrame.CreateTooltipStyle` supplies a nine-slice texture so borders retain
their spacing as tooltip text changes size. This convention is required for all
future menus, dialogs and popups by the repository's Copilot instructions.
`GameSession.HasCursor` starts false: map highlights and selected service ranges remain hidden
until explicit targeting or placement, while the status line shows `Press F1 for HELP`.
Camera movement and zoom do not activate the cursor.

Double-click enables a right-aligned city-name `LineEdit`, limited to 16 Unicode code points.
Its native caret width matches a character to form a blinking block; normal/focus right margins
reserve that character cell so the caret is not clipped. Text backspaces toward the
stationary right edge; an overlay slot leaves branding and header geometry unchanged. Editing
pauses the clock and restores its previous state on commit/cancel. Invalid names remain editable
with a visible error.

`TerminalFrame` draws two closed rectangular outlines inside its own bounds, with square corners and
a shared 12-pixel content inset. Neighboring frames are separated instead of extending edges into
crossing or T-shaped joins. The map fills its expanding frame; partial edge cells are clipped rather
than snapping the frame to cell widths. This keeps all four map insets exactly equal and sidebar
dragging continuous. `CitySplit.Divider` matches the map inset, so the external gap is also 12 pixels.
Popups fit the longest title/choice plus five `M` glyph-widths per side,
with inner vertical margins of 2 pixels. Deferred minimum-size changes re-fit wrapped content
and keep smaller dialogs from retaining stale heights. Oversized content scrolls.

The non-scrolling sidebar contains Minimap, Demand and City, with black double-white header cells.
An enclosing `SidebarFrame` retains the full-height double-white outline and the same 12-pixel
content inset as the map frame. The divider gap is measured between the two outer frames.
City uses colored native cells without a Metric/Value heading row. It omits population, tax/budget,
standing and employment rows duplicated elsewhere. Demand tooltips contain all per-zone counts;
bars use `Demand.Compute` with the same `ExpectedArrivals` rates and `SupportedBuildings`
capacity as weekly growth. Vacant zoning is not counted as fulfilled demand. Full-rule
attraction, seasonal migration and trade climate affect the forecast without drawing from
simulation RNG. Tooltips show expected weekly arrivals, remaining business slots and the
shared `GrowthDiagnostics` blocker, including stalled trade climate and slow arrivals.
`CityPanel` caches the formatted hover details by city/statistics/indicator snapshot,
pause state and season so pointer selection and camera motion do not repeatedly rescan
vacant plots.

Perspective zone checkerboards use `ZoneSurfaceLayout.Patches` to subtract exact rendered
road polygons before emitting triangles. This includes curbs and bridge decks and applies
to existing zoned cells as well as new zoning, without changing gameplay zoning or UV scale.
Opt-in `PerspectiveCity.MeasureZoneRoadOverlap` checks emitted triangle intersections during
graphical smoke rebuilds; normal play incurs no diagnostic intersection scans.
`RoadSurfaceMeshes` caches each cell's actual land-top triangles separately from roads,
water and vertical banks. `ZoneSurfaceLayout.Conform` intersects zone patches with those
triangles and interpolates height on each original plane, retaining exact world-space
UVs and the shared small surface lift. Road-cut height breaks therefore cannot pull a
large checker triangle underneath a neighboring hilltop; lower and upper terraces stay
separate and cliff faces remain unpainted. Flat cached chunks retain their flat-plane
fast path. Opt-in diagnostics verify complete top-surface coverage and emitted heights
beside all road types at multiple zooms and rotations; terrain and logical zoning are unchanged.
Clipping intersections use double-precision arithmetic before storing float vertices.
Float-rounded outside intersections are kept on the outside of the cutter, including
at large square-map coordinates; exact aligned road-edge area checks remain unchanged.
Graphical gap checks temporarily use a magenta scene background to distinguish actual
holes from legitimate dark shadows, restoring the normal background afterward.
Ground-only color/picking fixtures temporarily remove and restore natural-feature
occluders, and artwork fixtures convert authored dimensions through each model's scale.
keyboard users get the identical formatter through F7, F8 and the full-rules health report.
City body text targets 16 logical pixels (three larger than the previous body setting); section
headers stay at 18. Constrained layouts adapt the body size without changing the header font.
`CityPanel` prioritizes a square minimap at the full content width, adjusting text spacing
and using paired City rows when height is constrained. Minimap and Demand remain full-width blocks.
The minimap has no section header; its zoom controls sit directly above it.
`MinimapProjection` maps the entire overview into a fixed square and rotates its
contents in quarter turns relative to the initial camera heading. The overview
does not inherit camera tilt or become a diamond. `GroundViewCorners` projects
the four viewport corners onto the ground plane; the white indicator traces that
footprint rather than the session's axis-aligned view rectangle. Its edges clip
to the square without changing angle. Click/drag navigation uses the inverse
quarter-turn transform. Heading and tilt changes reuse the cached `MinimapImage`
and texture rather than resampling terrain. The legacy cell view stays north-up.
CITY and DEMAND headings retain larger 22-point text while the sidebar fits.
The zoom section has a single square white border on black with a 1-pixel inset
on all sides, leaving no extra gutter beyond the border.
The centered zoom-level text retains a 20-point size during sidebar fitting.
Its buttons retain centered 22-point symbols, with equal 2-pixel text padding on
all four sides and no forced minimum width or height, retained
when the sidebar adapts to narrow or short windows.
Demand letters use vertically centered 18-point text. Their bars retain matching
18-pixel heights, centered alongside the labels during sidebar fitting.
Its body text targets 18 points, fitting down to 13 points when sidebar height is constrained.
The City table uses a continuous square terminal grid, with single shared lines and
no gaps between cells. White borders and alternating black/dark-gray fills match
the terminal interface. Existing label/value colors are preserved in both the normal
and paired-column compact layout.
Width/height/row-count caching avoids redundant fitting. Screen-constrained layouts preserve the
minimap's shape and fit the largest overview that leaves the remaining details visible.
The Guide sidebar section is removed; optional next-step coaching is on the F6 Start tab, and its
existing dismiss/enable controls and saved preference still work there.
`CitySplit` supports a 12-pixel drag area, 280-pixel sidebar minimum
and 480-pixel maximum, reduced to retain 320 pixels for the map where possible.
The game menu size rows use white text and inline -/RESET/+ buttons. RESET restores
the corresponding default font size or sidebar width. Their labels still
open the separate adjustment dialogs. Font size uses 2-point steps; sidebar width uses 12-pixel steps.
RESET buttons use 16-pixel horizontal and 10-pixel vertical internal padding in all states.
Inline -/+ buttons have 48x44 logical-pixel minimum targets and centered 28-point symbols.
Arrows navigate dialog buttons; Space/Enter activates the focused button. Text-field dialogs retain
native cursor navigation and sliders retain native left/right arrow editing.
Same-menu refreshes preserve the highlighted choice.
Game Menu Tab/Shift+Tab cycles through every button and slider in display order,
wrapping within the menu. Arrows navigate controls; focused sliders use left/right
to adjust volume and up/down to leave the slider. Button focus uses a blue-gray fill;
focused/hovered sliders use a yellow block handle and brighter track fill.
`MenuShortcuts` assigns unique letter/modifier pairs, preferring first
letters and then subordinate letters. `MnemonicButton` underlines the assigned character; rare
Shift fallbacks show a visible hint. Number shortcuts are not supported.
Shift+click or Shift+Enter inspects a dialog option without activating it; plain Enter still activates.
`SessionChoice.Help` supplies registered building/road glyphs, descriptions, current-funded upkeep,
cost, capacity, radius/strength and requirements. Ring icons come from `AreaOfEffect.ForBuilding`,
not a separate effect list. Other choices have a text fallback. The independently scrolling help
panel stays on the right, with compact proportional widths in small windows; Close help does not
change menu focus/history. Shift+letter mnemonics and ordinary selection Shift+click are unchanged.
The guide's Glossary tab lists current terrain, feature, zone, road and building content (including
footprint art), actual area-of-effect icons, and the shared `EffectGlyphs` with their meanings.
`GameSession` retains parent prompts, input text and selected indexes. Cancellation pops one parent;
successful actions explicitly close the menu chain. Placement previews retain their originating
prompt/history and restore it only on cancellation, not successful confirmation.

Native input routes gameplay before button focus, but preserves path/name editing and modal guards.
Pan uses mouse drag, wheel or fractional `InputEventPanGesture` accumulation.
Ctrl/Command zoom keys accept logical, physical and Unicode forms. Magnify/pinch factors accumulate
logarithmically at a 20% threshold per step. Gesture state resets on keyboard input, dialogs and focus loss.
Dialogs capture otherwise unmatched keys and zoom gestures rather than dispatching gameplay.
Esc opens the configuration-focused Game menu during gameplay; keyboard shortcuts retain access
to save/load, budget, reports and restart. Esc returns to the parent prompt (or closes a root prompt)
and cancels active editing/previews.
Selection drags always edge-scroll; hover edge scrolling is optional.

## Rendering, animation and music

The map uses cached native draw commands, a reusable visible-cell buffer and `QueueRedraw`.
There is no node per glyph and no cell rebuild on every rendered frame. Overlays reuse base visuals.
`TerminalGrid` caches animation eligibility: a salted coordinate hash selects about 10% of hills,
trees and water. Hills move vertically; trees/water horizontally in four held 80 BPM steps.
Directions alternate by world-coordinate parity. Glyph offsets do not change backgrounds/hit targets.
Animation continues during gameplay pause, freezes while unfocused and leaves bridges static.
Successful session placements are explicitly distinguished from wholesale map
rewrites, so zoning more than 1,500 visible cells still animates instead of resyncing.
Large zone ripples sample up to 600 cells across the entire changed area. Wholesale
loads/new games still resync silently, and disabled/reduced-motion effects stay disabled.

`CityMinimap` caches the shared `MinimapImage` by game/version. Its image is at most 240 pixels wide
and neither axis exceeds the source map, avoiding empty sampling bands on small maps.
Linear texture filtering smooths scaling. The camera outline/navigation uses the actual view rectangle.
Overlay count/occupancy buffers are reused.

`MusicRegistry` contains Greensleeves and five original modal themes: Willow Court, Cloister Light,
The Evening Reeve, River Lanterns and Orchard Vigil. `MusicSong` stores immutable validated melody,
chord, meter, tempo and voice definitions. Register new scores there; do not add another player
or a song-specific synthesis loop. `MedievalMusicSynth` is the shared 22,050 Hz mono PCM16
synthesizer with gentle wind, strings and soft-brass colors, alternating phrase voicing,
sustained harmonies, soft plucked accompaniment and a restrained quarter-note running bass.
Scores use 48-56 BPM, fade to silence at their boundaries, and fit the 8 MB-per-score budget.
`MusicSequence` shuffles every registered song, avoiding adjacent repeats across shuffle cycles.
Greensleeves' public rendering/phrase APIs remain compatibility wrappers around the same synthesizer.

`AudioStreamGenerator` streams small reusable buffers instead of looping a fixed WAV. A single
background producer fills its one-second ring buffer every 10 ms, independently of map rendering,
zooming and scrolling. It accesses only the audio playback resource, not scene nodes. One future
phrase is synthesized off-thread while the current one plays, with an RNG independent of gameplay.
Full-volume music is -24 dB and placement sounds are -12 dB; smoke tests use -80 dB.
Missing volume preferences default to 70% music and 60% sound without overwriting saved choices.
Esc > Audio controls has independent 0-100% sliders and mute buttons; Esc > Music and Sound
also toggle their respective channels. Preferences are saved alongside font size in `user://display.cfg`.
Older settings without a sound toggle inherit the old shared mute state once.
Music pauses on focus loss, not gameplay pause/dialogs. Worker failures are reported on the main
thread; cancellation and joining precede releasing playback resources at shutdown.

Monuments are registered building types with `IsMonument`/`DebugOnly` metadata. The first is an
original Bewildered Duck stone statue holding its helmet, occupying 8x6 cells with a raised
sculpture and stepped plinth. It is not imported or traced character artwork. Its normal gate
is 100,000 residents, using saved `HighestPopulation`; Debug builds expose a Monuments catalog
and allow immediate free placement so it can be inspected without developing a city first.
Release builds hide and reject debug-only placement. Footprints, picking, demolition and saving
use the normal building infrastructure; monuments do not masquerade as civic services.
Release loading explicitly rejects saves containing the debug-only prototype rather than
silently removing it or exposing unfinished content.
The Debug minimum window height is 800 logical pixels (Release retains 780) so the additional
monument icon fits without pushing the status row outside the window or changing terminal padding.
The engine smoke test checks underruns through a 1.5-second render-thread stall and repeated zoom/pan.
No external recording or package is needed.

`AreaOfEffect` supplies service and pollution radii (sharing `CityServices.PollutionRadius`) and
cached pixelated outlines in map-cell space. `TerminalMap` draws faint white rings at every zoom
only for buildings whose footprints intersect the active selection (or cursor block), culls offscreen
ranges, includes valid placement previews and labels multiple effects side by side.
Ring alpha is 0.38; icon alpha is 1.0.
Utilities with citywide supply and no spatial radius do not have a fictitious range circle.

`BuildingSprite` generates original classic-city-map-inspired pixel artwork from an elevated
oblique view: broad shaded roof planes, short walls, compact walled courtyards, planted home
plots and paved civic/workshop yards. Medieval details include thatch, timber framing,
market awnings, mill wheels, forge chimneys, cloisters, aqueduct channels and battlements.
Church and castle towers are compact volumes rather than stretched front-facing columns.
Sprite lift is a fixed eight pixels across building levels; denser plots grow wider or
add wings instead of increasing presentation height. Sprites extend above
their logical footprints and draw in south-edge order for depth. `TerminalMap` caches
nearest-filtered textures per type/footprint/variation at every zoom, after roads and paths.
Placement still uses the logical footprint; mouse picking tests the full sprite alpha
front-to-back, including raised roofs and overhangs. Transparent pixels pass through.
`TerminalGrid` suppresses building glyphs; overlays and selection remain available.
`BuildingType.FootprintArt` and `MapSnapshot` retain terminal art for text/effect fallbacks;
the minimap and `--dump-map` retain canonical glyphs.
Compact residential models use restrained varied thatch/tile roofs, timber and floor bands,
readable doors/shutters and small chimneys within the actual 1x1–2x2 plots.
`WorkplaceAppearance` distinguishes stalls, shopfronts, smithies, carpenters/coopers, mills
and forges with period-appropriate props rather than generic factory boxes.

`RenderedModelPreview` replaces road/building glyph illustrations in construction choices,
selected-model panels, contextual choice help and milestone unlocks. A shared
`RenderedModelPreviewCache` renders canonical `PerspectiveCity` geometry in an isolated,
paused staging city, captures static nearest-filtered thumbnails and reuses them by subject.
Only one staging viewport renders at a time; the real city, its RNG and simulation are untouched.
Headless mode exposes subject metadata without waiting for unavailable draw signals or
claiming a graphical texture is ready. All catalog frames retain terminal styling and keyboard focus.
`TerrainSprite` supplies world-anchored pixel ground chunks and raised natural-object
sprites. Meadow uses quiet mottled grass, hills have shaded earth ledges, and water
has banks and a four-phase shimmer. Terrain textures cache by map terrain revision,
chunk, stride and water phase; roads do not inherit terrain motion.
Open and closed `RoadCurves` drafts share straightening before smoothing, so loops
do not turn their diagonal grid staircases into ripples.

`PerspectiveCity` supplies the default tilted orthographic 3D view in a supersampled
`SubViewport` with 8x MSAA, linearly downsampled into `TerminalMap`. Each render axis is
twice the native physical panel extent: four shaded pixels per displayed pixel before
MSAA coverage. Objects and roads use linear mipmapped anisotropic textures.
TURN LEFT/RIGHT rotate in 45-degree
steps; TILT alternates 35/50-degree elevations. OVERHEAD retains the sprite renderer.
The initial azimuth is 325 degrees (mirrored from the former 35-degree angle), so the
buildings' front faces project toward screen-right without flipping logical map coordinates.
The scene reads the same map, footprints, curved roads, path wear, overlays and selection.
Visible ground chunks reuse pixel terrain textures, while mesh walls and pitched roof
planes can be viewed from every side. Building height is based on type/density, never
footprint height; large plots expand roofs, courts and walls rather than stretching towers.
Ground rays drive placement/dragging/panning; nearest mesh-volume/roof-triangle hits drive
building selection. Valid placement shows a green-tinted full building model, excluded
from picking until it is constructed. View mode and angle are presentation state, not simulation mutations.
`--perspective-smoke-test` checks rotation, zoom, ground projection, building picking and
bounded tower proportions without running the unrelated desktop input stress checks.
Perspective rendering batches box geometry into a `MultiMesh` per material and roof faces
into shared meshes; forests and roads do not create one scene node per component.
Terrain mesh/texture chunks are cached independently. A buffered visible region prevents
small pans from rebuilding geometry, while selection/placement/range indicators use a separate
small layer. The viewport redraws on changes rather than rendering an unchanged scene continuously.
Camera caching includes viewport cell dimensions, and changed views render for a few
settling frames before stopping. This prevents zoom/resize updates from leaving a stale
or blank subviewport frame; graphical captures wait for those frames before reading pixels.
The graphical performance check covers every zoom, selection, buffered panning and cache-boundary
loads, with a 512-node ceiling, 50ms CPU interaction budget and 60ms frame-p90 budget.
`PerspectiveCity.BuildingCache.cs` retains up to 4,096 completed building models
across scroll-buffer rebuilds, including world-space transforms, roof normals/UVs,
picking volumes, highlights and authored-tree diagnostics. Footprint, type and
rotation must match; map replacement, terrain, roads or founding bounds invalidate
the cache. Non-geometric city updates do not throw away unchanged models.
Foundations near an incompletely loaded buffer edge are not cached. City instance
transforms/colors are uploaded in bulk without changing materials, native resolution,
supersampling or antialiasing. Repeated stationary synchronization reuses camera
corner projections, refreshing them after streamed ground changes.

The performance smoke now includes a 90-frame continuous planar drag that crosses
a buffer boundary, rather than measuring only buffered pans. It reports worst
input/sync time, p90 and worst frame, rebuild count, reused buildings and GC events
for frames over 60ms. It also compares retained building bounds/roof triangles
against fresh rebuilds and reads native MultiMesh transforms/colors back for
validation. Existing thresholds remain unchanged.

On Apple M2 / GL Compatibility at 960x800, populated SF's continuous-scroll
baseline was 159.0ms worst synchronization, 23.8ms frame p90 and 190.8ms worst
frame. The standalone verified run measured **52.8ms synchronization, 19.3ms p90
and 73.0ms worst frame**, reusing 1,897 buildings. An earlier standalone repeat
measured 59.0ms/18.0ms/74.3ms. A run alongside unit tests recorded a 325.6ms
worst-frame outlier despite 54.7ms synchronization; retain that result rather
than claiming all skipping is eliminated.
After post-stream corner-projection invalidation was added, the final SF repeat
measured 59.8ms synchronization, 18.7ms p90 and 74.2ms worst frame; minimap latency
was 466.2ms and road preview 107.8ms, still over their unchanged 250ms/100ms budgets.
The final large random-map drag measured 17.9ms p90 and 25.1ms worst frame.
The existing minimap/road budgets still have overruns: large minimap 251.9ms
against 250ms; SF minimap 459.6ms against 250ms and road preview 145.8ms against
100ms. Cached/fresh geometry, native instance/color checks, building artwork and
interface/archer/troop graphical smokes passed. The broader simulation run still
reports the previously documented seed-1 starter-battle duration failure.
`PerspectiveCity.Magnification` uses 1.9 for the normal view and 3.2 for the close
view. Normal is eased back 5% from the previous 2.0 scale, while the close view stays
at 3.2. New desktop games and restarted/new sessions start at zoom level 1 (the nominal
2x control); loaded games retain saved camera/zoom state. The visual step is about 1.68. Overview zoom levels retain the 1.8 baseline divided by stride.
The nominal 1x/2x controls, UI scaling, legacy overhead grid, cell selection strides
and camera-aware picking remain unchanged. The supersampling factor changes image
quality, not world magnification.
Render sizing uses the effective canvas-to-framebuffer transform and rounds physical
extents up before supersampling. Do not multiply the OS Retina scale into an already
physical framebuffer a second time. Targets exceeding the 16384-pixel texture limit
fail explicitly rather than silently dropping below native resolution.
`ScreenPoint` and input remain in logical map coordinates. `CaptureDisplayImage`
returns a downsampled image in those coordinates for renderer probes; thumbnail
captures use `DisplayRegionToRender` to crop the high-resolution source without
clipping roofs or overhangs. Only the 3D map composite uses linear sampling; terminal
fonts, double borders and the legacy overhead renderer keep their existing treatment.
Model-preview controls fit and clip their textures to the allotted rectangle.
Construction-list thumbnails occupy a fixed inset square above capacity text,
not the full button height; row clipping and the compact rail inset keep cached
high-resolution screenshots from painting over borders, labels or adjacent rows.
Selecting or placing a mounted drop defense shades its exterior station footprints,
independently of AREAS. `DropCoverage` excludes screened/out-of-range patches using
the same eligibility rules, and perspective patches follow the rendered ground.
Each patch is clipped against the actual cached terrain-top triangles and lifted
0.035 units above that triangle's plane. Terrace discontinuities split the overlay
instead of stretching a triangle between corner samples; vertical cliff faces are
excluded. The native defense check measures exact covered area across two levels.
Other weapons show maximum-reach perimeter rings/minimum-range holes, not a filled
promise of unobstructed coverage. The map labels maximum reach without drawing
target-connecting aim lines; actual projectiles remain visible in both map views.
Facing/topology are included in coverage cache keys.
Overhead uses matching drop polygons and maximum-reach rings,
and service-response guides remain screen-space circles.
Selecting one fighter also displays a maximum bow/contact-reach outline and an
explicit clear-shot/contact-validation label, without a target-connecting line; guard reach uses the same
body-aware helper as combat.
The terrain shader filters visual colors independently of nearest-sampled categorical
color data and flow vectors, preserving water, shore and travel semantics.
`RenderingQualitySmoke` compares actual final-output edge coverage against the old
native-resolution/2x-MSAA baseline, checks canvas-scale changes without rebuilding
geometry and saves matched silhouette captures. Existing large-map performance
limits are unchanged; quality-first GPU costs and overruns must be reported.
Perspective range rings draw as antialiased screen-space circles anchored at their projected
source and scaled by camera magnification. They do not inherit camera foreshortening or
terminal-cell 12/22 compensation, and remain approximate timely-response guides.
`TerrainSprite` shades meadow with world-anchored 4x8-pixel quantized patches over
a low-frequency field, using five subdued palette steps. Open water uses matching
4x8-pixel blue blocks with phase-based variation, not single-pixel wave lines.
Tree canopy materials use original 16x16 textures containing 4x4-pixel leaf clusters;
overhead tree silhouettes use coarse clustered shades as well. Water uses a weighted neighboring
cell-density field and bilinear contour shading to round banks while keeping thin channels
and isolated ponds. Shoreline mesh heights interpolate at shared vertices instead of exposing
individual recessed water-cell walls; terrain layers and buildability remain unchanged.
Medieval material cues use original 16x16 procedural pixel textures for mortar, timber,
plaster, thatch and roof tiles. Timber framing is instanced in the same material batches,
not separate scene objects, so additional facade detail retains the large-map performance model.
Reference games inform broad camera, palette and atmosphere choices only. No reference-game
sprites, textures, screenshots, models or traced artwork are bundled; these materials and
building volumes are generated by the project's own rendering code.
Graphical `--perspective-smoke-test --capture <path>` also writes `.river.png` and
`.ranges.png` companion captures for the smoothed diagonal bank and circular guides.
`.zoom05.png` and `.zoom2.png` capture the 0.5x/2x views; the smoke checks roof pixels
after actual zoom-control transitions, not merely scene counts or picking metadata.
Subtle voxel detail uses the same material batches: seeded broadleaf/conifer canopies,
scaled boulder clusters, well coping, aqueduct pier bases, granary supports, roof ridge
blocks and castle cornices/crenellations. `TerrainSprite.Elevation` keeps meadow at 0,
hills from 0.3 to 1.35 world units; water uses a separate gently graded surface
below meadow height, never hill terraces. Cached terrain meshes close the step faces.
Ground picking intersects those visual elevations without changing logical terrain rules.
Hill interiors now rise through four terraces: a readable 0.3-unit grassy base
and three prominent 0.35-unit steps, reaching 1.35 units. The lowest exposed banks
use dark green/earth shading rather than thin tan strips. Flat green tops retain
the ordinary meadow palette; exposed faces use cached, earthy horizontal strata,
not the top's grass texture. Buildings spanning levels sit on level foundations
at their plot's highest terrace rather than disappearing into the hillside.
A cached breadth-first
distance from each hill region's boundary determines height; terrain edits invalidate
the cache, and save/load derives identical terraces from the saved terrain layout.
Coastal singleton/sliver caps collapse visually without changing logical terrain.
Higher terrace tops keep level edges beside water rather than easing down toward
the next terrace; bank faces close the vertical step. Smoothed shoreline-cap
classification and road profiles remain unchanged by the blocky visible shore.
Perspective roads are dedicated meshes, not pixels painted onto terrain.
The sidebar's TILT and ROTATE buttons sit above the minimap zoom controls.
Each button has its own single white border on black; there is no overhead toggle.
TILT cycles through 20, 35 and 50 degrees; ROTATE advances clockwise in 90-degree
steps, wrapping after four clicks. Either button activates the 3D view when
used from overhead. Modal prompts and active placement previews block these
actions, matching sidebar zoom behavior.
The `[` and `]` keys rotate 90 degrees left and right, respectively, with the
same modal/placement guards as the sidebar controls.
`RoadMeshLayout` converts the existing `RoadPath` centerlines to square world
coordinates and simplifies them within 0.2 terminal pixels. Centerline heights
are sampled at most one cell apart before smoothing, so sparse flat stretches
cannot stretch a summit transition into a long shallow trench. Stable terrace
samples within 0.06 units settle back onto the terrace; uniform straight
stretches then coalesce up to six cells. Smoothed centerline heights define the shared
road grade, including raised water crossings. Offset edges define a one-cell local
carriageway or four-cell King's Road, with a 0.12-cell shoulder on either side; joins
share their edge vertices. Grade lookup buckets cover the full miter-support reach,
including exact map/cell boundaries. Uniform-height shortcuts cannot report support
outside that reach.
Paved roads have shallow raised stone edging; dirt roads have a wider, low earthy verge,
and wooden bridges retain timber-colored edge beams. These bands lie inside the road bed,
reuse the pixel materials and cached chunk mesh, and stop at ordinary intersections.
Their actual triangles participate in picking; there are no per-stone scene nodes.
Curved curb fragments interpolate shared inner/outer miter endpoints rather than
offsetting cell-clipped fragments independently. Every touched pavement cell clips
the complete nearby border bands, including bands whose outer edge lies in the next
cell, so diagonal cell crossings cannot lose triangular wedges. Bands split at cell
and road-intersection boundaries before exposed-edge classification. Candidates are
cached per cell/road type rather than recomputed for each pavement fragment; normal
junction openings remain clear and eligible straight strips still coalesce. The perspective
smoke samples actual emitted curb heights around bends/intersections at both zooms
and all four camera headings.
Acute unsupported terrace tips beside
curves are trimmed into supported road grade; broad hill remnants remain intact.
Shared cell edges split at road-grade stations so shoulders and terrace faces meet
without height-interpolation cracks. Bridge approaches close cut faces below the deck
while retaining terrain underneath.
Normal/close-zoom road selection remains one physical map cell, with both halves of a
two-cell highway independently selectable, including bridge decks and rails. Road clicks
must not snap to the logical centerline. At 0.5x/0.25x, a single
coarse selection follows a road-centered ribbon at the zoom's block size so its
cross-section contains the whole highway. `RoadPath.SourceCells` retains logical network ownership
separately from selection. Pointer inspection uses the actual picked surface point; this is not a nearby-road
status fallback. Generic terrain/placement picking remains in physical map-cell space.
Road junctions are ordinary intersections regardless of rank. The former
`Ramp`/`AlongHost` shaping is retired: an acute minor road is not redirected
along a highway as an invented merge ramp. Flat shoulders keep the terrain
material, avoiding decorative tan strips around level intersections.
`TravelRoutes.JunctionDelayUnits` derives a bounded delay for shallow-angle
minor-road approaches from their actual local centerline tangents, not a long
grid-route chord around a traffic circle. It affects
actual least-time travel, is cached until road/terrain edits, and imposes no
extra delay on equal-rank traffic-circle connections.

`RoadSurfaceMeshes` partitions each cell into nonoverlapping road, shoulder and
terrain polygons using Godot's polygon intersection/difference tools. Road types
have deterministic priority at crossings. All surfaces share one world-coordinate
height query, so junctions do not stack coplanar road strips. The remaining
terrain keeps its original terrace height, and explicit cut/fill walls connect
the corridor boundary to it. Road ends, curves, closed loops and junctions use
the same geometry path; the renderer checks that the partitions cover each cell
within 0.001 square cells without holes or overlaps. Bridge corridors retain
the ground/water below; their extra projected surface area is accounted for
separately. Thin retained terrace polygons under 0.25 cells wide are lowered into
supported road grade. Shoulders restore up to 0.12 units of terrain height across
their actual width, meeting shallow cuts/fills flush rather than leaving thin
vertical skirts. Substantial hilltops are not lowered just because their grade
difference is small. Cut faces, terrace seams and retained picking triangles use
the same shoulder support heights. Shoulder restoration fades out for substantial
cuts (0.24 units and above), retaining solid earth faces instead of small bevel
wedges at each terrace. Before triangulation, adjoining road/shoulder/terrain
polygons share boundary vertices, including cuts from neighboring cells. Triangles
and bank walls are split at those vertices so nonlinear grade samples cannot leave
T-junction cracks between an incline and its supporting ground.
Undeformed level-road cells keep the direct triangulation fast path; shared-edge
refinement is reserved for graded terrain, bridge decks and riverbanks.
On hills, all road shoulders and cleared terrace remnants use the earthy road
material, even when flush with the terrace. They never sample the grass atlas;
uncut terrain outside the road corridor retains its grass. Flat meadow
intersections still use grass shoulders.
Where a high terrace edge meets a road cutting, convex tips are excavated along
a bounded eight-segment quadratic curve. Only exposed terrace/corridor joins are
rounded, not ordinary cell seams or untouched hill corners. The curved clearance
uses the same earth surface, cut walls and picking triangles as other remnants.

Water crossings receive bridge decks, parapets/posts and piers. A short valley
with at least a 0.35-unit drop between banks is bridged when its span is no more
than eight world cells, rather than following a steep descent and ascent.
Bridge shape is derived from the same centerline edges and grade query;
logical roads, construction cost rules and saved road layers remain unchanged.
New road plans are limited to a 20% centerline grade, sampled from the proposed
`RoadMeshLayout` at 0.25-world-unit intervals. `CityGame.PlanRoad` is shared by
quotes, previews, commits and road-template validation, so an over-grade stroke
is rejected atomically before spending; existing saved roads are not rewritten.
Bridge deck grades remain pinned during smoothing, and new approaches must also
meet the same limit.
Deck edges have solid 0.12-unit vertical fascia following the exact top mesh,
not an infinitely thin sheet. Railings use thicker 0.13-by-0.18-unit members and
posts spaced two world cells along each continuous span, with restrained
unstriped wood/stone colors rather than fine bright railing textures.
Deck-side triangles are retained in the ground-picking cache. Rails and posts use exact transformed
box intersections; the nearest visible hit resolves to a road cell on the owning bridge path,
instead of selecting adjacent water. Graphical/headless smoke covers railing clicks at four headings.
Abutment excavation checks the clipped deck corridor's vertices and edge
midpoints, not only the logical cell center, so a sloped or curved bridge approach
cannot retain hill grass that protrudes through one edge of the carriageway.

Road and shoulder meshes use nearest-filtered original pixel materials with
restrained stone/dirt variation and clean antialiased silhouettes. They are cached
in 16-cell chunks alongside terrain and bank meshes. Terrain/road revisions
invalidate the appropriate derived geometry; selection and buffered pans do not
rebuild it. Picking retains the actual road, shoulder and terrain triangles, and
selection outlines follow those same surfaces. Graphical smoke scans the
road-cut corridor for exposed background pixels.

The inspector uses the same `RoadMeshLayout` carriageway footprint at the
selected cell center, cached per road-network revision. Bare selected terrain
does not report a road just because an old logical route cell exists there;
visible road meshes crossing other cells are identified too. Picking and the
outline use the same retained mesh triangles. Logical placement, demolition, walking/travel costs and save
layers are unchanged. The overhead renderer retains its curved raster road layer.

The Roads catalogs include `RoadTemplate.TrafficCircle`: one atomic 5x5 cobbled
ring, nine grassy center cells and four cardinal connection points. A fixed
placement preview follows the cursor; clicks/Enter confirm, Escape cancels.
The entire dry, unzoned plot is validated before spending; existing roads in
the center must be cleared first, and higher-ranked perimeter roads are not
downgraded. Placement is one undoable action and saves as ordinary road cells.

`WaterFlowField` derives deterministic downstream directions toward broad water
bodies/outlets. Each river step reduces distance to its outlet, preventing
cycles. Equal-distance routes prefer similar bank clearance and a short
bank-aware lookahead, so ripples travel along the channel rather than across
it toward an arbitrary shortest-path parent. Outlet distances, classification
and rendered water levels are unchanged by this direction preference.
Adjacent water levels change by at most 0.001 units, with total channel
relief capped at 0.12. Lakes stay level and no waterfalls are generated by
default. Water heights never use hill levels, and shoreline blue does not spill
onto raised hilltops. Generated/scenario river identity is retained in an optional
compressed save layer, so a wide river does not become a still lake simply because
its center is several cells from the bank. River paths drain toward classified
sea or broad non-river bodies. A cached flow atlas carries incoming/outgoing directions
and outlet-distance phase. `RiverRippleLayout` defines quadratic tracks joining
water-cell edge midpoints, rounding turns without moving the shoreline or terrain.
Sparse chunky ripple accents travel downstream at 0.75 world cells per second,
with eight updates per second and one active cell per roughly eight distance steps.
Deterministic per-wave offsets vary arrival intervals while preserving continuous tracks across
cells and chunks; cluster sizes and brightness also vary. The float flow atlas retains full outlet
distance so wave identities do not repeat at every eight-cell boundary.
The coarse base-water texture stays stationary; most pixels do not animate. Sparse
ripples use restrained teal highlights over the unchanged base-water texture.
All cached chunks use the same rendered flow clock, including chunks first
revealed by panning.
Decorative river motion continues while gameplay is paused, without advancing the simulation.
`RiverActivityLayout` schedules sparse, staggered splashes and fish jumps independently of
simulation time. A bounded set of at most 24 open-water sites, one per eight-cell region,
uses a single reusable colored cube multimesh for fish bodies/tails and chunky splash droplets.
Candidate sites are cached with terrain; camera changes select the visible nearest sites
without rescanning terrain or letting an off-screen buffered region consume the activity limit.
Fish follow a short raised arc and end in a splash; road/bridge corridors are excluded.
Effects-off and reduced-motion modes freeze flow and hide fish/splashes without rebuilding terrain.
`ShorelineLayout.BankCell` excludes hilltops, preserving their grass palette beside rivers;
the existing earthy cliff faces and lowland bank coloring remain intact.
Road shoulders share one canonical height for each world-space vertex, including cell/chunk
boundaries, so terrace seams cannot create brown wedges inside the tan incline. Terrace-remnant
cleanup is limited to the shoreline's land polygons; water beneath bridge approaches is never
replaced by an elevated shoulder. Natural generated crossings are scanned for background gaps
at four headings, in addition to constructed bridge, shoreline and hill-road fixtures.
Render-on-demand retains two actual settling frames before disabling the viewport
on the following tick, so a flow-clock update cannot be canceled before drawing.
Terrain/road/bank triangle buffers upload their vertex attributes in batches
rather than issuing native calls for every vertex.

`TreeAppearance` supplies deterministic model parts for oak, rounded, tall and spreading
broad-leaf crowns and two tapered, overlapping-tier pine silhouettes. Coordinates select
the shape, proportions and broad-leaf palette; pines use darker evergreen colors.
`PerspectiveCity` batches these parts through the same box/material path for natural
features and planted service-building trees, retaining preview tint, rotation and picking.
Foliage keeps the existing nearest-filtered four-pixel texture clusters. Feature generation,
save data, terrain and legacy glyphs are unchanged.

Tests tied solely to retired painted roads, ASCII map elements, highway merge
ramps and glyph-terrain animation have explicit skip reasons. Dedicated mesh,
partition coverage, geometry, selection, traffic-circle, bridge and flow tests
remain active; gameplay, saves and terminal UI tests are not disabled.
The perspective mesh uses `ShorelineLayout.Cell`: matching land/water polygons
follow the shared smoothed-density contour rather than whole-cell block edges.
Land retains the authoritative natural surface; closed earthy faces descend
to the water along that contour. Wall tops share natural-surface edge splits
and, beside nonbridge pavement, its actual grade. Shore clipping edges are not
road-cut support boundaries. Water-to-water boundaries never produce earth
walls. The density field and contour algorithm remain unchanged, so changing
the visible water edge does not change road centerlines, terrain costs or
saved-map data.
Road bridge classification follows logical whole-cell water too: dry bank
protrusions must not acquire short one-sided bridge decks from smoothed density.
Dead-end curve padding stays inside its dry cell when the outward neighbor is
water; other road curves and actual complete crossings retain their geometry.
Ground mesh surface markers keep water blue and land green independently of raster atlas colors.
Perspective atlases disable baked shoreline sand/blending: mesh surface markers
define the land/water boundary. The padded shoreline atlas stores continuous
water density, coastal distance, beach strength and hill grass eligibility.
Linear sampling and narrow, irregular material feathering join grassy soil to
granular mud without a square outer tint band or detached muddy spots.
The wet margin has a darker, smoother response than inland mud; this changes
roughness and detail normals as well as color, not just a tint over cracked earth.
Hill eligibility and supported height gates preserve grass above the bank.
Opaque shoreline closing faces carry an alpha-zero material marker and borrow
the ground's mud map; their shader does not output transparency. Road/cut
materials, picking faces and all vertex positions remain unchanged.
Only classified sea/ocean coasts have sandy beaches: selected 12-cell coastal
regions extend sand up to 3.5 cells inland, with a 0.25-cell inland transition.
The narrow water-edge slope is separate from the level sandy area. Rivers and
lakes never receive beaches. Sea identity is recorded by the water generator's
body IDs and coastal scenario definitions, persisted as an optional compressed
save layer; older saves without it remain valid and do not guess sea identity.
An 18×18 padded, cell-centered shoreline atlas supplies density and coast distance
independently of mesh tessellation, without triangular color wedges.
Raised hills retain cliffs; beaches do not change buildability or river flow.
Beach vertices carry an explicit land/sand marker even below ground
zero so they cannot be misclassified as water. Coastal building foundations
extend to the actual rendered surface while preserving their level plot height.
Beach eligibility samples cell edges and corners as well as centers, keeping
the inland slope continuous where the density field ends. Both sides retain
shared half-cell edge vertices, avoiding T-junction gaps along slanted banks.
Regression checks compare actual triangle heights on adjoining cell edges,
not just the beach's interior pixels. Natural feature
generation and rendering both require the complete feature footprint to remain
on the land side of the visible contour; existing saved shoreline trees are
suppressed rather than drawn standing in water.
Coastal regions coalesce their internal sample edges before triangulation.
Uncut ground skips road polygon work; convex road intersections use bounded
half-plane clipping, with Godot polygon clipping retained for concave pieces.
Material-state caching avoids redundant native color updates for identical
vertices. The full projected cell-coverage and performance limits remain active.
Land cliff intersections are split
at the road/corridor boundaries and use one region classification for both ends,
preventing black triangular gaps where cuts meet terrace faces.
Road shoulders next to water use the land-side support height, not a
threshold-sensitive land/water corner classification. Shore walls share all
surface-edge splits and reach the actual shoulder height for both cut and fill,
closing the road/shore join rather than leaving unsupported thin surface strips.
Narrow rounded hill cuts retain their connecting wall even when fixed-width
side probes both miss the cleared strip. The remaining-terrain edge's midpoint
identifies that cut boundary directly. Diagonal hill-road smoke checks include
near-endpoint wall samples, not just the middle of broad terrace faces.
Wide-water shoreline masks use a five-cell binomial filter rather than a strongly
center-weighted three-cell filter, suppressing repeated scalloped riverbanks.
Sparse three-cell neighborhoods retain narrow-stream/isolated-pond visibility.
New river generation stamps the continuous centerline with slowly varying widths,
not rounded-cell centers and abrupt two-size stamps. Existing saves retain their
logical water layout while benefiting from the wider visual shoreline smoothing.
Meanders use a quintic endpoint envelope with continuous first and second
derivatives, rather than a piecewise-linear taper that introduces opposing bank
points where it meets the main channel. Broad bends use a lower-frequency course
field; endpoint locations and river-connection validation remain unchanged.
Flat meadow chunks without roads use two triangles instead of per-cell tessellation.
Shared shoreline corner values are sampled once per chunk. Unshaded terrain/cliff
meshes omit unused normal generation. Perspective performance smoke exercises actual
minimap clicks to uncached destinations and measures through the rendered frame,
with a 250 ms click-to-render budget. Land and open-water blocks use packed span
fills; shoreline density samples are lazily cached and invalidated by terrain edits.
Perspective hill tops omit legacy tan edge strokes: separate layered cliff geometry
already depicts changes in height. A fixed northwest light softly brightens raised
grass tops, casts broad green contact shadows on lower neighboring terraces, and
gives opposing cliff faces different brightness. This shading is baked into cached
textures/vertex colors, preserving render-on-demand and avoiding shadow-map overhead.
Grass and water retain richer green and blue/teal five-step palettes; hill shadows
scale those colors rather than mixing in gray, preserving saturation and coarse patches.
Selection and placement outlines retain a two-pixel nominal thickness across zoom
levels and resize events. Their footprint follows the active selection/zoom block,
and their edges follow the rendered ground triangles (including road ramps and
cuttings) instead of floating at a fixed or maximum original cell elevation.
Original rocks have six deterministic silhouettes
(boulder, slab, standing stone, split pair, scatter and layered outcrop), six subdued
stone palettes, and additional scale/rotation variation in perspective. Natural
features use the same whole-cell curved-road-bed clearance as buildings in both views,
preventing trees/rocks from occupying the visible curve outside logical road cells.
Riverbank corner heights are shared by every adjoining ground tile. Cliff walls
join those actual top/bottom corner heights, rather than nominal cell elevations,
so stepped hills meeting smoothed banks cannot leave dark holes in the terrain.
Perspective mode enables `GameSession.CameraEdgePadding`, allowing half a viewport beyond
each boundary so map edges can reach the view center. Overhead retains its original clamp.
Saved views explicitly record this mode to validate negative camera positions; older saves
retain their original behavior. The minimap clips its camera rectangle to actual map bounds.
Perspective drags anchor to a continuous, level ground plane rather than a picked terrain
cell. The renderer retains the fractional camera remainder between input events, avoiding
rotated stair-step motion during slow drags. Trackpad panning uses the same screen-space
translation. Terrain-aware picking and grid-aligned overhead panning remain unchanged.
The indicator batch is flushed independently of whether selected services have range rings.
`BuildingDetailLayout` supplies centered facade bays and symmetric detail spacing.
Glazing stays between the timber posts; story rows avoid floor bands and the central door.
Tower bodies are 0.6 units wide with 0.66-unit caps and eight spaced square perimeter merlons;
curtain-wall blocks stop before the tower corners. Small merlons/caps use plain stone colors
to avoid high-frequency mortar aliasing at normal zoom. Palisaded mottes do not use crowded
stone-style corner towers, and the small gaol uses a separated two-tower gate frontage.
Watch House, Apothecary, Chapel and Tavern now place as 2x1 buildings. Saves accept their
prior explicit 1x1 footprints without expanding into neighboring cells; all other civic
footprint validation remains strict. Prices, capacities, unlocks and service targets are unchanged.

Grain management and Market Cross/Granary placement begin at the permanent Village
milestone (500). `CityGame.GrainRequired` gates imports and hunger effects; locked
grain appears as an unlock label instead of a warning gauge in the sidebar and reports.

The raw bundled DejaVu Sans Mono bytes load directly during source-project runs.
Exported players load Godot's imported `FontFile` resource when the source `.ttf` is absent;
export include filters do not guarantee that imported source files remain available as raw bytes.
Startup verifies registered map glyph coverage. Export presets include the font and
[DejaVu license](../godot/Assets/DejaVu-LICENSE.txt).

Terminal effects (glyphs that shrink, grow, burn and roam) are a separate engine-independent layer; see
[EFFECTS.md](EFFECTS.md).

## Persistence

`SaveGameStore` writes JSON version 2, atomically via `<path>.tmp` followed by replacement.
Development saves are not backward compatible: other versions, obsolete names, unknown fields,
missing state and unsupported compression are rejected explicitly rather than migrated or defaulted.
Godot supplies `user://quicksave.json` in the distinct `TermCityGodot` user-data directory.
The reusable core's fallback path remains local application data plus `TermCity/quicksave.json`;
the desktop application does not use that fallback.
`GameSession.SaveDisplayPath` abbreviates the home directory for the right-aligned bottom status label.
The label is visible only while a save-confirmation dialog is open (`SessionPrompt.IsSaveDialog`).
It shares a single row with cell information, uses at most half the row width, and exposes
the full absolute path in a tooltip. Save guards do not duplicate the path in prompt footers.

Saves include configuration/scenario, name, cash/calendar, RNG state, speed/pause/taxes, growth plan,
last report, the current week's birth/death/migration/event tally, milestones, guide dismissal,
pending dezone removals, building footprints, path wear, service establishment days and all map layers.
Terrain/features/buildings/road types use name palettes. Layers are deflate-compressed and
base64-encoded. Encoding resolves palette indexes once per registered type, not once per cell.
Terrain uses every byte ID, including 255; the empty-cell marker is only used by optional layers.
Load preserves saved configuration and clock timings, rebuilds sparse indexes and starts the session
paused. Medieval state (grain, harvest, hunger, outbreaks, town rank, tribute arrears) is required.
Classic remains an explicit sandbox ruleset, not a fallback for incomplete saves.

Autosave checks every 60 real seconds, rotates three sibling files and never overwrites the
quick-save. Unsaved-progress guards offer save/continue, discard/continue or cancel, and failed
saves block continuation. Failed loads leave the city unchanged and surface an error.

## Rules and extensions

Core tuning is in [GameConfig.cs](../src/TermCity.Core/Simulation/GameConfig.cs):

| Property | Default |
|---|---|
| MapWidth / MapHeight | 160 / 96 |
| Seed / Scenario | 1 / Random; startup picks a seed |
| StartingYear | Current local year minus 800, captured for new games |
| StartingMoney / RoadCostPerCell | 50,000 / 500 |
| MinResidentialCells | 10 |
| ResidentialPerCommercial / ResidentialPerIndustrial | 20 / 10 |
| DefaultTaxRate / RoadServiceReach | 0.09 / 2 |
| MaxNewResidential/Commercial/IndustrialPerWeek | 3 / 1 / 1 |
| GrowthRatePerWeek | 0.02 |
| WeeksPerYear / DaysPerWeek | 52 / 7 |
| Slow/Medium/FastSecondsPerWeek | 16.8 / 8.4 / 2.8 |

Add registered terrain/feature/building/road types through `GameContent`. Generators implement
their existing ordered interfaces. Each glyph must be covered by the bundled font.
Player-placeable roads/buildings appear automatically in area menus; growth buildings declare
their zone. Named scenarios require the default named Meadow/Hill/Water, Tree and road content,
plus growth buildings for every zone.

## Tests and CI

```bash
dotnet test TermCity.slnx -c Debug --filter "TestTier!=Extended"
dotnet test TermCity.slnx -c Debug --filter "TestTier=Extended"
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj \
  --filter "FullyQualifiedName~GodotPresentationTests|FullyQualifiedName~CityScenarioTests"
godot --headless --path godot -- --smoke-test --seed 42 --size large
godot --path godot -- --smoke-test --seed 42 --size SF --capture /absolute/path/city.png
```

Unit tests cover economy/growth, calendar, road networks, generation/water, named-city geography,
occupied districts/service, current-format save/restart round trips and invalid-save rejection, sessions/previews/undo/autosave guards,
minimap images, zoom/pixel mapping, animation density/rhythm, options, city names and synthesized music.
Pure Godot helpers are linked into the test project; running unit tests does not require a display.

[GodotSmoke.cs](../godot/GodotSmoke.cs) runs inside the engine and verifies scene layout, native
keyboard/pointer/trackpad/pinch routing, modal focus/errors, name editing, font/sidebar resizing,
menu highlight retention, save/load/restart, minimap dragging, pause/focus animation and streaming
music. It ignores saved display settings and uses an isolated smoke-save directory.
Success prints `TERMCITY_GODOT_SMOKE_OK`; failures log an error and exit nonzero.
Headless tests supply a logical viewport; screenshots require a graphical display.

CI runs on pull requests targeting main. Windows/Linux/macOS jobs build the complete Release
solution and run xUnit in Debug, excluding `TestTier=Extended`. That opt-in tier groups the
guided playthrough, cave scouting observations, selected large-world generation and
save/restart tests, and broad water and highway seed sweeps. PR CI keeps representative
water and highway seeds and the San Francisco legacy-save migration; the remaining named-city
migrations run in the extended tier. Run that tier locally with the second command above;
omit the filter to run both tiers. The existing category filters still select individual playtests.
A Linux Godot .NET job builds the desktop project and runs headless engine checks, independently
of the xUnit filter.

## Export

Install Godot 4.7.2 .NET and matching .NET export templates from the
[official release](https://github.com/godotengine/godot/releases/tag/4.7.2-stable).
Presets in [export_presets.cfg](../godot/export_presets.cfg) support Windows x86-64, Linux x86-64
and macOS. Create the destination directories, then:

```bash
godot --headless --path godot --export-release "Windows" exports/windows/termcity-godot.exe
godot --headless --path godot --export-release "Linux" exports/linux/termcity-godot.x86_64
godot --headless --path godot --export-release "macOS" exports/macos/TermCityGodot.zip
```

Export paths are relative to the project directory when not absolute; prefer absolute output paths
if launching from a different working directory. macOS signing/distribution is a separate release step.
Retain the bundled font license in exports.

After a successful Windows CI job, download `termcity-windows-x64` from the workflow run's
**Artifacts** section. Extract the entire ZIP on a Windows x86-64 machine and run
`termcity-godot.exe`, keeping its `.pck` and accompanying data folders beside it.
The artifact is a Godot .NET Release export, not the unit-test build output, and is retained
for 14 days. Before uploading, CI checks the exported Windows executable's headless
startup from outside the source tree, including font loading, glyph coverage and UI
initialization. It requires `TERMCITY_GODOT_STARTUP_OK` before exiting after one frame;
this is separate from the full engine smoke suite.

## Diagnostics and performance

F12 shows the last input and loop-gap measurements in the bottom status line.
`--dump-map` offers a UI-free generator check. Engine checks measure visible-cell rebuild timing
and assert that animation does not rebuild cells or mutate saves.

Profile .NET allocations and Godot native resources when investigating leaks or frame-time regressions.
Sparse indexes, lazy network/statistics caches, reusable map/minimap buffers and independent music
prefetching avoid repeated whole-map work. Keep invalid input and save/audio errors visible rather
than substituting silent success-shaped fallbacks.

### Wall fire and firefighting visuals

Wall fire anchors are derived from exposed fragment tops, including surviving
gateposts, crenellations and breach rubble, rather than a section-wide maximum height.
Cached anchors share the wall geometry's rotation and elevation. The fire's base
remains fixed to that surface; overlapping colored blocks change width, height,
tip shape and brightness at deterministic irregular intervals instead of bobbing.
Overhead fire shares the same geometry and flicker samples. Pausing and reduced
motion retain their existing frozen/static behavior.
Civilian crews first lift and tip alternating buckets, throwing connected, widening
sheets of water from the bucket lip along short arcs, rather than dotted particle trails.
The leading edge travels toward the fire before the trailing edge leaves the bucket;
an impact splash appears only once the water reaches the target. Shared arc segments
keep perspective and overhead representations continuous. Crews use buckets
while their repair target is burning. At the existing 33% extinguishing threshold
they switch to hammer-and-board repairs. This is a visual phase of the existing
health-restoration work, not an extra delay, resource cost or combat mechanic.
