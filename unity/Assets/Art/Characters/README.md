# Character skins

Skin IDs and network behavior are specified in [the protocol specification](../../../../docs/architecture/protocol.md#8-внешность-игроков-v6).
Build all prefabs with `Tools/Build Prefabs/All Character Skins`.

- Aang: https://models.spriters-resource.com/wii/avatarthelastairbendertheburningearth/asset/310825/
  Uploaded by BigBellies. Imported OBJ, MTL and texture. Replaces the previous
  GitHub/Mixamo source, which was removed. See `Aang/README.md`.
- Sokka: https://models.spriters-resource.com/wii/avatarthelastairbendertheburningearth/asset/311087/
  Uploaded by BigBellies. Imported only Sokka OBJ, its MTL and character texture;
  separate weapons are omitted.
- Katara: https://models.spriters-resource.com/wii/avatarthelastairbendertheburningearth/asset/310751/
  Uploaded by BigBellies. Imported OBJ, MTL and texture.

Downloaded 2026-11-04. Aang, Sokka and Katara are extracted character assets from
Avatar: The Last Airbender - The Burning Earth (Wii). Character/game rights
remain with their owners; these downloads do not supply a commercial license.
No downloaded code, packages, or gameplay components are included.

The presentation builder assigns URP materials, normalizes height and foot
placement and removes physics components. Sokka and Katara retain their fixed
source poses. Aang has a locally authored skeleton, skin weights and eight
basic animation clips; see `Aang/README.md`. The source downloads contain no rigs.
