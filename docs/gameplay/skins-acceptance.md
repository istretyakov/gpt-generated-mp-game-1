# Character skin acceptance — 2026-11-04

Implemented SKIN-001..003, PROTO-001/003/050, CLI-021/023/024/041,
MCP-030/031. Protocol version is 6; client and server must both be updated.

## Verified

- Unity compiles without C# errors or new compiler warnings.
- Main menu visibly offers Аанг / Сокка / Катара. Choice is saved and passed to
  both launch modes. Selecting Katara and invoking Play Local produced an active
  Katara view through loopback; the server advanced beyond 900 ticks.
- Three independent Unity `NetworkClientBootstrap` instances connected to a
  Go server on local UDP 17777 with skins 0, 1 and 2. Every client reported
  `0,1,2` in its per-slot registry and activated Aang/Sokka/Katara respectively.
- Network emulation was enabled on the three clients (75 ms each direction,
  30 ms jitter, 3% loss). A fourth client joined as Katara. All four clients
  reported `0,1,2,2`. The temporary server was stopped after testing.
- EditMode: 63 passed, 1 failed out of 64. All five new appearance/handshake
  golden and network cases pass. The existing `Test020_ReconcileBadProfile`
  still fails its zero-hard-corrections assertion (15 observed); it also failed
  before this feature (16 observed). It does not reference presentation.
- PlayMode: 2 passed, 0 failed.
- Go: `go build`, `go vet`, `go test ./...` pass with local UDP enabled.
  The workspace's restricted execution environment blocks UDP test replies;
  the final run used the authorized local-network execution context.
- Shared Go/C# golden vectors cover the v6 connect request, response with
  Katara, and `PlayerAppearance`. Unknown skins are rejected before allocating
  a server slot. Client tests cover malformed/unreliable appearance messages,
  leave/reuse, independent skins, late join and packet loss.
- `server/gameserver.exe` rebuilt for v6. No package or simulation config changed.

## Presentation limits

All three models use fixed source poses. Walking, aiming and seated animation
are separate work; movement and seating transforms still follow simulation.
Sources and asset-rights notes are in [the character asset README](../../unity/Assets/Art/Characters/README.md).

## Subsequent Aang/Appa model replacement — 2026-11-04

- Replaced Aang with the OBJ from The Models Resource's The Burning Earth
  collection. Removed the previous FBX and texture; skin IDs are unchanged.
- Replaced vehicle cubes with pooled Appa prefabs and two textured materials.
  Added four presentation rider anchors; server-side seats and simulation
  parameters are unchanged. Builders were run twice to check reproducibility.
- Loopback scene rendered both replacements; interact intent seated the player
  in vehicle slot 0 and the view followed the rider anchor on Appa's back.
- Two actual Unity clients connected to the local Go server: one LAN, one with
  150 ms RTT / 30 ms jitter / 3% loss. Both rendered Appa with two mesh renderers,
  no Colliders, and the correct Aang skin; both advanced beyond 2900 local ticks.
- Unity compiled without C# errors/new compiler warnings; runtime error console
  was empty. Existing Sentis package shader warnings were present before edits.
- PlayMode: 2 passed, 0 failed. Go build/vet/test passed. Simulation/protocol
  sources were unchanged, so EditMode was not rerun for this visual replacement.
- Temporary server stopped; editor returned to Boot outside Play Mode.

## Reference-based Appa enlargement — 2026-11-04

- Used Agoro's 1225x970 group illustration with Sokka and Katara next to Appa.
  Manually estimated horn-to-feet Appa height at 575 px versus 237/222 px for
  the characters. Ratios 2.43/2.59 give a rounded target of 2.5 character
  heights. This is a visual estimate, subject to perspective and pose.
- The builder now targets 4.5 m height relative to the game's 1.8 m characters.
  Measured prefab bounds: width 3.58 m, height 4.50 m, length 8.81 m. Rider
  ground-relative offsets scale with the body; character height stays unchanged.
  Camera position/target markers scale the vehicle camera to fit the model.
- Builder rerun twice; Unity compiled without new C# warnings/errors.
  Runtime loopback seating and chase camera verified beyond 1100 ticks.
- LAN and emulated-network clients both rendered the 4.5 m Appa successfully
  through the Go server. Network profile: 150 ms RTT / 30 ms jitter / 3% loss.
- PlayMode: 2 passed, 0 failed. Go build/vet/test passed. No simulation or
  protocol changes; physical vehicle dimensions/entry positions remain as before.
- References, measurements and derivation: [the Appa scale reference](../../unity/Assets/Art/Vehicles/Appa/SCALE.md).

## Aang skeleton and authored animations — 2026-11-04

- Added a 17-bone Generic rig and two-bone skin weights to all five Aang
  meshes, preserving the source OBJ and textures. Generated eight basic
  clips: Idle, Walk, Run, Sprint, Jump, Fall, Seated, Dead. These are new
  authored animations; no original game animations were available.
- Each pooled view has its own Animator, selected by movement state/velocity.
  Root motion is disabled; no simulation/protocol/server behavior changed.
  Switching away from Aang and back resets to the current presented state.
- Builder repeated twice: eight states/clips and ten controller sub-assets
  each time, with existing mesh/clip/controller GUIDs preserved.
- Inspected baked skinned mesh renders for idle, running, jumping and seating.
  PlayMode: 4 passed, 0 failed, including two new animation integration tests.
  All eight states transition correctly, the actual mesh deforms, and the
  player root position remains unchanged.
- Live loopback advanced beyond 1150 ticks with the Sprint animation. Two
  actual UDP clients reached ticks 2087/2090 through the Go server. Both saw
  player 0 running and player 1 sprinting independently. Second client used
  150 ms RTT / 30 ms jitter / 3% loss.
- Go build/vet/test passed. No new C# compiler or animation warnings/errors;
  the editor's existing Account API connectivity warning remains. No new
  simulation/protocol logic, so EditMode was not rerun for this change.
- Temporary server stopped and editor exited Play Mode. Acceptance references:
  CLI-021/023/024/041 and MCP-030/031/041.
