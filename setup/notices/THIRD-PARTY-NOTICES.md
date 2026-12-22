# Third-party runtime notices

이 패키지에는 BepInEx 5.4.23.6 공식 Windows x64 배포본의 수정되지 않은 런타임 파일이 포함되어 있습니다. 원본 파일은 `BepInEx_win_x64_5.4.23.6.zip`이며 크기는 642,076바이트입니다. 아래 SHA-256은 GitHub Release API의 공식 자산 digest와 일치합니다.

```
6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755
```

원본은 [BepInEx 공식 릴리스 v5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)입니다.

## Included projects and files

| Upstream project | Included runtime files | License | Source |
| --- | --- | --- | --- |
| BepInEx v5.4.23.6 | `BepInEx/core/BepInEx.dll`, `BepInEx.Preloader.dll`, `BepInEx.Harmony.dll` | MIT | [release tag](https://github.com/BepInEx/BepInEx/tree/v5.4.23.6), [license](https://github.com/BepInEx/BepInEx/blob/v5.4.23.6/LICENSE) |
| HarmonyX 2.9.0 | `0Harmony.dll`, `0Harmony20.dll`, `HarmonyXInterop.dll` | MIT | [release-pinned source](https://github.com/BepInEx/HarmonyX/tree/31d794f), [license](https://github.com/BepInEx/HarmonyX/blob/31d794f/LICENSE) |
| MonoMod v21.12.13.01 | `MonoMod.RuntimeDetour.dll`, `MonoMod.Utils.dll` | MIT | [release-pinned source](https://github.com/MonoMod/MonoMod/tree/ede81f4), [license](https://github.com/MonoMod/MonoMod/blob/ede81f4/LICENSE) |
| Mono.Cecil 0.10.4 | `Mono.Cecil.dll`, `Mono.Cecil.Mdb.dll`, `Mono.Cecil.Pdb.dll`, `Mono.Cecil.Rocks.dll` | MIT | [release-pinned source](https://github.com/jbevain/cecil/tree/98ec890), [license](https://github.com/jbevain/cecil/blob/98ec890/LICENSE.txt) |
| UnityDoorstop 4.6.0 | root `winhttp.dll` | LGPL-2.1 | [release-pinned source](https://github.com/NeighTools/UnityDoorstop/tree/1c3ece1), [license](https://github.com/NeighTools/UnityDoorstop/blob/1c3ece1/LICENSE) |

이 패키지는 위 라이브러리 외에도 원본 XML 문서, `doorstop_config.ini`, `.doorstop_version`을 수정 없이 포함합니다. 위 의존성 버전과 커밋은 BepInEx v5.4.23.6의 원본 README에 지정된 값입니다.

## Distribution notes

포함된 MIT 라이선스 파일에는 원본 저작권 및 허가 문구가 보존되어 있습니다. UnityDoorstop의 `winhttp.dll`은 LGPL-2.1을 따릅니다. 이 DLL은 수정되지 않았으며 Doorstop 부트스트랩으로 동적 로드됩니다. 배포본에는 LGPL-2.1 전문과 정확한 원본 커밋의 대응 소스가 함께 제공되어야 합니다. 해당 소스는 이 폴더의 `UnityDoorstop-4.6.0-source.zip`에 포함되어 있습니다. DLL을 수정해 배포한다면 수정한 파일과 날짜를 표시하고 LGPL 조건을 다시 확인해야 합니다.
