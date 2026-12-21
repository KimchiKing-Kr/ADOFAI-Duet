# 얼불춤 창작마당에서 듀엣을 구독할 수 있나요?

2026년 12월 21일 기준, **순정 얼불춤에서 창작마당 구독만으로 듀엣을 켤 수 있는 방법은 확인하지 못했습니다.** 듀엣을 설치한 뒤 방장이 고른 창작마당 **곡**을 Steam에서 받는 기능은 실제로 작동했습니다. [시험 기록](verification.md)에서 조건을 볼 수 있습니다.

## 다른 모드 제작자들은 어디에 올렸나요?

| 사례 | 확인한 배포 방식 |
| --- | --- |
| [Together가 포함된 JipperResourcePack](https://steamcommunity.com/sharedfiles/filedetails/?id=3730326777) | Steam 커뮤니티 가이드에서 GitHub 설치 도구로 연결합니다. 설치할 구성 요소 중 TogetherBootstrap을 선택합니다. |
| [ADOFAI Multiplayer](https://github.com/dotCore-off/adofai-multiplayer/releases/tag/v1.14.0) | GitHub에 플레이어용 설치 파일과 서버 파일을 따로 올렸습니다. |
| [AdofaiTweaks](https://github.com/PizzaLovers007/AdofaiTweaks/releases/tag/v2.9.3)와 [Overlayer Legacy](https://github.com/modlist-org/Overlayer-Legacy/releases/tag/3.42.0) | GitHub에서 모드 ZIP을 배포합니다. |
| [Litematica](https://modlist.org/mods/litematica)와 [Quartz](https://modlist.org/mods/quartz) | 별도 모드 목록에서 로더별 배포 파일과 설치법을 안내합니다. Litematica는 BepInEx도 지원합니다. |

## 구독으로 해결할 수 있는 범위

[얼불춤 창작마당](https://steamcommunity.com/app/977950/workshop/?l=koreana)과 [개발팀 안내](https://steamcommunity.com/workshop/discussions/18446744073709551615/3385030647944730234/?appid=977950)는 커스텀 레벨 공유와 플레이를 설명합니다. [Valve의 통합 문서](https://partner.steamgames.com/doc/features/workshop/implementation)에서 Steam은 구독 파일을 내려받고 게임이 그 위치를 알아내 내용을 읽습니다. 듀엣은 양쪽에서 입력을 구분하고 Steam 통신을 시작하는 플러그인을 게임이 로드해야 작동합니다.

- 레벨에 모드 파일을 함께 넣어도 게임에 그 파일을 플러그인으로 시작하는 기능이 필요합니다. Steam이 업로드 자체를 거부했다는 기록은 찾지 못했습니다.
- [필수 항목과 컬렉션](https://partner.steamgames.com/doc/api/ISteamUGC#AddDependency)은 관련 항목을 연결합니다. 얼불춤에서 모드 로더가 실행되도록 설정하는 기능은 확인되지 않았습니다.
- 구독 항목을 읽어 주는 별도 프로그램을 먼저 설치하는 방법은 최초 설치가 여전히 필요합니다. 그 경우 기존 모드 관리자를 쓰는 편이 간단합니다.

실제 Steam 클라이언트에서도 얼불춤의 공개 창작마당 항목을 검색했습니다. 아래 13개 검색어별 첫 페이지에서 식별자와 태그를 확인한 항목을 중복 제거하니 223건이었고 전부 `level` 태그가 있었습니다. 예를 들어 Together 검색 결과에 [Azazal – Be Together](https://steamcommunity.com/sharedfiles/filedetails/?id=2415549610)가 나왔습니다. 전체 목록이나 개별 첨부 파일을 전수 조사한 결과는 아닙니다.

`BepInEx` · `UnityModManager` · `MelonLoader` · `Jipper` · `Together` · `AdofaiTweaks` · `Overlayer` · `multiplayer` · `mod` · `모드` · `mod loader` · `插件` · `Duet`

## 모드 관리자로 배포하려면

[기존 modlist 앱](https://github.com/modlist-org/modlist_org_app)은 [NeoUMM](https://neoumm.modlist.org/)으로 연결됩니다. NeoUMM은 BepInEx용 모드를 불러오고 게임 안에서 Ctrl+F10으로 모드를 탐색할 수 있습니다. [modlist 등록 문서](https://modlist.org/docs)에 따르면 제작자는 호환되는 게임, 로더, 운영체제와 파일 주소를 등록합니다. 일반 등록은 검토를 거칩니다. 듀엣은 아직 해당 목록에 등록하지 않았습니다.

### 실제 확인한 경로

[NeoUMM 26.1.9](https://github.com/modlist-org/NeoUMM/releases/tag/v26.1.9)가 Windows용 얼불춤을 인식하고 modlist와 TUF에서 기존 모드를 검색하는 것까지 확인했습니다. 이어서 시험용 게임 폴더에만 NeoUMM을 적용하고 `BepInEx/plugins/Duet.dll` 한 파일로 구성한 ZIP을 관리자의 파일 설치 기능으로 넣었습니다. `Mods/Duet-BepInEx/Duet.dll`이 생성됐고 원본 DLL과 해시가 같았습니다. 실제 게임 두 개에서 모두 듀엣이 켜지고 1-X 구간을 완주했습니다. [시험 기록](verification.md)에서 확인할 수 있습니다.

지금은 [모드 전용 ZIP](https://github.com/KimchiKing-Kr/ADOFAI-Duet/releases/download/v0.3.0/Duet-BepInEx.zip)을 NeoUMM에 직접 넣는 방식입니다. [NeoUMM의 파일 설치 안내](https://neoumm.modlist.org/)에 따라 ZIP을 끌어 놓을 수 있습니다. 시험에서는 같은 관리자의 명령줄 설치를 사용했습니다. 모드 로더가 없는 Windows PC에서는 [복사용 ZIP](../README.md#파일은-하나만-고르세요)을 풀어 네 항목을 게임 폴더에 붙여넣으면 됩니다.
