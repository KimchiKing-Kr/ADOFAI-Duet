# 릴리스하기

## 처음 한 번: 저장소 설정

저장소 주인이 GitHub에서 직접 켭니다.

- [ ] 쓰기 권한이 있는 모든 계정에 [2단계 인증](https://github.com/settings/security) 켜기
- [ ] **Settings → Rules → Rulesets**에서 `main`에 PR 필수, `check`·`installer`·`build` 통과 필수, 강제 push와 삭제 금지
- [ ] 같은 곳에서 `v*` 태그를 만들고 바꿀 수 있는 사람을 저장소 주인으로 제한
- [ ] **Settings → General → Releases**에서 릴리스 변경 금지(immutable releases)
- [ ] **Settings → Security**에서 Private vulnerability reporting 켜기
- [ ] **Settings → Actions → General**에서 기본 권한을 읽기 전용으로 두기

## 버전마다

1. `src/Plugin.cs`의 버전을 올리고, 직전에 배포한 `Duet.dll`의 SHA-256을 `setup/Installer.cs`의 `ReleasedPlugins`에 넣은 뒤 PR을 병합합니다. 빠뜨리면 직접 복사한 직전 버전을 지우지 않고 따로 보관합니다.
2. `main`에서 `v0.7.1`처럼 같은 버전의 태그를 만들어 올립니다. `release` 작업이 빌드하고 출처 증명을 붙여 **초안** 릴리스를 만듭니다.
3. 초안의 `Duet-BepInEx.zip`을 풀어 설치된 게임과 맞는지 확인합니다. 없어진 함수, 바뀐 열거형 숫자, 구조체와 클래스가 뒤바뀐 곳을 찾아 줍니다. 빌드한 커밋과 같은 소스에서 실행하세요.

   ```powershell
   dotnet run --project tests -- --game 'D:\SteamLibrary\steamapps\common\A Dance of Fire and Ice' 'D:\받은 폴더\BepInEx\plugins\Duet.dll' 'D:\Duet\loader\BepInEx'
   ```

4. 초안의 `DuetSetup.exe`로 설치하고 게임에서 한 곡을 완주합니다. 결과 화면까지 눈으로 봅니다. 오류 창이 떠도 게임은 계속될 수 있습니다.
5. 릴리스 글을 쓰고 공개합니다. 공개한 뒤에는 파일을 바꾸지 않습니다. 문제가 있으면 새 버전을 냅니다.

## 게임 파일 없이 빌드하는 방법

`compile/game/Game.cs`에는 듀엣이 쓰는 게임 함수의 이름과 형식만 있습니다. 게임 코드는 없습니다. 새 게임 함수를 쓰려면 여기에 실제와 똑같이 적어야 합니다. 열거형 숫자와 구조체·클래스 구분은 듀엣 안에 그대로 들어가므로, 틀려도 빌드는 되고 연주 중에 잘못 동작합니다. 그래서 3번 확인이 필요합니다.

BepInEx는 공식 5.4.23.6 파일의 SHA-256이 `setup/Package.ps1`에 적힌 값과 같을 때만 넣습니다. NuGet 패키지는 `packages.lock.json`의 해시로 고정합니다.
