# Aang character presentation

Source: https://models.spriters-resource.com/wii/avatarthelastairbendertheburningearth/asset/310825/

Downloaded `Aang.obj`, `Aang.mtl` and `tex1_256x256_m_691320a5623e7c99_14.png`
on 2026-11-04. Uploaded by BigBellies; extracted from Avatar: The Last Airbender
- The Burning Earth (Wii), matching the Sokka and Katara sources. The previous
FBX and texture have been removed. Rights remain with their original owners;
the download does not supply a commercial license.

Rebuild with `Tools/Build Prefabs/Aang Character`, or `Tools/Build Scene/All`.
The builder assigns a shared URP material and normalizes the source bind pose
to 1.8 m with feet 0.9 m below the simulation origin. `BuildAangRig` creates
a 17-bone generic skeleton and two-weight skinning for the five source meshes.
Authored landmarks and weight regions are specific to this OBJ, not a general
automatic rigger. Head, collar, cape, arms and legs use separate weight rules.
The original OBJ/texture remain unchanged.

`Rig/` contains generated meshes, an Animator controller and eight newly
authored clips: Idle, Walk, Run, Sprint, Jump, Fall, Seated and Dead. These are
new basic animations, not extracted animations from the original game.
Rebuilding updates assets in place and keeps their GUIDs. No external packages
or animation downloads are required. The generic rig is not a Humanoid Avatar;
finger animation, IK/foot locking and attack animations are not included.

`AangAnimationView` selects clips from the supplied movement state and vertical
velocity, crossfades for 0.14 s and adjusts locomotion playback to horizontal
speed. Clips animate bones only; Animator root motion is disabled. The seated
clip lowers the pelvis to the rider anchor. There is no Rigidbody or Collider.

`PresentationRoot.Initialize` prepares 64 reusable views. Both loopback and
UDP clients use the same presentation. Simulation, protocol, movement,
seating, and server hitboxes remain unchanged.

Acceptance references: CLI-021 (view only), CLI-023 (seat attachment),
CLI-024 (pooled views), CLI-041 (no root motion), MCP-030/MCP-031
(reproducible, idempotent prefab builder).
