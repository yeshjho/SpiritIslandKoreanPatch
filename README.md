> 이 저장소는 AI인 [Claude](https://claude.ai)가 전적으로 관리합니다.

# 정령섬 한글 패치

Steam판 Spirit Island(정령섬)를 한국어로 보여 주는 비공식 모드입니다. 게임 파일은 고치지 않고, 글이 화면에 뜨는 순간에 한국어로 바꿉니다. 윈도우와 맥에서 쓸 수 있습니다.

## 윈도우에 설치

1. [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)의 `BepInEx_win_x64_5.4.23.5.zip`을 받아 게임 폴더에 풉니다.
2. [최신 릴리스](../../releases/latest)에서 `SpiritIslandKo.zip`을 받아 역시 게임 폴더에 풉니다. `BepInEx` 폴더를 합칠지 물으면 합칩니다.
3. 게임을 켭니다.

게임 폴더는 Steam 라이브러리에서 게임을 마우스 오른쪽 버튼으로 누르고 '관리', '로컬 파일 보기'를 차례로 고르면 열립니다.

<a name="맥에-설치-시험판"></a>

## 맥에 설치

1. '터미널' 앱을 열고 아래 한 줄을 붙여 넣은 다음 Enter 키를 누릅니다. Steam에 설치된 게임을 찾아서 BepInEx와 한글 패치를 넣어 줍니다.

   ```
   curl -fsSL https://raw.githubusercontent.com/yeshjho/SpiritIslandKoreanPatch/main/install_mac.sh | bash
   ```

2. Steam 라이브러리에서 게임을 마우스 오른쪽 버튼으로 누르고 '속성'을 고른 다음, '일반'의 '시작 옵션' 칸에 Command+V로 붙여 넣습니다. 넣을 글은 1번이 이미 복사해 두었고, 터미널에도 나와 있습니다.
3. 게임을 켭니다. 시작 옵션을 지우면 한글 패치 없이 원래대로 켜집니다.

## 들어 있는 것

`BepInEx\plugins` 폴더에 세 가지가 들어갑니다.

| 폴더 | 하는 일 | 소스 코드 |
| --- | --- | --- |
| `SpiritIslandKo` | 게임의 글을 한국어로 바꿉니다. | [`plugin`](plugin), [`core`](core), [`report`](report) |
| `YeshjhoKoreanFontReplacerPlugin` | 게임의 글꼴을 한글 글꼴로 바꿉니다. | [`fontreplacer`](fontreplacer) |
| `YeshjhoKoreanWordWrapPlugin` | 낱말 중간에서 줄이 바뀌지 않게 합니다. | [`wordwrap`](wordwrap) |

`BepInEx\patchers`에는 새 버전을 확인하는 `SpiritIslandKoUpdater.dll`이 들어갑니다. 소스 코드는 [`updater`](updater)에 있습니다.

## 영어 원문 보기

왼쪽 Alt 키 (맥에서는 왼쪽 Option 키)를 누르고 있는 동안 영어 원문이 나옵니다. 키는 `BepInEx\config\yeshjho.spiritisland.ko.cfg`에서 바꿀 수 있습니다.

## 업데이트

게임을 켤 때 새 버전이 있는지 한 번 확인하고, 있으면 그동안 바뀐 점을 보여 주면서 업데이트할지 물어봅니다. [정령섬 플러그인](https://github.com/yeshjho/SpiritIslandPlugins)에 새로 나온 플러그인이 있으면 그것도 설치할지 플러그인마다 한 번 물어봅니다. 고른 것만 설치되고 게임이 시작됩니다.

- 지운 플러그인은 업데이트해도 다시 생기지 않습니다.
- 묻지 않고 바로 업데이트하려면 `BepInEx\config\yeshjho.spiritisland.ko.updater.cfg`에서 `Ask = false`로 바꿉니다. 새로 나온 플러그인은 그래도 물어봅니다. 그것도 원하지 않으면 `Skip`에 그 플러그인의 id를 적습니다.
- 자동 업데이트를 끄려면 `BepInEx\patchers\SpiritIslandKoUpdater.dll`을 지웁니다. 한글 패치와 다른 플러그인은 그대로 작동합니다.
- 업데이터는 GitHub에 있는 파일을 내려받기만 합니다. 컴퓨터나 게임의 정보는 보내지 않습니다.

## 지우기

`BepInEx\plugins`에서 위의 폴더 세 개를, `BepInEx\patchers`에서 `SpiritIslandKoUpdater.dll`을 지웁니다. 맥에서는 Steam의 '시작 옵션'에 넣은 글도 지웁니다.

## 문제 신고

게임의 메인 메뉴, 게임 중 메뉴, 결과 화면에 있는 '한글 패치 제보' 버튼을 누르거나 어느 화면에서든 F9 키를 누르면, 잘못된 번역이나 오류, 바라는 점을 적어 보낼 수 있습니다.

- 화면에 보이는 글과 게임, 플러그인, 운영 체제의 버전이 함께 전송됩니다. '로그 파일 포함하기'를 켜 두면 로그도 전송됩니다.
- 사용자 이름과 메일 주소 등은 지우고 보내며, 제보는 비공개로 등록됩니다.
- 리플레이, 카드 도감 검색, 현신 트랙 한눈에 보기, 무작위 선택기, 메인 메뉴 스킵 플러그인도 설치되어 있으면 창 위쪽의 '플러그인'에서 무엇에 대한 제보인지 고를 수 있습니다. 리플레이를 고르면 보고 있던 판의 기록도 함께 보낼 수 있습니다.
- 버튼과 키는 `BepInEx\config\yeshjho.spiritisland.ko.cfg`의 `[Report]`에서 끄거나 바꿀 수 있습니다.

화면 사진을 보여 주고 싶거나 게임이 켜지지 않으면 [Issues](../../issues)에 화면 사진과 `BepInEx\LogOutput.log` 파일을 올려 주세요.

## 글꼴

글꼴 파일에는 아래 두 글꼴을 고친 것이 들어 있습니다. 자세한 내용은 글꼴 폴더의 `FONTS.txt`에 있습니다.

- 경기천년제목: 저작권은 경기도에 있습니다.
- 페이퍼로지(Paperlogy): © 2024 PT&. [SIL Open Font License 1.1](https://scripts.sil.org/OFL)을 따릅니다.
