# Appa visual scale reference

Reference inspected on 2026-11-04:
https://www.agoro.com/collections/avatar-the-last-airbender

Image: `Avatar_Website_Banner_1225x970_V2.jpg`, 1225 x 970 pixels.
Direct reference:
https://www.agoro.com/cdn/shop/files/Avatar_Website_Banner_1225x970_V2.jpg?crop=center&height=970&v=1748920094&width=1225

Approximate manually observed vertical image coordinates:
- Katara: head y=468, feet y=690, height approximately 222 px.
- Sokka: head y=461, feet y=698, height approximately 237 px.
- Appa: top of head y=170, front feet y=660, about 490 px without horns.
- Appa including horns: top y=85, feet y=660, about 575 px.

Including horns, the ratios are approximately 575/222 = 2.59 (Katara)
and 575/237 = 2.43 (Sokka). Use a rounded design target of 2.5 character
heights. This is an illustration with perspective and a seated Appa, not an
orthographic model sheet or a canonical physical measurement. The target
is an approximate visual match, not a claim about Appa's official size.

The current game presents all characters at 1.8 m. Therefore Appa's complete
mesh bounds target 1.8 * 2.5 = 4.5 m in height. Preserve the downloaded mesh's
aspect ratio: length becomes approximately 8.8 m (about twice the old 4.4 m),
and width approximately 3.6 m. The builder measures exact imported bounds.

Keep the feet's vertical origin fixed. Scale rider anchor X/Z positions with
the body; scale the saddle's height above the feet and then add the unchanged
character half-height. Camera anchors derive from the new mesh dimensions.

This is a presentation-only scale change. Vehicle simulation dimensions,
entry/exit locations, hitboxes, HP and protocol remain unchanged. Requirements:
CLI-021/023/024/030/041, MCP-030/031. Physics resizing is separate work.
