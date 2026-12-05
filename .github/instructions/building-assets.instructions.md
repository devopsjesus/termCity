---
description: "Approved building assets, physically coherent assemblies, retained collision and meaningful visual/performance review."
applyTo: "godot/PerspectiveCity.*House*.cs,godot/PerspectiveCity.*Housing*.cs,godot/PerspectiveCity.PackRoofs.cs,godot/PerspectiveCity.ReferenceArchitecture.cs,godot/PerspectiveCity.HeroCollision.cs,godot/*Housing*Smoke.cs,godot/*House*Smoke.cs,src/TermCity.Core/Buildings/BuildingType.cs,src/TermCity.Core/Rendering/StandardHouseLayout.cs,src/TermCity.Core/World/HeroCollisionWorld.cs"
---

# Building asset learnings

- Preserve the approved pack-native appearance: authored roofs, UVs and original
  albedo/normal/roughness maps. Do not mix in generated pixel roofs or a visibly
  homegrown material treatment. Necessary foundations/support adaptations should
  use the loaded pack materials; derive tint variants from untinted source
  materials so multipliers are applied only once.
  Compression savings are not FPS evidence; retain source images, full mip
  chains and native rendering quality.
- Keep household-scale rooms and human-sized doors. Enlarge plots rather than
  shrink approved houses or scale the entire world to fit a legacy footprint.
  Keep population/economic capacity separate from rendered size and reserved area.
- Use coherent load paths: masonry lower shells and timber uppers, grounded
  fireplace/flue assemblies, sensible window clearance and supported overhangs.
  Align wall planes and authored corners; stop stone quoins below continuous
  timber beams instead of letting stone interrupt them. Foundation extents must
  cover protruding corner bases, not just nominal wall planes.
  Removing a roof exhaust must not leave an unvented open hearth below it.
- Prefer shared material-grouped meshes/MultiMesh pools over a node-heavy
  imported scene per house. Keep staged construction and local-edit invalidation;
  final roof, overhang, door, support and impact geometry must remain authoritative
  for frontmost picking and immutable worker collision packets.
- Retain independently indexed collision for unchanged completed houses and
  compose immutable packets with terrain. Completing one home must not re-index
  every finished house. Include footprint, rotation, type, yard and the relevant
  map/terrain/geometry/roads/bounds context in invalidation, and verify movement,
  support, impacts and old-packet independence against rebuilt geometry.
- Reuse the existing verified local Standard-pack archive named in the
  [provenance](../../godot/Assets/quaternius/medieval-village-trial/PROVENANCE.txt); do not repeatedly
  download it or delete the user's archive after extracting a subset. Preserve
  source bytes, license and provenance; do not copy reference-game artwork.
- Review native contact sheets and full-resolution galleries before requiring
  repeated first-person inspection; do not leave a persistent artwork preview
  unless requested. Validate corners, materials and supports in actual captures,
  not merely successful compilation or metadata checks.
- Measure actual input-to-visible-destination draw. A modal-blocked minimap
  click is not a navigation sample; draining non-visible halo work is not visible
  readiness either. Preserve the existing budgets, assert destination geometry
  and paths are published, and distinguish failed checks from near-limit findings.

See the [developer guide](../../docs/DEVELOPMENT.md) for the normal housing workflow, measurements and
reproducible smoke commands.
