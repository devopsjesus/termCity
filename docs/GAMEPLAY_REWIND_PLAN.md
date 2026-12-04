# Gameplay rewind plan

Status: deferred design; no gameplay implementation or performance validation yet.

## Goal and agreed experience

Add a Nintendo-style ability to revisit recent gameplay and resume from an earlier
checkpoint. Implement state restoration, not reversed animation or video playback.

- A paused timeline targeting five minutes of active real play time.
- Checkpoints approximately every five seconds, with small thumbnails and
  in-game date/status. Selecting a checkpoint does not change the live world.
- Whole-simulation restoration, including economy, construction, combat, founder/
  scout and cave progress. View mode and camera are presentation concerns.
- Explicit confirmation before discarding the future; restoration leaves play paused.
- Session-only history, with a provisional 256 MiB budget. Display the actual
  retained window when size or capture constraints shorten it.
- A practical first version, not continuous rewind, a replay editor, persistent
  history, cloud functionality or a Nintendo integration.

This is a moderate cross-cutting feature. The difficult work is exact state
restoration and bounded background capture, not drawing the timeline.

## Existing foundations and limitations

- [GameSession](../src/TermCity.Core/Session/GameSession.cs) already captures
  whole-game JSON for successful action undo and replaces the current game through
  `ReplaceGame`.
- [SessionFeatures](../src/TermCity.Core/Session/SessionFeatures.cs) retains ten
  action snapshots; that history is action-based, not elapsed-time history.
- [CityGame snapshots](../src/TermCity.Core/Simulation/CityGame.Snapshots.cs)
  provide detached simulation snapshots and copy RNG, economic time, hero and
  settlement state.
- [GameMap snapshots](../src/TermCity.Core/World/GameMap.Snapshots.cs) copy map
  layers and retain some shared/cache references. Audit these for long-lived
  history isolation; short-lived worker safety is not proof of immutability.
- [GameRandom](../src/TermCity.Core/Util/GameRandom.cs) has restorable PRNG state.
- [SimulationUpdates](../src/TermCity.Core/Session/SimulationUpdates.cs) preserves
  individual update slices and rejects results belonging to replaced games.
- [AutosaveUpdates](../src/TermCity.Core/Session/AutosaveUpdates.cs) uses detached
  snapshots for asynchronous serialization, but disk writes can outlive a branch.
- [SettlementSave](../src/TermCity.Core/Simulation/SettlementSave.cs) normalizes
  loaded crowds. Normal save loading is not automatically an exact rewind.
- Godot has frame-completion and viewport capture patterns. GPU readback still
  needs measurement; making the final image small alone is insufficient.

This design was researched against a working checkout containing uncommitted
changes in these integration points. Recheck the implementation when resuming;
the plan branch deliberately does not include that unrelated work.

## History capture and memory

Introduce a UI-independent rolling-history component owned by `GameSession`,
with immutable entries, monotonic checkpoint IDs, branch ownership, active-play
timestamps and small summary metadata.

Capture an initial safe state and then approximately every five seconds of
accepted active play. Paused, unfocused and timeline-browsing time does not age
history. Count elapsed input/update seconds once, independently of 1x/2x/3x
simulation speed; asynchronous checkpoints are stamped at the processed boundary,
not the time encoding finishes. Do not generate catch-up bursts after stalls.
Paused edits remain covered by existing action undo.

Target approximately 61 periodic checkpoints spanning 300 seconds. Enforce both
the age limit and a provisional 256 MiB history allocation budget, accounting for
encoded state, thumbnail bytes/textures, metadata and bounded in-flight storage.
Reserve working space before capture and evict older entries first. Bound encoding
buffers and transient copies, not just the final compressed payload. This is a
rewind allocation budget, not a guarantee of total process RAM or immediate GC.

Expose available duration, bytes, capture costs and skipped captures. If a single
checkpoint cannot fit, report rewind unavailable for that state; do not silently
claim a five-minute history.

Use the existing detached snapshot machinery to obtain a consistent boundary;
encode compact self-contained checkpoints off-thread using existing compression
facilities. Reuse persistence field capture where correct, but provide an exact
history restore path avoiding normal-load migration/position normalization.
Audit coverage against runtime snapshots, including IDs, actor timers, cave state
and authoritative mutable references. Exclude reconstructible renderer/navigation
caches and GPU objects from retained state. Keep normal save behavior/format unchanged.

Do not retain dozens of cache-heavy `CityGame` snapshots. At most one history
capture/encode is in flight; on saturation defer or skip capture and expose the gap.
Coordinate with autosave to avoid overlapping expensive captures. Background
compression alone does not remove the existing whole-map snapshot-copy cost:
measure that cost first, and prefer minimal checkpoint extraction at a safe
simulation-worker boundary over full-world copying on the render thread.

Use safe published boundaries for responsive play and equivalent boundaries for
synchronous updates. Never capture an active wall transaction, change update
granularity, or race a worker's mutable game. No command journal, deltas or
deterministic resimulation engine in the first version.

If representative large cities exceed the budgets, visibly shorten retention or
reduce capture frequency. Smooth gameplay takes priority over exactly five minutes.

## Timeline and thumbnails

Add a Rewind entry to the existing game menu. Use a paused, keyboard/mouse
accessible timeline with relative age, in-game date, summary and thumbnail.
Display the actual oldest available checkpoint and distinguish five-second
checkpoint selection from frame-accurate rewind.

Opening freezes advancement, resolves pending accepted simulation work and
preserves the present. Browsing changes only selection/thumbnail. Cancel leaves
gameplay state untouched and restores the prior pause state. Confirm warns that
subsequent gameplay is discarded, restores the selected state and leaves it paused.

Capture a small world-panel thumbnail, provisionally 256x144, at a completed
render associated with the checkpoint. Tag requests/results with checkpoint and
branch identity; never attach a later world's image to an earlier state. Use a
bounded low-resolution capture path if full-viewport readback causes hitches;
shrinking afterward does not avoid the readback stall.

If the matching rendered frame is unavailable, show an explicit no-preview
placeholder rather than a misleading image. Headless history requires no GPU.
Do not rebuild historical worlds while scrubbing or write periodic screenshots
to disk. Release image resources on eviction, branch reset and disposal.

Reuse `TerminalFrame`: black background, two closed white borders four logical
pixels apart and the shared 12-pixel inset. Preserve colored headers and focus
states; verify 960- and 640-wide layouts.

## Restore and branch lifecycle

Build and validate the restored game before committing replacement. On failure,
keep the current world/history intact and show an actionable error.

On confirmation:

1. Stop accepting gameplay inputs; establish a new branch generation.
2. Resolve or invalidate old simulation, history-encoding and presentation work.
   Prevent old autosave writes from racing later saves; do not delete existing
   save files or imply disk saves have been rewound.
3. Replace the game through the established session lifecycle, rebuilding derived
   navigation, collision and rendering bindings as needed.
4. Clear abandoned-future checkpoints and action undo. Retain valid older
   checkpoints, mark the restored world unsaved and reset autosave bookkeeping.
5. Clear stale selections, placement tools, transient effects and queued hero
   inputs. Return to command view, retaining a valid current camera rather than
   unexpectedly restoring an old eye-level controller.
6. Publish the restored world while paused. Resume only by explicit player action.

New City, restart and loading another game start a new history. Successful rewind
does not erase its valid earlier past. Existing action undo creates a backward
branch: discard incompatible timed history and seed a fresh rewind baseline.

RNG state is restored, so identical future inputs should reproduce the same
simulation results; rewinding alone is not promised to reroll random events.
This version loses progress after the chosen checkpoint and has no redo-future button.

## Implementation sequence

1. **Establish exact checkpoints and baseline costs.**
   Audit runtime snapshot/save differences and long-lived reference isolation.
   Prototype compact capture/restore on normal, large/populated and active
   siege/scout fixtures. Measure retained/peak bytes and capture/restore costs.
   Fix only rewind-relevant coverage gaps. Read applicable repository instruction
   files before source changes.
2. **Implement bounded history and session lifecycle.**
   Add focused storage/capture code, active-play scheduling, branch ownership,
   bounded background encoding, transactional restore and reset rules. Integrate
   synchronous/responsive updates, action undo and autosave sequencing.
3. **Implement the framed timeline and checkpoint thumbnails.**
   Add the menu action, non-destructive selection, confirmation/cancel flows,
   pause/input handling, exact checkpoint/image pairing and resource cleanup.
4. **Validate correctness and native performance.**
   Add focused core tests and native timeline smoke coverage; run targeted tests,
   Debug build and graphical/performance checks against existing budgets.
5. **Document and report verified behavior.**
   Update README controls/limitations and developer capture/restore invariants.
   Report actual retained history, memory, capture/restore measurements,
   passed/failed checks and near-budget findings.

Dependencies: 2 follows 1; 3 follows 2; 4 follows 2 and 3; 5 follows 4.

## Verification and acceptance

- History rollover and exact displayed duration at age/byte limits; single
  oversized state; bounded in-flight backpressure; no aging while suspended.
- Same active-play retention at every speed and both update paths; pending
  batches stamped correctly; wall transactions never partially captured.
- Historical state remains unchanged after continued live play and further restores.
- Restore economic/map/construction state, PRNG, founder health/position, active
  attacks/projectiles, enemy/defender timers, cave exploration and actor IDs.
  Compare authoritative state beyond ordinary serialized-save equality.
- Run identical input/update slices from a checkpoint and compare resulting
  authoritative state to the original branch, including RNG.
- Test cancel without mutation, failed restore without losing the present,
  repeated backward branching, action undo and new/load/restart reset.
- Complete stale simulation, image, encode and presentation tasks after rewind;
  none may publish into the new branch. Exercise in-flight autosave ordering and
  save/reload after rewind.
- Native smoke checks verify pause/resume, keyboard/focus behavior, disabled/
  empty history, thumbnails, confirmation and narrow terminal-frame layouts.
- Inspect graphical captures and exercise rotation, zoom, picking, placement and
  scout re-entry after restoration. Browsing must not rebuild each historical city.
- Measure memory and capture/thumbnail stalls across the full retention window,
  not just average frame rates. Run perspective, camera and hero performance
  scenarios on large random and populated maps with history enabled.
- Preserve published budgets, including perspective frame p90 <60ms, minimap
  click-to-render <250ms and hero frame p95 <=33.3ms; report overruns honestly.
- Provisional new targets: history-attributable main-thread work p95 <=4ms,
  no individual periodic history stall >16.7ms, and confirm-to-interactive
  paused world <=1.5s on representative fixtures. Measure copying and readback
  separately; these targets are unverified until implemented.
- Use the smallest relevant xUnit selection, then the Debug Godot build and
  applicable native smoke/performance commands from the
  [developer guide](DEVELOPMENT.md). Planning requires no game build or launch.

## Deferred enhancements

Subsecond rewind, continuously reversed animation, live historical-world
scrubbing, event bookmarks, configurable longer windows, command-log/delta
compression, redo branches and history surviving application restarts.
