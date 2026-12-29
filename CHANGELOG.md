# Changelog

## 1.7.2 — 2026-12-23
- The filled condom is thrown from in front of the male's chest instead of from the penis, so it no longer gets stuck between the two characters.
- For half a second after the throw it passes through the characters, then collides again (it can still land on a body or the bed).

## 1.7.1 — 2026-12-23
- *Semen in Worn Condom*: the semen at the tip is hidden while inserted, and shows again after pulling out.

## 1.7.0 — 2026-12-23
- *Throw Filled Condom When Turned Off* (on by default) and *Throw Distance*: turning the condom off after cumming inside throws the filled condom
  the way you are looking (the game camera, or the headset in VR), in an arc, shortened before walls and tall furniture.
- Kept condoms come to rest on the visible bed or floor (the surface map) instead of slightly inside the bed, or in the air past its edge.
- The surface picture is saved only with *Verbose Log* on.

## 1.6.1 — 2026-12-12
- Semen stains land on the map's visible furniture (beds, sofas, desks), not only on the floor under it: the plugin maps the visible surfaces around the H point from above.
- *Stain Look* setting: *Matte* (new default, plain white) or *Glossy* (the shiny look used before, which could look pink and reflect light).
- *Clear All* shortcut: removes kept condoms and semen stains at once.
- Cumming outside after cumming inside with the same condom shoots only the filled condom (it used to shoot a flat one too).
- Semen stains now find the game's semen particles (they found none before), and cost less per frame.

## 1.5.0 — 2026-12-11
- **Semen in Worn Condom**: after cumming inside with a condom on, the tip of the worn condom fills with semen, a bit more each time.
- **Filled Condom Comes Off** (replaces *Remove Condom When Pulling Out After Cumming Inside*): by default the condom now stays on after pulling out,
  and drops from the tip when the condom is turned off with the game's button. *When Pulling Out* keeps the old behavior; the old setting Off becomes *Never*.

## 1.4.0 — 2026-12-08
- **Semen Stains**: where the semen lands on the map (floor, bed, walls, furniture) a stain stays, following the surface and growing with more semen.
  Settings: Semen Stains, Max Stains, Stain Size, Stain Brightness, Female Fluids Stain Too; *Clear Semen Stains* shortcut.
- Settings sections: *Shortcuts* is now 4 and *Debug* 5 (existing values are moved over).

## 1.3.0 — 2026-12-07
- First public release.
- New defaults: Max Kept Condoms 30, Remove Condom When Pulling Out After Cumming Inside on, Random Color Each Time on (strength 1), Semen Brightness 2.
- Removed the on-screen Clear button; use the *Clear Kept Condoms* shortcut.

## 1.2.x
- Condom colors: one color for the worn condom and the condoms that come off or are shot, optionally random every time a condom is put on; semen color and brightness.
- Condoms that land on the same spot spread out instead of piling up.
- Dropped and shot condoms are lit like the characters (they looked much darker than the worn one).
- The condom shot when cumming outside gets its color right away.

## 1.1.x
- Filled condom model (the game's unused `p_gomu_tobi_a`) for the condom that comes off after cumming inside: see-through with the semen inside, soft, lying flat and curved on the floor.
- Fixed: falling through the floor, rolling away, standing up, floating in the air, sticking to feet.

## 1.0.x
- First version: Keep Used Condoms, Remove Condom When Pulling Out After Cumming Inside, Shoot Condom in Positions Without One.
- Fixed: the condom stayed on the penis after pulling out (the male wasn't found when H started).
