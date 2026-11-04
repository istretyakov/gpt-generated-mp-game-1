# Appa vehicle presentation

Source: https://models.spriters-resource.com/wii/avatarthelastairbendertheburningearth/asset/310826/

Downloaded 2026-11-04. Uploaded by BigBellies; extracted from Avatar: The Last
Airbender - The Burning Earth (Wii). Includes Appa OBJ/MTL and both source
textures. Rights remain with their original owners; no commercial license
is supplied by the download.

`Tools/Build Prefabs/Appa Vehicle` creates `Resources/Vehicles/Appa.prefab`.
`Tools/Build Scene/All` includes this builder. The body and saddle keep their
separate textures using URP materials. Uniform scaling gives 4.5 m height,
8.81 m length and 3.58 m width (approximately twice the previous scale).
The estimate comes from Appa/character proportions in a reference illustration;
measurements, uncertainty and the formula are recorded in `SCALE.md`.
The prefab contains four presentation anchors for riders on Appa's back.
Rider and camera anchors are derived from the enlarged visual dimensions.

`PresentationRoot` prepares 64 reusable Appa views at initialization. All
transport entities use this view in loopback and UDP modes. Vehicle movement,
collision shape, HP, seat ownership, entry/exit rules and protocol are unchanged.
Rider anchors affect only displayed poses. No Animator, Collider or Rigidbody
is included; locomotion and rider animations are not part of this replacement.

Acceptance: CLI-021/022/023/024/041, MCP-030/031.
