# Final cleanup handoff

The synced cleanup worktree's functional checks now pass: the matched-combat
seeds previously passed individually, all 13 archer-assignment tests pass, and
the full headless settlement integration plus native interface smoke pass.
The original 49-minute combined-combat stall remains unexplained and has not
been reproduced. The current large-random perspective run is close to, but
over, its cold-rebuild and minimap budgets; the Standard Housing hero workload
passes. The populated-SF performance workload was not rerun, per scope. No
worker, build, or game process is currently active.

## Working rules

- Preserve the large uncommitted worktree. Do not revert unrelated changes,
  recreate the implementation, commit, or overwrite player saves.
- Check current processes and ownership before editing or validation. Serialize
  builds, tests and native windows; never rebuild underneath a running game.
- Follow the developer guide and applicable repository instructions. Preserve
  geometry, gameplay, source materials, saved footprints and rendering quality.
- Keep tests silent. Do not weaken assertions, skip failures, increase benchmark
  budgets, remove collision/occlusion, or introduce silent fallbacks to finish.
- These are cleanup tasks, not a new artwork redesign.

## 1. Fix the runaway matched-combat workload

- [x] Reproduce each seed separately with bounded diagnostics and progress
  logging identifying population, wave and simulation step.
- [x] Capture useful managed stacks or a CPU profile when progress stalls.
  Distinguish an infinite loop from repeated expensive geometry/cache work.
- [x] Fix the demonstrated root cause; add a small focused regression.
- [x] Rerun the failing case, then all three matched-combat cases.

**Known evidence:** the combined run was stopped after approximately 49 minutes
at 94% CPU without log progress. Isolated `NaturalHillSurfaceTests` passed
29/29 in three seconds. Before the latest boundary fix, combat seeds 42 and 7
failed with open road-support boundaries. Snapped edge projection and vertex
identity were made consistent; three targeted regressions passed, but the full
matched-combat rerun subsequently ran away. Its result is not a pass.

**Road checkpoint (November 29):** the support kernel now drops fragments
that collapse on its stitching grid and stitches exactly collinear grid edges;
cut-wall classification no longer expands road corridors by its picking
tolerance. The captured seed-42 and seed-1 boundary cells and a rounded SF
pavement endpoint have focused regressions. The related terrain and road suite
passed 160 tests, with 23 already-retired raster tests skipped. These edits
remain provisional until the remaining validation below passes.

Bounded, per-seed combat traces completed with progress through population
2,500 / wave 24: seed 42 in 122 seconds, seed 1 in 104 seconds, and seed 7
in 78 seconds. These traces exercised the workload but did not replace its
assertions. The original matched-combat cases passed separately: seeds 42, 1
and 7 in 125, 105 and 78 seconds respectively. The native CPU sample did not
resolve managed frames. The traces show slow progress, not an observed infinite
loop; the earlier 49-minute run's cause is not established.

A fresh 100-second `dotnet-sampled-thread-time` trace of seed 42 produced managed
stack names but no actionable gameplay hotspot: `WaitHandle.WaitOne` accounted
for 36.7% of samples, semaphore waits 19.2%, `Monitor.Wait` 14.7%, `WaitAny`
7.3%, socket polling 4.1%, and the largest identified gameplay method was below
0.3%; 7.3% were missing symbols. This is wall-clock thread sampling, not a CPU
profile. The seed-42 assertion passed in 2m12s, but the profile did not explain
the earlier 49-minute run; the root-cause and regression items remained open at
that checkpoint.

**Combat cache follow-up:** two managed dump snapshots from the high-CPU
investigation exposed repeated archer-post work through
`AssignArcherTarget -> ArcherPostReserved -> ArcherPostHeight ->
WallDamageLayout.ActorWalkHeight -> WallDamageLayout.Fragments ->
WallWaterLayout.Apply`, along with defender path refreshes. Archer-post height
queries now reuse the existing per-defender-step wall-height cache; the cache
is cleared on every defender step so wall damage is observed on the next step.
`ArcherPostWalkHeightsUseThePerStepCache` verifies repeated hits and next-step
refresh after tower damage.

All three matched-combat seeds now pass: seed 42 in 87 seconds, seed 1 in 56
seconds, and seed 7 in 53 seconds. Against the earlier per-seed runs (125, 105
and 78 seconds), these are observed reductions of 30%, 47% and 32%; treat
these as wall-clock comparisons, not benchmark budgets. The 49-minute combined
run has not been reproduced, so its exact trigger remains unproven.
The Debug Godot build passed with zero warnings/errors, and `git diff --check`
passed.

After the synced fixture update, `ArcherAssignmentTests` passes 13/13. The
mixed-threat test now places additional archers in distinct buildable cells
and checks normalized weighted-load balance plus coverage of every threat,
rather than an exact load count that depended on how many long routes had
already been assigned. No `SettlementGarrison` behavior was changed here.

Historical performance observations, before the fresh rechecks below:

Graphical perspective workloads reached their performance checks without road
support exceptions after the final pavement-edge reconciliation. Their existing
budgets failed: cold rebuild 2,212.3 / 2,331.2 / 4,393.2 ms versus 1,500 ms,
and worst minimap click-to-render 450.0 / 551.0 / 701.5 ms versus 250 ms for
random seeds 42 and 1 and populated SF, respectively.
SF frame p90 was 68.7 ms versus 60 ms and road preview was 103.7 ms versus
100 ms. Standard Housing reached its functional summary without a support
exception, but failed hero acknowledgement worst (308.17/250 ms), frame p95
(55.66/33.3 ms), rendered response p95 (102.20/100 ms) and look p95
(54.58/33.3 ms). These are failures, not final passing benchmarks; no baseline
comparison has established whether the road edits caused the overruns. Earlier
SF observations also recorded a 701 ms minimap failure, but those historical
measurements are not a controlled comparison with the current road changes.
The Standard Housing hero/scouting results in this historical run are
superseded by the fresh passing workload below; populated-SF performance was
intentionally not rerun in this cleanup phase.

Start with:

```sh
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore \
  --filter 'FullyQualifiedName~MatchedNaturalTerrainCombatRecordsDamageBreachAndRecovery' \
  --blame-hang-timeout 2min --logger 'console;verbosity=detailed'
```

The timeout is a diagnostic safeguard, not a gameplay/performance acceptance
threshold. Use the existing runner's per-case selection or a temporary bounded
diagnostic to isolate seeds; do not change the test's correctness requirements.

Relevant source:
[SettlementCaveTests](../tests/TermCity.Tests/SettlementCaveTests.cs),
[RoadSupportSurface](../src/TermCity.Core/Rendering/RoadSupportSurface.cs),
[RoadMeshLayout](../src/TermCity.Core/Rendering/RoadMeshLayout.cs),
[NaturalHillSurface](../src/TermCity.Core/Rendering/NaturalHillSurface.cs),
[TerrainSprite](../src/TermCity.Core/Rendering/TerrainSprite.cs),
[SettlementAttacks](../src/TermCity.Core/Simulation/SettlementAttacks.cs).

Existing evidence, if still available:

- `/tmp/termcity-environment-support-final.log`
- `/tmp/termcity-support-hang-sample.txt` (native sample; managed frames were not symbolized)
- `/tmp/termcity-natural-terrain-isolated.log`
- `/tmp/termcity-environment-results/natural-terrain-isolated.trx`

## 2. Correct the remaining scouting status cues

- [x] Distinguish an active searching scout from pending launch/replacement.
  `Scouts pending` covers initial launch and replacement; `Scouts searching`
  requires a live mission actor. Returning/report/preparation priorities are
  preserved, including mixed-cave and dead/missing-actor cases.
- [x] After the first raid, show a truthful deferred/pending-route status when
  the countdown reaches zero, the previous assault is finished, and the next
  raid cannot yet start. Show `Raid pending`, without guessing which launch
  gate is waiting or leaving `Raid N in 0:00` indefinitely.
- [x] Add focused cases in existing tests and verify the actual sidebar,
  including narrow windows. Preserve legacy non-scouting status behavior.

Validation: 64 focused scouting/legacy-countdown, hero-collision and building-
entrance checks passed; Debug built with zero warnings/errors. The graphical
scouting smoke passed pending/searching/returning/report/preparation/emerging/
expired-raid states, actual scout picking and the real 24-member first raid.
Actual sidebar labels fit at both 960 and 640 pixels, with shared terminal
tooltip frames. The 100-person milestone is explicitly diagnostic, not a
claim that this fixture grew a 100-person city.
The ordinary latest-Debug SF preview also stayed alive and error/warning-free
through a 90-second delayed-startup watch.

Native integration also exposed and repaired first-sync wall collision using
an uninitialized renderer map, construction crews dereferencing retired plots
before simulation cleanup, and rotated goblin pick boxes using different scale
order from their rendered parts. Wall capture now receives its authoritative
map explicitly; crews validate current reservations and invalidate on map
changes; actor picking reuses emitted transforms. The existing armored-goblin
review passed five poses, two views, 101 armor pick hits and cached rig reuse,
without changing artwork or combat timing. Resize-aware diagnostic centering
and explicit milestone dismissal keep these checks on-screen and unblocked.

The final renderer regression passed all random-map budgets: cold 1,470.2 /
1,500 ms (only 29.8 ms headroom), minimap 235.0 / 250 ms and frame p90 27.6 /
60 ms. Populated SF still **fails** cold 3,059.0 / 1,500 ms and minimap 399.2 /
250 ms; frame p90 passes at 40.8 / 60 ms. Geometry/material/normal checks,
zero-upload resource remounts, picking and road previews passed in both.
These existing performance failures remain open; this closes task 2, not the
broader integrated-validation or performance cleanup.

Relevant source:
[SidebarReport](../godot/SidebarReport.cs),
[CityPanel](../godot/CityPanel.cs),
[SettlementCaveScouting](../src/TermCity.Core/Simulation/SettlementCaveScouting.cs),
[SettlementSiege](../src/TermCity.Core/Simulation/SettlementSiege.cs),
[CaveScoutingTests](../tests/TermCity.Tests/CaveScoutingTests.cs).

Scouts do exist and render as goblins: a player's save and the running window
confirmed one exploring far from the cave. Do not "fix" this by teleporting
scouts, making discovery omniscient, or changing combat ranges.

## 3. Finish integrated functional validation

Prerequisite: tasks 1 and 2 pass.

- [x] Run a combined focused Core regression selector covering terrain/roads,
  hero support and presentation, cave persistence/clearance, scouting,
  garrison assignments and crowd/attack behavior. The combined selector passed
  343 tests with no skips.
- [x] Build Debug with no warnings/errors:

  ```sh
  dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
  ```

- [x] Run the existing native scouting diagnostic: actual emergence and
  movement before 100 population, physical discovery/return, report memory,
  preparation UI, and the first mixed raid.
  The latest graphical `--cave-scouting-smoke-test --seed 42` passed with
  `TERMCITY_CAVE_SCOUTING_SMOKE_OK`: emergence, physical discovery/return,
  report/preparation UI and the first mixed raid all passed before the
  diagnostic 100-person milestone. Its real armored-goblin review passed five
  poses in two views with 98 armor-picking hits and cached rig reuse. The
  climbing arms now use fixed 0.30-unit segments; a focused core test verifies
  both mid-ladder grips remain reachable without weakening the solver.
- [x] Verify terrain/road/shore triangle sampling, hero support, picking,
  actor/feature grounding and foundation previews agree, including proposed
  terrain, cancellation, chunk seams and immutable old packets.
  The latest Debug `--headless --size small --seed 42 --perspective-smoke-test`
  now completes with `TERMCITY_PERSPECTIVE_RENDER_OK` and
  `TERMCITY_GODOT_SMOKE_OK`. This includes the six-tree/six-rock fixture,
  road-grade rejection, terrain edges, river beaches, shore-road seams,
  rotations, roads, footpaths and foundation checks. The earlier beach
  assertion queried a streamed building before centering/prefetching its object
  chunk; the smoke now centers on the fixture and awaits object prefetch.
  Follow-up native graphical validation passed `TERMCITY_PERSPECTIVE_RENDER_OK`
  and `TERMCITY_GODOT_SMOKE_OK`, including road-grade rejection at the 20%
  limit with visible guidance, river/shore/bridge checks, rotation, picking and
  foundation previews. Downstream ripple checks passed at both playable zooms
  (4/4 samples at zoom 0 and 3/3 at zoom 1); inspected captures show the
  water-to-muddy-bank transition without the prior voxel edge. Exact combined
  ground geometry/material/normal validation and retained mesh/material
  remount with zero uploads also passed. The focused Core suite covers proposed
  foundation versus committed terrain without mutating the published surface,
  cancelled build previews, continuity across cell/chunk boundaries, and
  immutable adjacent support packets; see
  [NaturalHillSurfaceTests](../tests/TermCity.Tests/NaturalHillSurfaceTests.cs),
  [RoadMeshLayoutTests](../tests/TermCity.Tests/RoadMeshLayoutTests.cs) and
  [SessionFeatureTests](../tests/TermCity.Tests/SessionFeatureTests.cs). A
  no-build rerun of the focused terrain/road/session/hero-collision selector
  passed 200/200 tests.
- [x] Exercise the six-tree/six-rock fixture, actual bound materials,
  frontmost triangle picking, collision and retained-resource remounts.
  The graphical tree-variation smoke passed all 12 views, including actual
  rendered-triangle picking, finite normals/tangents, bound mipmapped
  materials, retained shared resources and zero-upload remounts.
- [x] Verify quiet footer, header-only pause, first-corner Escape reset,
  enemy-only hero health bars and narrow-window layout.
  The first-corner smoke now rotates to the unobstructed side of the terrain
  (the default azimuth occludes that corner), projects the rendered ground
  height, then restores the original camera before subsequent checks. The
  full headless settlement smoke passes, including extension-growth tooltip
  content and 960/640-pixel layouts; the native interface smoke also passes.
  A native settlement run passed its initial rendering and repair checks but
  stopped at active-swarm frame p90 62.8/60 ms. This near-limit performance
  overrun is disclosed separately, not counted as a UI failure or hidden.
- [x] Verify normal defaults: manual well/woodlot, no generated roads,
  approved pack-only housing/construction; preserve loaded/legacy rules.
  The focused defaults/persistence/housing selector passed 141 tests; its
  founding fixture now leaves room outside the seeded cave's clearance area.
- [x] Recheck cave rotation/zoom, six largest-body lanes, founder entry/exit,
  shared maps and map-replacement lifecycle after any dependent changes.
  The graphical `--cave-smoke-test --seed 42` passed with
  `TERMCITY_CAVE_SMOKE_OK`: 16 views, six largest-body lanes, founder entry and
  exit, pillar blocking, rendered shell/dirt, shared maps and map-replacement
  lifecycle. This replaces the earlier invalid headless dummy-renderer retry.

Use existing diagnostics rather than introducing a new validation framework:
[CaveScoutingSmoke](../godot/CaveScoutingSmoke.cs),
[CaveSmoke](../godot/CaveSmoke.cs),
[GodotSmoke](../godot/GodotSmoke.cs),
[HeroSmoke](../godot/HeroSmoke.cs),
[StandardHousingSmoke](../godot/StandardHousingSmoke.cs),
[ArmoredGoblinSmoke](../godot/ArmoredGoblinSmoke.cs).

The 600-second natural-map checkpoint is user-approved **observation data**,
not a gameplay deadline. The scouting worker reported 31/31 passing checks:
21 strict behavioral checks and 10 observation runs. Six checkpoint misses
remain explicitly recorded; do not erase them or call them gameplay failures.
See [PLAYTEST](PLAYTEST.md).

## 4. Measure final performance

Prerequisite: integrated functional checks pass.

- [x] Run existing large-random and populated-city perspective workloads.
- [x] Measure real minimap click-to-visible-render latency, not buffered pans
  or preparation completion alone.
- [x] Measure populated hero/ranged frame and input latency, including enemy
  health overlay and scouting/navigation work.
- [x] Verify selection does not rebuild the city and remounts retain shared
  meshes/materials/buffers without unnecessary uploads.
- [x] Investigate substantial regressions. If only a near-limit overrun remains,
  disclose measured result, budget and overrun rather than repeatedly tuning
  or weakening the benchmark.

The latest native graphical performance runs (Debug, seed 42) measured:

| Workload | Cold rebuild (budget 1,500 ms) | Minimap click-to-render (budget 250 ms) | Frame p90 (budget 60 ms) |
| --- | ---: | ---: | ---: |
| Large random | 1,605.1 ms (105.1 over) | 292.9 ms (42.9 over) | 29.4 ms (pass) |
| Populated SF | 3,305.5 ms (1,805.5 over) | 468.9 ms (218.9 over) | 41.7 ms (pass) |

Selection, pan, picking and road preview passed in both runs. The harness
asserted selection and buffered pans do not rebuild geometry, and road preview
does not rebuild the existing city. Combined-ground validation passed and
remounts retained shared mesh/material identity with zero uploads. The SF
overrun is substantial; these measurements do not isolate its cause, so
the budget failure remains explicit rather than weakening thresholds.

Comparison against the prior optimized checkpoint shows the latest large
sample is 155.7 ms slower cold and 64.5 ms slower for minimap rendering than
1,449.4/228.4 ms; the SF sample is 237.0/48.6 ms slower than 3,068.5/420.3 ms.
Other late-stage logs span 1,423-1,616 ms cold and 222-281 ms minimap for the
large map, and 3,032-3,246 ms cold and 365-464 ms minimap for SF. This evidence
does not establish a new regression beyond prior run variation. Existing
bounded traces identify natural-terrain/road-support chunk preparation as the
dominant remaining SF minimap cost; earlier optimization removed repeated
support-cache scans and reused terrain samples. The recent unprofiled run does
not isolate a new cause, so the performance investigation is complete without
claiming that the SF cold/minimap budgets pass.

An earlier ranged hero performance run (100-person debug settlement, 24 enemies)
was over budget: acknowledgement p95/worst 192.58/270.90 ms
(100/250 ms), frame p95 159.59 ms (33.3 ms), rendered-response p95 300.57 ms
(100 ms), and look p95 159.52 ms (33.3 ms). It recorded `bars-peak=0`,
navigation 0.00 ms and three route-cache hits, so it did not exercise visible
health bars or active scouting/navigation work in that camera/fixture. The
separate graphical hero smoke passed its visible enemy-health-bar assertion
and interaction checks (latency p95 29.47 ms, worst 177.29 ms within its
100/250 ms budgets). This earlier run is superseded by the controlled populated
diagnostic and final measurements below. A no-build selector for
`HeroRangedTests` and `HeroSchedulingTests` passed 23/23. The documented
`hero-grown-967.json` fixture was not available; the controlled diagnostic
below supplies the combined scenario without that save.
A wider no-build selector including scouting/navigation tests was stopped after
120 seconds with no completed result to avoid further load while the preview
remains active; it is not counted as a pass or failure.

The controlled `--hero-scouting-performance-test --hero-ranged-loadouts --seed 42`
fixture now uses a non-cave-adjacent debug settlement so the scout remains in
active exploration, clears a 28x16 exterior lane, and stages one living siege
attacker there. It does not move the scout or bypass collision/occlusion checks;
the real enemy health overlay must still pass `TryEnemyHealthPoint` and draw.
The focused `DebugSiegeControlsTests` passed 14/14 and the Debug build completed
with zero warnings/errors.

Two initial graphical 10-second runs reached measurement with one visible health
bar, one active scout, and peak cave-navigation work of 256 units. Across
426-430 samples, acknowledgement p95 was 84.67-97.30 ms, but worst acknowledgement
was 496.95-669.80 ms; frame p95 was 68.02-68.36 ms; rendered-response p95 was
109.92-121.72 ms; and look p95 was 67.94-68.21 ms. Those runs failed their
budgets. Inspection found the harness retained pending and collected input
samples from pre-measurement preparation/aiming. It now resets those samples at
the timed-window boundary, so setup acknowledgements cannot inflate the
workload's worst-case result.

Two subsequent graphical 10-second runs passed every budget:

| Metric | Run A | Run B | Budget |
| --- | ---: | ---: | ---: |
| Acknowledgement p95 | 30.06 ms | 28.37 ms | 100 ms |
| Worst acknowledgement | 129.25 ms | 118.57 ms | 250 ms |
| Frame p95 | 29.09 ms | 28.45 ms | 33.3 ms |
| Rendered-response p95 | 48.47 ms | 47.44 ms | 100 ms |
| Look p95 | 28.63 ms | 28.16 ms | 33.3 ms |
| Peak simulation backlog | 0.107 s | 0.107 s | <1 s |

Both runs drew one enemy health bar, observed one active scout, and recorded
256 units of cave-navigation work. The printed end-of-run population was 96;
the fixture passed its 100-person precondition before setup. Frame worsts were
128.31/118.44 ms, but the defined frame acceptance threshold is p95. The final
Debug build and focused hero tests pass; no validation process remains running.

The earlier focus-gate attempts are superseded by the successful graphical
smoke above. The Debug build completed with zero warnings/errors. The final
Debug preview launched successfully, loaded `Main.tscn` and `Main.cs`, and
emitted no startup error/warning matches before the user closed it.

Relevant diagnostics:
[PerspectivePerformanceSmoke](../godot/PerspectivePerformanceSmoke.cs),
[HeroPerformanceSmoke](../godot/HeroPerformanceSmoke.cs),
[MinimapJumpSmoke](../godot/MinimapJumpSmoke.cs),
[MinimapTraversalSmoke](../godot/MinimapTraversalSmoke.cs),
[PersistentValidation](../godot/PerspectiveCity.PersistentValidation.cs).

Fresh non-SF rechecks:

- Large-random perspective (seed 42): cold rebuild 1,678.8/1,500 ms and worst
  minimap click-to-render 266.3/250 ms fail by 178.8 and 16.3 ms; frame p90
  passes at 25.4/60 ms. Selection, pan, picking, road preview, combined-ground
  validation and zero-upload resource remounts pass. These close-to-budget
  overruns are recorded without additional tuning or threshold changes.
- The Standard Housing hero/scouting workload
  (`--hero-scouting-performance-test --hero-ranged-loadouts --seed 42`) passes:
  acknowledgement p95/worst 30.91/131.34 ms, frame p95 31.65 ms, rendered
  response p95 50.04 ms and look p95 31.28 ms. It observed one health bar,
  one active scout and 256 units of navigation work. Budgets remain
  100/250 ms acknowledgement, 33.3 ms frame/look and 100 ms response.

### Perspective performance investigation

The latest complete, **unprofiled graphical** runs after the cave mud change
still fail the original budgets:

| Workload, seed 42 | Cold rebuild / 1,500 ms | Minimap click-to-render / 250 ms | Frame p90 / 60 ms |
| --- | ---: | ---: | ---: |
| Random 640 x 640, 3,332 roads | 2,277.9 ms | 460.1 ms | 42.4 ms |
| SF, 5,102 residents, 1,452 buildings, 7,722 roads | 4,562.6 ms | 724.1 ms | 69.8 ms |

Selection, buffered pan and picking remained below 6 ms in both runs, against
their 50 ms budgets. Combined-ground correctness and scene-instance remount
checks passed, including retention of mesh/material identity with zero uploads.
The SF frame overrun is 9.8 ms (16.3%); cold rebuild and minimap failures are
substantial, not merely near-limit results. No controlled pre-road-fix or
pre-mud comparison establishes which change introduced these costs.

Bounded managed traces of both workloads and a separate GC-only SF trace
identify these priorities:

1. **Natural terrain and road-support preparation.** SF minimap destinations
   spent 500.0-506.7 ms in the ground worker, within 721.6-724.1 ms total
   click-to-render. The worker prepares missing chunks serially. Managed
   stacks repeatedly enter `RoadSurfaceMeshes.Prepare`, natural-chunk
   construction, `NaturalHillSurface.VertexHeight`, road-support construction,
   and `SmoothGroundNormal`. A natural vertex evaluates the analytic height
   five times for its height and finite-difference normal; adjacent vertices
   repeat overlapping samples. `BoundarySample` itself interpolates cached
   triangles, but can trigger an uncached neighboring chunk. Investigate reuse
   of identical height samples and existing normals without changing the
   authoritative surface, road clipping, collision or picking.
2. **Main-thread cache accounting in streaming.** `AdvanceObjectChunks` runs
   cache trims after its 4-20 ms work loop. Several trims and warming checks
   evaluate `CpuCacheBytes`, scanning retained collections.
   `RoadSurfaceMeshes.EstimatedManagedBytes` is invalidated on preparation;
   recalculation reaches `RoadMeshLayout.SupportCacheBytes`, which scans and
   deduplicates all support cells while holding the same cache lock used for
   geometry construction. Main-thread accounting and lock-wait stacks appear
   in the traces. Replace repeated scans with correctly maintained byte totals
   or published snapshots before increasing worker concurrency; preserve
   deduplication, eviction accounting and memory limits.
3. **Synchronous first-use environment maps.** Both workload traces spend
   approximately one second of sampled stack occupancy in
   `EnvironmentSurfaceArtwork.Create`, called from `EnvironmentTextures`.
   This is original grass/earth/water/vegetation material generation, not
   evidence that cave mud is the cause. The small preparation-profile
   `textures` field does not measure all this work. Consider precomputed maps
   or managed preparation before first visibility, retaining the approved
   artwork and native-resource lifecycle.
4. **Allocation pressure contributes, but GC alone is insufficient.** In
   the first 20 seconds of a separate GC-only SF trace, GC and GC-preparation
   suspensions totaled 596.9 ms; the longest suspension was 8.9 ms.
   Continuous-scroll spikes also coincide with collections and no geometry
   rebuilds, but coincidence does not establish their complete cause. The
   sampled-thread profiler adds its own runtime suspensions: its SF trace
   contained 3,691.9 ms classified `SuspendOther`, separate from 669.3 ms of
   GC/GC-preparation suspensions. Do not report profiler suspension time as
   application GC time or treat sampled stacks as exclusive CPU measurements.

Sampled stack occupancy corroborates these paths in both workloads; it is
inclusive, overlaps across threads, includes waits, and is not additive to
the benchmark stage timings. Traced timings are not replacement baselines.
The minimap diagnostic measures the actual GUI click through three process
frames, full readiness, and rendered output; removing those waits would
change the requirement rather than fix the latency. Native rendering/driver
cost remains unattributed: `viewport-gpu=0.0ms` is not proof of zero GPU work.
No renderer code or acceptance threshold was changed by this investigation.

### Implemented performance checkpoint

The subsequent optimization changes preparation, not artwork or acceptance
budgets:

- Publish reference-counted support-cache byte totals without scanning cells
  under the geometry lock. Raw/conformed aliases and both eviction thresholds
  remain accounted for; dynamic support bytes are not hidden in a stale mesh
  estimate.
- Reuse analytic terrain heights across each chunk's normal stencil. Flat
  regions avoid the hill kernel only after checking its complete dependency
  halo; shared heights/normals, beaches, foundations and cave datums remain intact.
- Prepare independent environment-map pixel rows with at most four workers.
  SHA256 comparisons of all five albedo/roughness and normal map pairs matched
  the original bytes exactly; overlapping artwork stamps remain serial.
- Use at most two isolated road-preparation caches over the same immutable
  natural surface and captured simulation state. Initial ground and offscreen
  object-support misses use this bounded preparation rather than blocking the
  main-thread streaming slice. Lazy map fields are initialized before workers
  share the snapshot. Native uploads, frozen transitions and publication remain
  on their existing main-thread paths.
- Aggregate visible-object statistics in one ordered pass. Footpath relief uses
  reusable scratch storage and one final face array, retaining shared lifts,
  grade limits, triangle order and colors.

Final complete **unprofiled graphical** results, same seed 42, window, native
render target and 8x MSAA as the investigation baseline:

| Workload | Cold rebuild, before -> after | Worst minimap, before -> after | Frame p90, before -> after |
| --- | ---: | ---: | ---: |
| Random 640 x 640 | 2,277.9 -> 1,449.4 ms | 460.1 -> 228.4 ms | 42.4 -> 22.0 ms |
| Populated SF | 4,562.6 -> 3,068.5 ms | 724.1 -> 420.3 ms | 69.8 -> 43.5 ms |

Random passes all original budgets, though cold rebuild has only 50.6 ms
headroom. SF cold rebuild improves 32.7%, worst minimap latency 42.0%, and frame
p90 37.7%. SF frame, selection, buffered pan, picking, render-node count and road
preview pass. **SF still fails cold rebuild by 1,568.5 ms against 1,500 ms and
minimap by 170.3 ms against 250 ms.** Those are substantial remaining failures,
not near-limit passes. A preceding run of the same final code measured
3,114.6 / 365.8 / 44.1 ms for SF cold/minimap/frame p90; report the final result,
not the best intermediate sample.

Final verification: 261 focused terrain/road/path/cave/hero-collision tests
passed, with one already-retired painted-road test skipped; Debug built with
zero warnings/errors. Native cave validation passed all 12 rotation/zoom views,
six largest-troll lanes, founder traversal, picking, placement rejection and
map-replacement lifecycle. Native minimap validation passed retained complete
frames, blocked pending picking/input, rapid-jump/rotation/zoom coalescing,
pressure and cancellation checks. Warm returns measured 23.5-32.3 ms without
object/ground uploads. Both performance workloads passed combined-ground
geometry/material/normal checks and retained-resource remounts with zero uploads.
Captures were inspected; render quality and terminal UI treatment are unchanged.
This checkpoint does not close the separate combat investigation, scouting
status tasks or remaining broader integrated cleanup.

### Ordinary SF preview rendering follow-up

The interactive preview subsequently logged `A road support boundary did not
close` at cell `(276, 324)`, leaving the map area broken. The earlier startup
check was insufficient: the failure appeared during subsequent preparation,
and the performance fixture did not exercise this cell.

The exact ordinary `--size SF --seed 42` configuration reproduces the failure
in a serial Core test. Snapping convex clip fragments creates small overlaps
and same-direction duplicate edges; cancelling reverse edges in a set loses
boundary multiplicity and leaves an open graph. Road-support contours now use
Clipper2 non-zero integer union on the existing snap grid instead of that
stitcher. Hole partitioning, disjoint triangulation and shared support facets
remain intact. Added focused overlap/hole regressions and coverage of the
entire failing chunk. No exceptions are suppressed or replaced by missing mesh.

Validation after the repair:

- 264 focused terrain/road/path/cave/hero-collision tests passed; one retired
  painted-road test skipped. Debug built with zero warnings/errors.
- Native minimap transition/coalescing/cancellation/reuse checks passed.
  Graphical random and SF runs passed shared-ground geometry, normals/materials,
  retained-resource remount, picking and road-preview checks.
- The ordinary maximized SF preview was visually inspected, including rotation,
  zoom, selection and an actual minimap jump. Its log remained free of errors
  and warnings throughout an additional 90-second delayed-error watch.
- Random still passes all budgets: cold 1,435.5 ms, minimap 239.4 ms and frame
  p90 22.9 ms. Cold has 64.5 ms headroom; minimap is near its 250 ms limit,
  with only 10.6 ms headroom.
- **SF still fails** cold at 3,055.6 / 1,500 ms and minimap at 408.9 / 250 ms.
  Frame p90 passes at 39.9 / 60 ms. These are retained, disclosed performance
  failures, not map-rendering exceptions or near-limit passes. Quality and
  benchmark thresholds were unchanged.

### Distance-aware grass follow-up

The first material pass gradually prefiltered distant albedo and faded normal
detail. Its overview treatment is superseded by the correction below. Geometry,
texture resources, resolution, antialiasing and budgets remain unchanged.

- Debug built with zero warnings/errors. The graphical cave smoke passed all
  12 rotation/zoom views, frontmost picking, placement rejection, traversal and
  lifecycle checks. Both performance routes exercised selection, buffered
  panning at every zoom (including 0.25x), real minimap clicks and road previews.
- A matched 23,323-pixel grass patch at 0.25x reduced fine-detail RMS from
  0.0049443 to 0.0032290 (34.7%), retaining 97.5% of its luminance variation.
  The matched 2,750-pixel close-up grass patch was pixel-identical.
- Fresh seed-42 native measurements, before -> after:

  | Workload | Cold rebuild (1,500 ms) | Minimap click-to-render (250 ms) | Frame p90 (60 ms) |
  | --- | --- | --- | --- |
  | Large random | 1,691.5 -> 1,491.3 ms | 267.1 -> 250.2 ms | 26.2 -> 24.9 ms |
  | Populated SF (5,102 residents) | 3,119.6 -> 3,105.2 ms | 387.3 -> 411.3 ms | 48.3 -> 44.5 ms |

  Frame times pass in both workloads. Random cold passes with only 8.7 ms
  headroom; minimap still fails by 0.2 ms. SF retains its substantial pre-existing
  cold/minimap failures (1,605.2 ms and 161.3 ms over budget respectively).
  Both performance commands therefore still exit unsuccessfully; these are not
  all-budget passes. No thresholds were weakened or performance failures hidden.

### Overview-pattern correction

The first pass retained visible mottling and periodic color bands. Its fade also
measured internal supersampling pixels rather than final display pixels.
Ground/cave materials now supply their render scale; distant grass fades to the
texture's average-color mip and suppresses grass-only sinusoidal grouping.
Fully distant grass uses one color lookup with no normal lookups or lattice
blending. Close-up samples, actual terrain lighting/shadows, and earth/water
materials remain unchanged. The close-up blades are still texture/normal-map
marks, not upright grass geometry.

- Debug built with zero warnings/errors. The first graphical attempt failed a
  founder-HUD label-ink capture assertion; an unchanged rerun passed all 12
  rotation/zoom views, picking, placement rejection, traversal and lifecycle.
  No shader compilation errors were reported.
- Matched clear-grass overview patch (2,400 pixels): luminance deviation fell
  from 0.0165221 to below 0.0000002. The larger comparison region also contains
  scattered object edges/shadows, so it is not an isolated texture measurement.
  The matched 2,750-pixel close-up patch remains pixel-identical.
- Latest seed-42 native results, retaining all original budgets:

  | Workload | Cold rebuild (1,500 ms) | Minimap click-to-render (250 ms) | Frame p90 (60 ms) |
  | --- | --- | --- | --- |
  | Large random | 1,512.1 ms: fails by 12.1 ms | 243.5 ms: passes, 6.5 ms headroom | 26.2 ms: passes |
  | Populated SF (5,102 residents) | 3,084.8 ms: fails by 1,584.8 ms | 374.9 ms: fails by 124.9 ms | 41.7 ms: passes |

  Both performance commands still fail their aggregate budget checks. Random
  cold is near its limit; SF retains the known substantial load/minimap overruns.
  Selection, buffered panning, picking and road-preview checks passed.

### Irregular meadow revision (initial overview pass)

The uniform overview color was rejected. Distant grass now retains restrained
world-space variation: a domain-warped broad field plus a differently oriented
smaller field, with slight hue variation. There is no repeating overview
texture tile or sinusoidal grass-band overlay. The noise is deterministic in
world coordinates, not regenerated while panning. This supersedes the uniform
far-color direction above; close-up blade artwork remains texture-based.
No new geometry, textures, scene nodes or per-frame CPU preparation were added.

- Final Debug build passed without warnings/errors. The final graphical cave
  smoke passed all 12 rotation/zoom views, frontmost picking, placement rejection,
  founder/troll traversal and lifecycle checks.
- A clear 2,400-pixel grass patch at 0.25x retains 76 rendered colors and luminance
  deviation 0.0106746, rather than the previous uniform patch's below-0.0000002
  deviation. The 2,750-pixel close-up comparison remains pixel-identical.
- Final seed-42 large-random performance passes all budgets: cold 1,492.2 /
  1,500 ms (only 7.8 ms headroom), minimap 232.7 / 250 ms, frame p90 23.6 / 60 ms.
  Selection, buffered panning, picking and road previews pass. An earlier
  higher-contrast iteration measured cold 1,673.3 ms; do not treat the final
  near-limit cold pass as evidence that the underlying load variability is fixed.
- Populated SF retains its known failures: cold 3,113.7 / 1,500 ms (1,613.7 ms
  over), minimap 376.3 / 250 ms (126.3 ms over). Frame p90 passes at 43.7 / 60 ms;
  selection, panning, picking and road previews pass. The SF command still exits
  unsuccessfully. Budgets, native target resolution and antialiasing are unchanged.

### All-zoom meadow revision (broad color pass)

The approved irregular meadow variation now applies at every zoom, including
0.75x, 1x and 2x. Removed the old grass color/normal stamp sampler, its zoom
cross-fade, unused shader bindings and grass-only sinusoidal grouping. Grass
uses the real terrain normals; earth, water, rock and shore treatment remain
unchanged. No geometry, texture resources, render resolution or AA were added
or reduced.

- Debug built with zero warnings/errors. The cave graphical smoke now includes
  the exact 0.75x zoom at all four rotations: all 16 views passed, including
  picking, shared material maps, placement rejection, traversal and lifecycle.
  Inspected 0.75x, normal and close captures: the old blade stamps do not return.
- Latest large-random result: frame p90 24.3 / 60 ms and minimap 239.3 / 250 ms
  pass; cold 1,523.4 / 1,500 ms fails by 23.4 ms (near-limit). Selection, buffered
  panning, picking and road previews pass. The aggregate command still fails.
- Latest populated SF result: frame p90 48.3 / 60 ms passes. Known cold/minimap
  failures remain at 3,132.6 / 1,500 ms (1,632.6 ms over) and 421.5 / 250 ms
  (171.5 ms over). Selection, panning, picking and road previews pass. The
  aggregate command still fails. Original budgets remain unchanged.

### Close-up grass surface detail (sharper pass)

The broad-only meadow looked fuzzy nearby. Added smaller irregular clumps and
fine color variation, with shallow relief from analytic gradients of the same
procedural height fields. Different field scales/orientations avoid the old
blade stamps. Projected display-pixel footprints, corrected for supersampling,
fade only unresolved small detail; the approved broad meadow remains at all
zooms. Ground and cave turf share this path. No new geometry/textures or
changes to simulation, roads, water, native target resolution or AA.

- Debug built with zero warnings/errors. All 16 graphical cave views passed,
  including 0.75x/1x/2x at four rotations, picking, placement rejection,
  traversal, shared maps and lifecycle checks.
- Matched close-up grass patch: fine-detail RMS increased from 0.0004065 to
  0.0011911 (2.93x). The matched 0.25x grass patch is pixel-identical to the
  approved all-zoom meadow baseline. Captures were inspected at 0.75x, 1x and 2x.
- Large random: frame p90 26.4 / 60 ms passes; minimap 246.7 / 250 ms passes
  with only 3.3 ms headroom. Cold 1,500.8 / 1,500 ms fails by 0.8 ms, so the
  aggregate performance command still fails. Selection, panning, picking and
  road previews pass. The original budget was not rounded up or weakened.
- Populated SF: frame p90 44.2 / 60 ms passes. Known cold/minimap failures remain
  at 3,149.6 / 1,500 ms (1,649.6 ms over) and 365.7 / 250 ms (115.7 ms over).
  Selection, panning, picking and road previews pass; the aggregate command
  still fails. These retained overruns are not hidden by the sharper material.

### Softer fine-detail blend

The sharp pass looked pixelated at 0.75x and closer. Fine fields now use wider
C2-continuous transitions, lower color and relief contrast, and a more
conservative projected-footprint fade. This blends fine detail with the approved
soft meadow rather than blurring the entire map or restoring blade stamps.
The broad fields, geometry, resources, resolution and AA remain unchanged.

- Verified interpolation monotonicity, endpoint normal continuity and analytic
  gradients against finite differences. Peak fine-field interpolation slope
  falls from 1.875 to 1.625 without extra noise samples or texture reads.
- Debug built without warnings/errors. The first graphical attempt failed a
  founder-HUD layout-settling assertion; an unchanged retry passed all 16 views,
  picking, shared maps, placement rejection, traversal and lifecycle checks.
- Matched 0.75x grass fine-edge RMS: fuzzy 0.0005678, sharp 0.0016608, blend
  0.0012142. At 2x: fuzzy 0.0004065, sharp 0.0011911, blend 0.0010350.
  Both retain detail while softening the sharp version; the matched distant
  patch remains pixel-identical. Inspected 0.75x/1x/2x graphical captures.
- Latest random: frame p90 24.1 / 60 ms passes. Cold 1,497.2 / 1,500 ms passes
  with only 2.8 ms headroom; minimap 265.8 / 250 ms fails by 15.8 ms.
- Latest SF: frame p90 41.7 / 60 ms passes. Cold 3,170.9 / 1,500 ms fails by
  1,670.9 ms; minimap 449.1 / 250 ms fails by 199.1 ms. The latter is worse than
  the preceding 365.7 ms run; its logged ground-worker times also rose from
  227.3/218.5 to 281.4/299.6 ms at the two slow destinations. No terrain-worker
  code changed in this material revision, but the measured increase is retained
  rather than reported as a performance improvement.
- Both aggregate performance commands still fail. Selection, buffered panning,
  picking and road previews pass. Original budgets remain unchanged.

### Organic grass clumps and lighting

Near grass now uses gently elongated 0.26/0.38 m clumps bent by a smooth,
world-anchored 0.9 m field. These remain connected soft variations, not separate
dots, thin strokes or blade stamps. The same field drives restrained roughness
variation and 3.2 mm normal-map relief; its analytic gradient includes the full
warp Jacobian. The small fine field and approved distant meadow remain intact.
This adds one nearby noise sample, but no geometry, textures, animation or
changes to non-grass materials, resolution or AA.

- Debug build: zero warnings/errors. Native cave validation passed all 16
  rotation/zoom views and its picking, traversal, placement-preview, shared-map
  and lifecycle checks on the first attempt.
- Numerical finite-difference verification passed 2,000 world positions with
  maximum gradient error 5.43e-8.
- Matched grass fine-edge RMS is 0.0009816 at 0.75x and 0.0010004 at 2x.
  Both retain detail above the fuzzy baseline and remain below the sharp pass.
  The matched 2,400-pixel distant patch is pixel-identical. Inspected graphical
  captures at 0.25x, 0.75x, 1x and 2x.
- Random performance passes all original budgets: nodes 301 / 512, cold
  1,447.3 / 1,500 ms, frame p90 26.7 / 60 ms, minimap 232.7 / 250 ms,
  selection 3.2 ms, pan 2.5 ms, pick 2.3 ms and road preview 15.5 ms.
  Cold loading has only 52.7 ms headroom; minimap has 17.3 ms.
- SF frame p90 passes at 43.1 / 60 ms, with 447 nodes and passing
  selection/pan/picking/road-preview checks. Its aggregate performance check
  still fails: cold 3,032.1 / 1,500 ms and minimap 374.9 / 250 ms.
  These existing load/minimap failures remain open; budgets are unchanged.

### Grass transitions and contoured water edges

Grass/earth, sand and cave-clearing edges now use restrained world-space
irregular feathering. Gentle slope/height tint preserves flat lowland meadow.
The renderer now uses the existing shared `ShorelineLayout.Cell` land/water
partition instead of whole-cell blocks. Closing banks share natural-surface
edge splits and nonbridge pavement grades; coast edges introduced by clipping
are excluded from road-cut support requests. The existing padded shoreline
texture now supplies continuous density and hill grass eligibility, removing
the square outer dirt band without extra texture storage. Logical water,
buildability, bridge classification, road widths/grades and save data are unchanged.

- Debug build: zero warnings/errors. Focused shoreline partition, natural
  surface, road geometry and water-flow tests: 131 passed, none skipped.
- Native bank colors, closed terrain edges, river beaches and all three
  shore/road profiles passed. Inspected bank, beach, incline-road and cave
  captures. Native cave validation passed all 16 rotation/zoom views, picking,
  placement previews, founder traversal, shared maps and lifecycle checks.
- Updated obsolete flat-terrace/beach expectations to the authoritative natural
  surface, and shoreline checks to the actual emitted contour and dry faces.
  Coast checks run together before unrelated whole-screen incline scans.
- Flat grass remains pixel-identical in matched 2,400-pixel 0.25x and
  8,400-pixel 0.75x patches; the approved meadow and close detail are retained.
- The full captured perspective suite still fails on a tiny road-edge background
  gap at heading 1, pixel 341,45 in natural incline fixture 3. An original
  `BlockyCell` control reproduces the identical failure, so this is not caused
  by rounded shores. The no-capture suite passes the coast checks but later
  fails its generic Hill picking assertion, which still projects the old flat
  `TerrainSprite.Elevation` rather than the rendered natural surface. It is
  not reported as a full-suite pass. One earlier attempt also hit a Godot
  `StringName` finalizer-thread crash; subsequent native runs completed without
  that crash. These wider validation issues remain open.
- Random: frame p90 30.6 / 60 ms passes; selection 3.6, pan 4.4,
  picking 2.4 and road preview 16.1 ms pass, with 301 / 512 nodes.
  Cold 1,501.5 / 1,500 ms fails by 1.5 ms; minimap 272.0 / 250 ms fails by
  22.0 ms. Both are near-limit findings, not rounded-up passes.
- Populated SF: frame p90 44.7 / 60 ms passes; selection 3.4, pan 7.5,
  picking 7.7 and road preview 50.6 ms pass, with 448 / 512 nodes.
  Cold 3,151.3 / 1,500 ms and minimap 463.5 / 250 ms fail by 1,651.3 and
  213.5 ms. These are worse than the preceding 3,032.1 / 374.9 ms observations;
  no controlled performance comparison isolates the shoreline cost from
  run-to-run variation. Both aggregate performance commands fail; budgets
  remain unchanged.

### Granular muddy shoreline revision (current)

The cracked/clod earth texture made the shore look outlined and painted.
Shore tops and their opaque closing faces now share original, mipmapped
granular-mud artwork. Wet soil darkens and smooths through coordinated color,
roughness, specular and normal changes. Narrow multiscale grass encroachment
replaces the uniform color fade; an overly scalloped intermediate mask was
rejected after image review. Sandy coasts also use uncracked grain rather than
recolored clods. No vertices, contours, collision/picking faces, road grades,
bridge classifications, UI or saved data changed.

- Debug build passed without warnings/errors. Native checks passed shared
  mud-map binding on shore tops and opaque closing faces, 36 bank color
  samples across four rotations, closed terrain edges, river beaches and all
  three shore/road profiles. Inspected normal, 0.25x, 0.75x and 2x bank images
  and the beach/riverbank/road-join captures. No shader failures or fallback.
- Native cave validation passed all 16 views, picking, placement previews,
  founder traversal, shared materials and lifecycle checks.
- Full captured perspective smoke still stops at the previously reproduced
  incline-3 road gap: heading 1, pixel 341,45. This is not a full-suite pass;
  that failure is unchanged from the original-block-shore control.
- The four partial conifer source files were preserved and frozen. Both
  before/after performance runs include that same checkpoint; they do not
  complete or validate the separate conifer task.
- Random before -> after: cold 1,667.5 -> 1,616.4 ms against 1,500 ms;
  minimap 244.7 -> 280.6 ms against 250 ms; frame p90 27.7 -> 26.4 ms against
  60 ms. Current cold/minimap failures are 116.4/30.6 ms over their limits.
  Selection 3.9, pan 2.7, picking 2.5 and road preview 14.9 ms pass;
  nodes remain 305 / 512.
- Populated SF before -> after: cold 3,288.2 -> 3,246.2 ms against 1,500 ms;
  minimap 426.7 -> 450.2 ms against 250 ms; frame p90 46.3 -> 52.4 ms against
  60 ms. Frame time passes with 7.6 ms headroom, but rose by 6.1 ms in the
  measured run. Cold/minimap still fail substantially, by 1,746.2/200.2 ms.
  Selection 4.8, pan 15.4, picking 6.3 and road preview 51.4 ms pass;
  nodes remain 476 / 512.
- Both aggregate performance commands fail; no budgets were weakened and no
  repeated optimization runs were used to select a favorable result.

### Road shoulder stitching follow-up

The previously recorded incline-3 magenta gap was an actual support-mesh
T-junction, not shoreline material or contour geometry. Natural-facet clipping
rounded shared edge nodes by several float ULPs; exact collinearity left one
facet interpolating past a nonlinear-height node. Stitching now reconciles
within the existing four-ULP support-query precision and retains shared vertices.

- An independent inclined-road regression reproduces a discontinuity without
  the correction and passes with it. The combined terrain/road/shore/flow
  selector passes 133 cases.
- Graphical scans pass all six inclines at four headings and both bridge
  approaches at four headings. Both formerly broken views were inspected.
  Background scans and geometry thresholds are unchanged.
- Generic hill picking, selection-boundary height and zone-top checks now
  compare against emitted continuous terrain instead of flat logical hill
  elevations. The latest full graphical perspective smoke now passes.
- Conifer validation passes 13 focused tests, a clean Debug build and twelve
  native views with actual triangle picking, indexed vertex identity, materials
  and zero-instance-upload resource remounts. Final opt-in LOD/performance
  measurements remain part of integrated validation.

### Twenty-percent road grade and bridge integration

New road construction uses a maximum 20% centerline grade from the proposed
rendered path. `CityGame.PlanRoad` samples `RoadMeshLayout` at 0.25-world-unit
intervals; previews, quotes, commits and road templates share the same validation.
Over-grade strokes are rejected atomically without spending or partial placement.
Existing saved roads remain unchanged. Bridge deck samples stay pinned during
smoothing, and the river-crossing fixture now provides gentle approaches instead
of trying to lay a new road over the adjacent steep hillside.

- The road, session-preview, terrain-support, water-flow and ripple selector
  passed 136 tests; one retired legacy road test remains skipped. Debug build
  passed with zero warnings/errors.
- The broader focused Core selector then passed 787 tests across roads/terrain,
  hero, cave/scouting, garrison, combat and water flow; 26 legacy raster tests
  remain explicitly skipped. The long matched-natural-terrain combat case was
  excluded from this combined run and retains its separate prior per-seed results.
- The complete graphical `--perspective-smoke-test` passed, including visible
  20% grade rejection and feedback, six natural inclines, both bridge approaches,
  an angled river crossing, four-heading minimap rotation, downstream ripples at
  both playable zooms, road/shore geometry, picking, and footpath checks.
- Captures of the river bridge and both flow zooms were inspected. The ripple
  color classifier now accepts the rendered teal water palette; the moving-track
  check requires up to three visible samples (all visible samples when fewer)
  and retains its majority/downstream and pixel-motion requirements.
- This closes the perspective-render smoke, not the remaining combined
  hero/cave/scouting/garrison UI validation or final performance measurements.

## 5. Close out

- [x] Update directly related documentation with final results, clearly
  separating passes, failures, observations and near-limit performance findings.
- [x] Run `git diff --check`; clean only explicitly identified temporary files.
- [x] Update cleanup/task tracking so nothing falsely remains actively running.
- [x] Preserve any player game window. If appropriate under completion rules,
  launch the exact final Debug build and verify startup and process health.
- [x] Report the final outcome honestly. No commit unless requested.

Two Chicago population/rank failures were reproduced on untouched baseline
commit `839adfdf93adfd69816ed0b03fd8dbe9afdf93fc` and are pre-existing;
do not fix or weaken them as part of this cleanup.

## Already verified; do not redo the artwork

- Cave: irregular mound, grass/earth blending, downward **mouth ceiling edge**,
  craggy projecting/recessed front facets and shared render/pick/collision mesh.
  Latest focused cave suite: 44 passed. Native cave check: 12 views, six
  largest-body lanes, founder traversal, picking and lifecycle passed.
- Grass: shared world-space anti-tiling sampling for ground and cave turf.
  Native shader constructor error was fixed; captures and logs checked for
  fallback rendering and shader errors.
- Horizontal cliff/riverbank/cut-wall stripes and recessed grooves removed;
  heights and closed bank faces retained. Warning-free build and close-up
  in-game inspection passed.
- Combat: earlier strengthened owner-spread/retarget/manual-order suite
  passed 156/156. This does not establish that the later support-kernel
  matched-combat workload is healthy.
- Hero was absent only from the first manually generated attack fixture.
  The corrected fixture includes a living founder; first-person mode was
  confirmed in-game. This was not a general hero-mode regression.
