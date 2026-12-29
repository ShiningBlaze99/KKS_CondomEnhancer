# KKS_CondomEnhancer (Condom Enhancer)

A BepInEx plugin for **Koikatsu Sunshine** that makes condoms in H more lifelike:
used condoms stay in the scene, the condom comes off (filled) when pulling out after cumming inside,
condoms get colors, positions without a condom shot of their own still shoot one,
and semen leaves stains where it lands on the map.

## Features
- **Keep used condoms** — after cumming outside with a condom on, the used condom is no longer removed at the next action.
  While it is still on someone it sticks to that body part during the insertion, then falls off and slides down the body,
  and stays where it lands. Changing position or location keeps it. Condoms that land on the same spot spread out instead of piling up.
- **Semen in the worn condom** — after cumming inside with a condom on, the tip of the worn condom fills with semen, a bit more each time.
- **Filled condom comes off** — after cumming inside with a condom on, the condom stays on when pulling out; turning the condom off
  (the game's condom / raw insert button) drops the filled condom from the tip. It can also come off when pulling out (setting).
- **Filled condom model** — the condom that comes off uses the game's unused filled model: see-through with the semen inside,
  soft while it moves, lying flat and curved once it rests on the floor.
- **Condom colors** — the condom on the penis and the condoms that come off or are shot have the same color (a condom keeps its color when it drops).
  By default every condom you put on gets a new random color. Condoms already lying around keep theirs.
- **Positions without a condom shot** — some positions (e.g. added by ksPlug's pose selector) shoot nothing when cumming outside with a condom on.
  In those positions the condom is shot like the game does.
- **Semen stains** — where the semen touches the map (floor, bed, walls, furniture), a stain stays. Stains follow the shape of the surface,
  and more semen on the same spot makes the stain bigger. They stay until the end of H or the *Clear Semen Stains* key.

## Requirements
- Koikatsu Sunshine with **BepInEx 5.4.21** or later (as included in HF Patch).
- One DLL for both `KoikatsuSunshine.exe` and `KoikatsuSunshine_VR.exe` (tested in official VR).

## Installation
1. Download `KKS_CondomEnhancer_vX.Y.Z.zip` from [Releases](../../releases).
2. Extract it into the game folder (the one with `BepInEx` in it). You should get
   `BepInEx/plugins/KKS_CondomEnhancer/KKS_CondomEnhancer.dll`.

## How to use
Everything works on its own once installed; there is nothing to click in H.

| You do | What happens |
|---|---|
| Put a condom on (condom button, or the girl puts one on after refusing raw) | The condom on the penis gets a new random color (or the color you set). Changing position keeps the color. |
| Cum outside with a condom on | The used condom is shot as usual, in the same color, and stays in the scene. |
| Cum inside with a condom on | The tip of the worn condom fills with semen (more each time). Pulling out keeps the condom on. |
| Turn the condom off (condom / raw insert button) after cumming inside | The filled condom drops from the tip. Put a new one on with the condom button. |
| Change position or location | Condoms stuck to a body fall off; condoms on the floor stay. |
| Cum where the semen reaches the floor, bed, walls... | Stains stay where it lands. |
| Press the *Clear Kept Condoms* key (set it in F1 first) | All kept condoms are removed. |
| Press the *Clear Semen Stains* key (set it in F1 first) | All stains are removed. |
| End H | All kept condoms and stains are removed. |

When there are more than *Max Kept Condoms* / *Max Stains*, the oldest one is removed.

## Settings
Press **F1** in the game → **Condom Enhancer**. Saved in `BepInEx/config/kks.condomenhancer.cfg` (shared by the desktop game and VR).

### 1. Condoms
| Setting | Default | Description |
|---|---|---|
| Keep Used Condoms | On | Used condoms stay in the scene instead of disappearing at the next action. |
| Max Kept Condoms | 30 | How many are kept at most (1–30). The oldest is removed first. |
| Filled Condom Comes Off | When Condom Turned Off | After cumming inside with a condom on: *When Condom Turned Off* — it stays on until you turn the condom off, then drops from the tip. *When Pulling Out* — it drops when the pull-out animation ends and the condom is turned off. *Never* — the plugin doesn't drop it. |
| Throw Filled Condom When Turned Off | On | Turning the condom off after cumming inside throws the filled condom the way you are looking (the game camera, or the headset in VR). |
| Throw Distance | 0.8 | How far it is thrown (0.2–2 m), shorter where something taller is in the way. |
| Filled Condom Model After Cumming Inside | On | The condom that comes off uses the see-through filled model. Off: the same model as the condoms shot when cumming outside. |
| Semen in Worn Condom | On | After cumming inside with a condom on, the tip of the worn condom fills with semen. |
| Semen in Worn Condom Size | 1 | Size of that semen (0.3–3). |
| Shoot Condom in Positions Without One | On | Positions with no condom shot of their own shoot one when cumming outside with a condom on. |

### 2. Colors
| Setting | Default | Description |
|---|---|---|
| Condom Color | White | Tint for all condoms (multiplies the game's colors; white = the game's look). Used when *Random Color Each Time* is off. |
| Random Color Each Time | On | Every condom you put on gets a new random color. |
| Random Color Strength | 1 | How colorful the random colors are (0 = white, 1 = full color). |
| Semen Color | White | Tint for the semen inside the filled and worn condoms and for the semen stains. |
| Semen Brightness | 2 | Makes the semen inside the filled and worn condoms brighter (0.5–3), so it shows through the condom. |

### 3. Semen Stains
| Setting | Default | Description |
|---|---|---|
| Semen Stains | On | Leave stains where the semen lands on the map. |
| Max Stains | 60 | How many stains are kept at most (1–200). The oldest is removed first. |
| Stain Size | 1 | Size of the stains (0.3–3). |
| Stain Brightness | 1 | Brightness of the stains (0.3–3, multiplies *Semen Color*). |
| Stain Look | Matte | *Matte*: plain white, no shine. *Glossy*: the see-through, shiny look of the semen in the filled condom. |
| Female Fluids Stain Too | Off | The female characters' fluids leave stains too. |

### 4. Shortcuts
| Setting | Default | Description |
|---|---|---|
| Clear All | None | Press to remove all kept condoms and all semen stains. |
| Clear Kept Condoms | None | Press to remove all kept condoms. |
| Clear Semen Stains | None | Press to remove all semen stains. |

### 5. Debug
| Setting | Default | Description |
|---|---|---|
| Verbose Log | Off | Writes every step (condom shot, kept, landed...) to `BepInEx/LogOutput.log`. Turn it on when reporting a bug. |

## Compatibility notes
- **ksPlug**: positions from the pose selector that have no condom data use the last loaded position's condom.
- Colors are applied to copies of the materials; the game's assets are not changed.
- Most maps have no colliders on their furniture, and their meshes can't be read. So when H starts (and at each new place), the plugin draws
  the map from above with a hidden camera and keeps the height of what is visible: stains land on the bed, desk or floor the semen falls on.
  This covers surfaces facing up; walls still need colliders. With *Verbose Log* on, the picture is saved as `BepInEx/CondomEnhancer_surfaces.png`.
  Kept condoms also come to rest on these visible surfaces.

## Building from source
Requires the .NET SDK. Put this repository folder inside the game folder and double-click `build.bat`
(builds and copies the DLL to `BepInEx/plugins/KKS_CondomEnhancer`).
Or: `dotnet build KKS_CondomEnhancer/KKS_CondomEnhancer.csproj -c Release -p:GameDir="D:\Games\Koikatsu Sunshine\\"`.

## How it works (for modders)
- `ObiCtrl.Clear` destroys every emitter's `shotCondom` at the next action: the plugin takes them out of the emitters first.
- Positions without condom data (`ObiFluidManager.LoadCondomInfo` with an empty file name) get the last loaded data; if the game still shoots nothing,
  the plugin instantiates the condom at the emitter tip.
- Pulling out after `isInsideFinishCondom`: once the `Pull` animation ends, a condom drops from the emitter tip and the condom is turned off.
- The filled condom is `p_gomu_tobi_a` from `h/common/01.unity3d`, the same bundle as the game's condom (`p_gomu_tobi`).
- The worn condom is the male's `S_GOMU` object (shown from `ChaFileStatus.visibleGomu`); its material is replaced by a tinted copy.
  Dropped and shot condoms are moved to the worn condom's layer so they are lit like the characters.
- Semen stains: every frame, each live Obi fluid particle of the male emitters (`ObiEmitterCtrl`, not urine) is ray cast from its last position
  against the map's colliders (the layers the shot condom collides with, without characters and rigidbodies); particles that die in mid-air
  continue on a ballistic path. A stain is a grid mesh laid onto the surface, using the filled condom's semen material (`c_m_gomunaka`)
  with a stain texture made in code.

## Bug reports
Please open an [issue](../../issues) with the steps to reproduce, and attach `BepInEx/LogOutput.log` (with *Verbose Log* on) and a screenshot if possible.

## Support
If you like this plugin, you can support me on [Patreon](https://www.patreon.com/ShiningBlaze).

## License
[MIT](LICENSE)
