# Quaternius wooden bow trial

These are unmodified source files from the user-provided **Medieval Weapons by
@Quaternius** archive, received November 15, 2026. The archive's accompanying
[License.txt](License.txt) dedicates the assets to CC0 1.0. No reference-game
artwork or private reference image is included.

Original archive entries:

- `Medieval Weapons Pack by @Quaternius/OBJ/Bow_Wooden2.obj`
- `Medieval Weapons Pack by @Quaternius/OBJ/Bow_Wooden2.mtl`
- `Medieval Weapons Pack by @Quaternius/License.txt`

SHA-256:

| File | Hash |
| --- | --- |
| Bow_Wooden2.obj | 7b67197c32ff776eaacb1757a6d4ab68cbe3381a44535e7cfceb548a3514b699 |
| Bow_Wooden2.mtl | 71151d9ec8e9d5159a72e70f63ddf4a4a9522ba94de0d35b95b984f25cb4464e |
| License.txt | d32abf5eb61a5d20c582525c2ee9d8d42d86401d6b3ea0a2d5283fcaecaa35b9 |

The imported bow is the approved default for existing heroes, with CURRENT
first-person framing. `--quaternius-bow-trial` remains an isolated inspection
mode, not the artwork enable switch. Projectile geometry, combat timing and
damage remain unchanged. Trial saves use
their own `quaternius-bow-trial` directory; loading a save into this trial is
rejected. Press F4 to possess the founder and 2 to equip the bow.

The inferred source grip center is `(0.008458667, 0, 0.000000667)`; the mesh does
not contain authored sockets. String attachments are
`(1.042723, +/-2.548703, 0.000910)`, not the outermost limb tips. Uniform scale
`1.25 / 5.436604` and a -90-degree Y rotation give a 1.25-world-unit bow.
The original materials, normals and UVs are retained. The two original string
halves are separated and normalized once, cached for both presentations, then
posed between their fixed attachments and the moving nock without per-frame
geometry uploads. Mesh compression is disabled in the OBJ import settings:
quantization otherwise moves the original zero-height string midpoint across
the split plane. The held trial arrow is scaled 1.4x to keep its point ahead of
the grip at full draw; launched projectiles retain their established geometry.
The body bow pitches around the chest, including its translation, to retain
fixed shoulder-to-grip reach. The native smoke verifies committed full draw at
pitch -1.45, 0 and +1.45, as well as string endpoints, hand anchors and bone lengths.

After an explicit shared build/import/native grant:

```sh
godot --headless --editor --audio-driver Dummy --path godot --import --quit
dotnet build godot/TermCity.Godot.csproj -c Debug --no-restore
dotnet test tests/TermCity.Tests/TermCity.Tests.csproj --no-restore --filter FullyQualifiedName~QuaterniusBowOptionsTests
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --quaternius-bow-smoke-test --capture /tmp/quaternius-bow.png
godot --resolution 1440x900 --audio-driver Dummy --path godot -- --quaternius-bow-trial --hero-ranged-smoke-test --capture /tmp/quaternius-bow-ranged.png
```

Native review and the matched CURRENT/roomier comparison are complete; CURRENT
was selected for the default. Roomier remains a renderer-only diagnostic preset.
Hero-free saves remain hero-free.
