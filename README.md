# KKS_CondomEnhancer (Condom Enhancer)

A BepInEx plugin for **Koikatsu Sunshine** that makes condoms in H more lifelike:
used condoms stay in the scene, the condom comes off (filled) when pulling out after cumming inside,
condoms get colors, and positions without a condom shot of their own still shoot one.

Formerly **KKS_CondomKeeper**.

## Features
- **Keep used condoms** — after cumming outside with a condom on, the used condom is no longer removed at the next action.
  While it is still on someone it sticks to that body part during the insertion, then falls off and slides down the body,
  and stays where it lands. Changing position or location keeps it. Condoms that land on the same spot spread out instead of piling up.
- **Condom comes off after cumming inside** — pulling out after cumming inside with a condom on drops the used condom from the tip
  and takes it off (the condom button, the game's condom flag and the condom on the penis are all turned off).
- **Filled condom model** — the condom that comes off uses the game's unused filled model: see-through with the semen inside,
  soft while it moves, lying flat and curved once it rests on the floor.
- **Condom colors** — the condom on the penis and the condoms that come off or are shot have the same color (a condom keeps its color when it drops).
  By default every condom you put on gets a new random color. Condoms already lying around keep theirs.
- **Positions without a condom shot** — some positions (e.g. added by ksPlug's pose selector) shoot nothing when cumming outside with a condom on.
  In those positions the condom is shot like the game does.

## Requirements
- Koikatsu Sunshine with **BepInEx 5.4.21** or later (as included in HF Patch).
- One DLL for both `KoikatsuSunshine.exe` and `KoikatsuSunshine_VR.exe`. **Official VR has not been tested yet.**

## Installation
1. Download `KKS_CondomEnhancer_vX.Y.Z.zip` from [Releases](../../releases).
2. Extract it into the game folder (the one with `BepInEx` in it). You should get
   `BepInEx/plugins/KKS_CondomEnhancer/KKS_CondomEnhancer.dll`.
3. If you had **KKS_CondomKeeper**, delete `BepInEx/plugins/KKS_CondomKeeper/`. Its settings are taken over automatically on the first start.
4. If you use **KKS_HSceneOptions**, turn off its condom settings (*Keep Used Condoms*, *Remove Condom When Pulling Out After Cumming Inside*,
   *Shoot Condom in Positions Without One*): this plugin replaces them. A warning is written to the log if they are still on.

## How to use
Everything works on its own once installed; there is nothing to click in H.

| You do | What happens |
|---|---|
| Put a condom on (condom button, or the girl puts one on after refusing raw) | The condom on the penis gets a new random color (or the color you set). Changing position keeps the color. |
| Cum outside with a condom on | The used condom is shot as usual, in the same color, and stays in the scene. |
| Cum inside with a condom on, then pull out | When the pull-out animation ends, the filled condom drops from the tip and the condom is taken off. Put a new one on with the condom button. |
| Change position or location | Condoms stuck to a body fall off; condoms on the floor stay. |
| Press the *Clear Kept Condoms* key (set it in F1 first) | All kept condoms are removed. |
| End H | All kept condoms are removed. |

When there are more than *Max Kept Condoms*, the oldest one is removed.

## Settings
Press **F1** in the game → **Condom Enhancer**. Saved in `BepInEx/config/kks.condomenhancer.cfg` (shared by the desktop game and VR).

### 1. Condoms
| Setting | Default | Description |
|---|---|---|
| Keep Used Condoms | On | Used condoms stay in the scene instead of disappearing at the next action. |
| Max Kept Condoms | 30 | How many are kept at most (1–30). The oldest is removed first. |
| Remove Condom When Pulling Out After Cumming Inside | On | Pulling out after cumming inside with a condom on drops the used condom and takes the condom off. |
| Filled Condom Model After Cumming Inside | On | The condom that comes off uses the see-through filled model. Off: the same model as the condoms shot when cumming outside. |
| Shoot Condom in Positions Without One | On | Positions with no condom shot of their own shoot one when cumming outside with a condom on. |

### 2. Colors
| Setting | Default | Description |
|---|---|---|
| Condom Color | White | Tint for all condoms (multiplies the game's colors; white = the game's look). Used when *Random Color Each Time* is off. |
| Random Color Each Time | On | Every condom you put on gets a new random color. |
| Random Color Strength | 1 | How colorful the random colors are (0 = white, 1 = full color). |
| Semen Color | White | Tint for the semen inside the filled condom. |
| Semen Brightness | 2 | Makes the semen inside the filled condom brighter (0.5–3), so it shows through the condom. |

### 3. Shortcuts
| Setting | Default | Description |
|---|---|---|
| Clear Kept Condoms | None | Press to remove all kept condoms. |

### 4. Debug
| Setting | Default | Description |
|---|---|---|
| Verbose Log | Off | Writes every step (condom shot, kept, landed...) to `BepInEx/LogOutput.log`. Turn it on when reporting a bug. |

## Compatibility notes
- **ksPlug**: positions from the pose selector that have no condom data use the last loaded position's condom.
- **KKS_HSceneOptions**: turn off its condom settings (see Installation).
- Colors are applied to copies of the materials; the game's assets are not changed.

## Building from source
Requires the .NET SDK. Put this repository folder inside the game folder and double-click `build.bat`
(builds and copies the DLL to `BepInEx/plugins/KKS_CondomEnhancer`, and deletes the old `BepInEx/plugins/KKS_CondomKeeper` folder if present).
Or: `dotnet build KKS_CondomEnhancer/KKS_CondomEnhancer.csproj -c Release -p:GameDir="D:\Games\Koikatsu Sunshine\\"`.

## How it works (for modders)
- `ObiCtrl.Clear` destroys every emitter's `shotCondom` at the next action: the plugin takes them out of the emitters first.
- Positions without condom data (`ObiFluidManager.LoadCondomInfo` with an empty file name) get the last loaded data; if the game still shoots nothing,
  the plugin instantiates the condom at the emitter tip.
- Pulling out after `isInsideFinishCondom`: once the `Pull` animation ends, a condom drops from the emitter tip and the condom is turned off.
- The filled condom is `p_gomu_tobi_a` from `h/common/01.unity3d`, the same bundle as the game's condom (`p_gomu_tobi`).
- The worn condom is the male's `S_GOMU` object (shown from `ChaFileStatus.visibleGomu`); its material is replaced by a tinted copy.
  Dropped and shot condoms are moved to the worn condom's layer so they are lit like the characters.

## Bug reports
Please open an [issue](../../issues) with the steps to reproduce, and attach `BepInEx/LogOutput.log` (with *Verbose Log* on) and a screenshot if possible.

## Support
If you like this plugin, you can support me on [Patreon](https://www.patreon.com/ShiningBlaze).

## License
[MIT](LICENSE)
