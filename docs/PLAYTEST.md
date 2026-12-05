# City Grew! progression playtest report

## Random-map caves and scouting

- Fresh normal random cities generate cave sites before the bailey is chosen.
  Small maps aim near one site, medium near two or three, and large near four
  or more; terrain suitability and dry reachability determine actual activity,
  not a hard active-cave quota. Founding must leave 28 cells between the bailey
  and the cave's full reserved outcrop.
- Scouts are ordinary goblins in a scouting role, moving at 1.5 times normal
  goblin speed. They must physically emerge from the hollow cave, explore dry
  routes, and acquire visible fortification or building surfaces within 40 map
  cells through real line of sight, respecting terrain, caves, rocks and trees.
  They then physically follow a dry route back to their own cave. Killing a
  scout before arrival prevents its report; a replacement waits 45 simulation
  seconds. Obstructed scouts wait rather than reporting or teleporting.
- Knowledge is permanent per cave only after a live scout returns. Preparation
  lasts 15 simulation seconds. The first raid additionally requires the existing
  permanent 100-soul milestone. Reported caves share the existing finite global
  wave budget and population bands; cave count never multiplies that budget.
  New scouting-mode raids may include Orcs and armored goblins from that first
  reported 100-soul raid. Legacy waves retain the 250-soul Orc gate.
  Seeing the settlement across water can establish a report without making a
  raid route possible. Before committing a queue, consider other reported,
  prepared caves with viable routes; a committed queue retains its own origin.
- Fresh normal maps do not generate roads. Manually built roads and their speed
  bonuses remain available. Missing configuration fields retain generated roads,
  legacy cave behavior, and diagnostic/geographic fixture defaults; loading
  never deletes roads or houses.
- Run the focused `CaveScoutingTests` and existing `SettlementCaveTests` after
  obtaining the shared validation slot. The `CavePlaytest` category evaluates
  small/medium/large random maps at seeds 1, 7 and 42, reporting seeded,
  dry-reachable and isolated cave counts plus actual simulation-clock discovery
  and report times at a 600-second observation checkpoint, not a gameplay
  deadline. Keep missing discoveries/reports visible as measurements; a known
  physical route or geometric lower bound does not include unaware exploration
  and cannot establish a report deadline. An observation run passing its
  physical invariants is not proof every cave has discovered or reported.
  `MediumSeedOneExtendedScoutingObservation` separately records later discovery,
  physical return, coverage and planning waits, stopping after the reachable
  caves report or a bounded 2,400-second observation. Neither observation limit
  changes game rules. Planner-latency optimization is a separate task.
  The controlled-route cases retain strict checks for scout
  speed, death/replacement, return-before-report, preparation, raid counts,
  routes exceeding 64 steps, pause, snapshots, undo and save/load.
- Check native cave geometry, shots, picking and placement separately after the
  art integration is ready. Headless logic checks do not establish artwork or
  large-map frame/interaction performance.

## Residence construction checklist

- Inspect cottage, timber, stone, courtyard and dense residences at hero eye
  height, then from four RTS angles. Check deep openings, shutters, supported
  eaves, broad material patches, roof joins and readable doors.
- Allow normal growth to commission a site: foundation, frame, walls, rafters,
  covering and finishing must appear before move-in. No whole completed home
  should scale/fade up from the ground.
- Check nearby civilians carrying timber and working with tools. Pause and speed
  changes must affect their motion and progress together; leave the area and
  return without replaying earlier stages. Large bursts must respect the visible
  eight-worker limit without freezing offscreen construction.
- Save/load during every stage. Pending homes must not contribute completed
  capacity, residential tax, utility demand or population. Check ordinary zoned
  growth as well as an unzoned bailey and a settlement below the first siege gate.
- Stand inside a worksite before a new solid stage. Inspect the blocked notice,
  move clear, and check construction resumes without trapping/launching the hero.
  Roofs and overhangs should pick their owning site/building, not a nearby object.
- Demolish/dezone a pending site; reservations and workers must disappear and the
  old site must not complete later. Existing loaded homes should stay complete.
- Run `--residence-smoke-test --capture /tmp/residences.png`, plus the existing
  graphical hero and perspective performance diagnostics. Measure actual large-map
  minimap response and a populated city, not only local panning. Inspect Building
  Status at a narrow window width.

## Founder prototype checklist

This is separate from the historical progression runs below. Start
`--hero-playground`, then also check a newly founded `--hero-prototype` city.

- F2 selects the founder; right-click orders move through reachable dry ground.
  Occupied/unreachable destinations explain the failure. Elevated positions
  without a ground route require direct possession.
- F4 prepares the nearby scene, then enables first-person controls. Check
  movement, sprint, jump, roll, sword, directional shield and stamina exhaustion.
  Confirm rolls do not prevent an otherwise valid incoming hit.
- Switch with 1/2/3 and both mouse-wheel directions. Hold/release the bow, try a
  short uncharged click, cancel a draw by switching, and pause/load while drawing.
  No stale release or load may fire an arrow. Finish committed sword swings.
- Check the edge HUD: exact health/stamina bars, contextual fire-bolt mana,
  numeric values, draw readiness, cooldown remaining and insufficient mana.
  Pause/load values must remain correct; RTS uses a compact summary. Test narrow
  windows, resized sidebars and scaled fonts for nonoverlapping readable groups.
  Critical ladder, preparation, blocked geometry and recovery status must remain
  visible without flashing or intercepting controls.
- Aim arrows and fire bolts above/below the hero. Check nearest-target hits,
  thin walls, roofs, bridges and friendly defenders blocking without damage.
  Fire bolt costs 25 mana, has a 0.65-second cooldown, regenerates mana and never
  causes blast damage or persistent fires. Check low mana and sustained firing.
- Jump up the practice steps and onto a physically reachable cottage roof.
  Check low ceilings, wall/bridge collision, landing, falls and water.
- Walk toward a real ladder and verify automatic attachment, W/S climbing,
  top/bottom landings and Space jump-off without immediate reattachment.
  At the top, hold W toward the opening: the hero should approach without
  overshooting/backtracking, mount and descend with the same held input.
  Release to stop; a fresh W climbs up and S climbs down. Check blocked lanes,
  side ladders, pause/load and command-mode switches without stale input reversal.
  Attack one-handed while attached: movement pauses during the swing and the
  shield stays stowed. Save/load mid-climb and check the same support/progress.
  Bow use must be refused; a one-handed fire bolt must cast and briefly pause climbing.
- Lead an orc or goblin up and down compatible ladders. Check occupied landings,
  multiple pursuers, removed supports and oversized trolls choosing another
  route. Jump during each orc swing: target awareness must persist, while real
  weapon/body clearance determines misses and hits.
- Fight the orc face to face, return to command view during an action, and
  verify the same enemy, damage and founder position remain. No reset exploit.
- While stationary and moving, reverse horizontal mouse look slowly and quickly
  with the shield raised/lowered. The shield should remain stable relative to
  immediate look, including after pause/load and bow/spell switches. The
  non-climbing sword and its visible arm should also remain steady and connected.
  Shield/sword pictures may briefly lead the committed block cone/damage sweep;
  damage, world sword rendering and ladder grips remain authoritative/world-anchored.
- Inspect the green-cloth founder from all four RTS angles and close zoom; the
  head, hood, boots and shield must remain clickable. Check leather gloves and
  cuffs while drawing/firing, holding the shield, swinging and climbing. Sword
  tips/grips, fixed arm lengths and rung contact must not drift with the new art.
  Fire-bolt trails should stay short and coarse, without a new light/shadow pass.
- Pause, change application focus, save midair/mid-attack, and load. Confirm
  mouse release, no held-input replay, restored command speed and one founder.
- Become incapacitated, wait for safe recovery, and obstruct the rally point.
  Recovery must wait rather than overlap a building/enemy or charge gold.
- Restore the RTS view and check rotation, zoom, minimap jumps, picking and
  construction previews. Repeat at a narrow window width.
- Look across all sky directions and walk sideways: nearby dimensional clouds
  should shift more than the smaller, hazier distant groups. No cloud should
  spin with camera yaw, wrap visibly at screen edges or change scene lighting.
  Returning to RTS hides the cloud geometry.
- Measure `--hero-performance-test` in populated combat and existing perspective
  large-map diagnostics. Distinguish frame rates from actual action latency;
  record failures and preparation costs without weakening thresholds.
- Run `--hero-ladder-smoke-test` for real input-driven climbing, climbing-sword
  pause, frontend save/rebind, pursuing orc rigs and physical roof traversal.
  Diagnostic files use isolated smoke save slots, not the playground's user save.
- Run `--hero-ranged-smoke-test` for actual input switching, bow/fire contacts and
  frontend resource saves. Add `--hero-ranged-loadouts` to a hero performance run
  to measure all three weapons in populated combat at unchanged quality/budgets.

## Method and measured play time

Played the actual default **Full** simulation through paid player actions on small (160x96),
medium (320x192) and large (640x384) generated maps, using seeds **42** and **137**.
After diagnostic replays and refinements, ran all six combinations twice: **12 completed
playthroughs in the comparison batches**, each reaching the final **10,000-person Great City**
milestone, in addition to a successful small-map diagnostic replay.

These were **automated, accelerated gameplay runs**, not real-time manual desktop sessions.
`AdvanceWeek` executes the same growth, ageing, jobs, services, harvest, tribute, disasters and
treasury rules as normal gameplay. Only the waiting between weeks is skipped. No starting-money
override, free buildings, population injection, terrain clearing, loans or disabled disasters
were used in these playthroughs. Targeted unit tests separately inject population to test exact gates.

The two successful six-city batches simulated **8,552 game weeks**, equivalent to **199.55 minutes
at fast speed** (1.4 seconds/week). Their measured simulation/policy execution time totalled
**73.36 seconds**; test-runner overhead is additional. The final batch took 36.08 seconds inside
the gameplay cases. Individual game-time equivalents below exclude placement decisions,
milestone dialogs, other pauses and menu navigation, so manual play will take longer.

Every run saved and loaded at week 100 and continued to the final milestone. The six completed
cities were also saved to the session artifacts and successfully loaded by the Godot frontend
with `--load ... --dump-map`, confirming the correct seed and map dimensions.

## Final-batch results

| Map | Seed | Weeks to final milestone | Fast-speed equivalent | Final population | Final gold | Lowest gold | Weekly net | Execution |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Small | 42 | 774 | 18.06 min | 10,008 | 813,177g | 8,468g | +23,393g | 4.47 s |
| Small | 137 | 601 | 14.02 min | 10,066 | 469,746g | 8,391g | +24,327g | 2.53 s |
| Medium | 42 | 896 | 20.91 min | 10,008 | 295,951g | 7,991g | +18,152g | 10.67 s |
| Medium | 137 | 582 | 13.58 min | 10,032 | 410,380g | 8,484g | +23,466g | 3.37 s |
| Large | 42 | 604 | 14.09 min | 10,039 | 235,250g | 8,846g | +23,337g | 6.25 s |
| Large | 137 | 819 | 19.11 min | 10,017 | 235,174g | 8,557g | +15,380g | 8.79 s |

All six ended solvent, debt-free, with a positive weekly surplus and every default player-building
city-size gate open. Final happiness ranged from **48.8 to 62.3**: the game still requires care,
and a completed milestone does not imply a perfectly happy city. Weekly net does not include
variable grain purchases, tribute or losses from disasters.

### Milestone timing, in game weeks

| Map / seed | 100 | 500 | 1,000 | 2,500 | 5,000 | 10,000 |
|---|---:|---:|---:|---:|---:|---:|
| Small / 42 | 14 | 239 | 390 | 544 | 664 | 774 |
| Small / 137 | 13 | 183 | 300 | 418 | 502 | 601 |
| Medium / 42 | 14 | 182 | 394 | 600 | 736 | 896 |
| Medium / 137 | 13 | 149 | 251 | 394 | 495 | 582 |
| Large / 42 | 14 | 184 | 279 | 401 | 501 | 604 |
| Large / 137 | 13 | 232 | 331 | 460 | 631 | 819 |

A peak can be reached during the final day's arrivals and then dip below the threshold during
weekly deaths. That still earns the achievement; the final implementation records it before mortality.

## Refinements from replaying

1. **Starter supplies were unaffordable together.** A Woodlot cost 45,000g and a Town Well
   12,000g against a 50,000g treasury. Changed them to **8,000g / 40g weekly upkeep** and
   **4,000g / 20g weekly upkeep**, retaining their 300 fuel and 260 water capacities.
   The starting treasury remains **50,000g**. Supplies now leave 38,000g before roads.
   No additional starter building type was needed.
2. **The guide resumed too early.** Reordered startup around road access, homes, then both
   supplies **before resuming**. The live sidebar detects absent or disconnected supplies
   and shortages instead of assuming zoning alone is enough.
3. **Pre-existing highways drained the new settlement.** King's Roads formerly charged
   4g per cell each week, making startup depend on map-wide highway length. They are now
   **maintained by the crown with zero city upkeep**, including player-built King's Roads.
   Construction costs remain unchanged; tracks and cobbles still charge 1g/2g per cell weekly.
4. **A destroyed starter utility could trigger a death spiral.** One early replay lost its
   Woodlot and went bankrupt at week 53. The guide now preserves a replacement reserve and
   explicitly prioritizes rebuilding supplies. The replay strategy spends that reserve on
   emergency replacement rather than treating it as untouchable.
5. **Mixed workshops and homes caused a smoke-driven stall.** Separated industry from housing
   in subsequent play. Coaching and startup instructions now explain this rather than
   encouraging indiscriminate zoning. Smoke, unemployment and disaster rules remain active.
6. **Buying cheap services repeatedly prevented saving for the important ones.** Several
   diagnostic runs stagnated in the hundreds of residents, even with spare cash. The guide
   now prioritizes the largest happiness complaint, advises saving for it and suggests
   **75% local-service funding** (about 84% effectiveness). Basic care prices/upkeep were
   otherwise left unchanged.
7. **Density eligibility came too late relative to progression.** Level-2 eligibility moved
   from 1,500 to **500** and level-3 eligibility from 9,000 to **5,000**, matching announced
   milestones. Land value, road class, supplies and a suitable lord's seat are still required.
8. **An overfilled district could lack room for care or new utilities.** Later play extended
   short paid tracks into open land, retained service plots and reclaimed empty zoned lots.
   City-wide supplies can be placed along other connected roads; care must remain near homes.
   The guide explicitly explains both distinctions. Waiting for every unattractive empty
   home to fill is not a good expansion strategy.

The longest diagnostic replays ran for **4,000 weeks** each (93.33 fast-speed-equivalent minutes)
before being classified as stalled. These failed experiments are not counted in the 12 successful
playthroughs or the 199.55-minute successful-run total.

## Progression delivered

| Population | Milestone | Newly available |
|---|---|---|
| 100 | Hamlet | Tavern |
| 500 | Village | Stone Keep, Hospice, Parish Church; level-2 redevelopment eligibility |
| 1,000 | Market Town | Gaol, Infirmary, Monastery, Guildhall |
| 2,500 | Borough | Castle |
| 5,000 | City | Cathedral; level-3 redevelopment eligibility |
| 10,000 | Great City | Final achievement; all default city-size gates open |

Essential smaller services stay available from the start. Previously gated building population
requirements round up to the next milestone. Existing placed services are not removed or disabled.
Achievements are permanent across population decline and save/load. Turning off the F6 Start-tab advice
does not affect gates or announcements; F6 can enable it again, and F7 always lists progress.

## Verification and reproduction

- **640 non-playthrough tests passed**, including inclusive gates for every gated default building,
  atomic rejection, quotes/previews/menus, guide toggling, save/load, decline and final-day deaths.
- **All six end-to-end playthrough cases passed**, twice across the successful batches.
- The solution build passed. One existing nullable warning remains in Godot's smoke-test code.
- Godot 4.7.2 headless engine/input/UI integration returned `TERMCITY_GODOT_SMOKE_OK`.
- All six final save files loaded successfully through Godot at their respective dimensions.

```bash
dotnet build TermCity.slnx
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj \
  --filter 'Category=Playthrough' --logger 'console;verbosity=detailed'
```

Set `TERMCITY_PLAYTEST_OUTPUT` to an artifact directory to retain final cities:

```bash
TERMCITY_PLAYTEST_OUTPUT=/absolute/path/to/artifacts \
  dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --filter 'Category=Playthrough'
godot --path godot -- --load /absolute/path/to/artifacts/small-42.json
```

The replay policy is in [GuidedPlaythroughTests.cs](../tests/TermCity.Tests/GuidedPlaythroughTests.cs). It follows the documented
startup and expansion approach using normal player actions. It does not replace manual usability
testing or establish balance for every possible seed; this report covers the six specified combinations.
