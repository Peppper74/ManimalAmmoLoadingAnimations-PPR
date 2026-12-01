# Ammo Loading Animations — SPT 5.0

First-person magazine loading animations for Escape from Tarkov, ported to **SPT 5.0**
(BepInEx 6 / IL2CPP / .NET 10). When you load loose rounds into a magazine, the character
actually pulls the mag into frame, feeds rounds one by one and puts it back — instead of the
vanilla "instant" reload.

Original mod by **Manimal**. This repository is a fork maintained by **Peppper74**; the `main`
branch keeps the historical SPT 4.1 code, the SPT 5.0 port lives on `port/spt-5.0`.

## Requirements

- SPT 5.0 (EFT 1.3.5.x, BepInEx 6 IL2CPP, .NET 10)
- Optional: `ozen.ContinuousLoadAmmo` (soft dependency — detected automatically, not required)

No WTT libraries and no Fika build are needed: the custom item is registered through SPT's native
`CustomItemService`, and the bundle is served by SPT's own bundle loader.

## Installation

Extract the release archive into your SPT folder (the one containing `EscapeFromTarkov.exe`):

```
BepInEx/plugins/LoadAmmoAnim/LoadAmmoAnimClient.dll
SPT_Runtime/user/mods/LoadAmmoAnimServer/LoadAmmoAnimServer.dll
SPT_Runtime/user/mods/LoadAmmoAnimServer/bundles.json
SPT_Runtime/user/mods/LoadAmmoAnimServer/bundles/manimal/stanags_container.bundle
```

## Configuration

`BepInEx/config/com.manimal.loadammoanim.cfg`

| Key | Default | Meaning |
|---|---|---|
| `General/Enabled` | `true` | Master switch for the animations |
| `General/GuardComplexLateUpdate` | `true` | Skip `Player.ComplexLateUpdate` for AI players without a `ProceduralWeaponAnimation` |
| `Debug/ProbeComplexLateUpdate` | `false` | Diagnostic logging of player state each call |

## Known limitation: Unity 6 materials

EFT 1.3.5 moved the client from Unity 2022.3 to **Unity 6**. The animation bundle was built for
2022.3, so its materials reference shaders that no longer exist in the new client and render
magenta (`Hidden/InternalErrorShader`).

The bundle cannot be re-exported without the original Unity project, so the client plugin repairs
the materials at runtime: it assigns Unity's `Standard` shader and carries over the bundle's own
textures (`_MainTex`, `_BumpMap`, `_SpecMap`, `_Cube`, `_Glossiness`, `_Metallic`, `_Color`). The
magazines render correctly, but the shading is close to vanilla rather than identical.

Everything else — meshes, animation clips, the rig — is version independent and works as intended.

## Building

```bash
dotnet build AmmoLoadingAnimations.sln -c Release
```

`SptRoot` (default `E:\EscapeFromTarkov`) in `Directory.Build.props` points at the SPT install used
for references and for the post-build deploy. Build with `-p:SkipDeploy=true` if the game or server
is running (the DLLs are locked).

## Layout

```
LoadAmmoAnimClient/     BepInEx plugin: patches, driver, bundle handling, material repair
LoadAmmoAnimServer/     SPT server mod: registers the hidden item via CustomItemService
ServerModFiles/         bundles.json + the animation bundle shipped with the mod
PORTING-SPT5.md         what changed between the 4.1 code and this port
```

## Credits

- **Manimal** — original mod, animation bundle and driver
- **Peppper74** — SPT 5.0 port

Licensed under the terms in [LICENSE](LICENSE).
