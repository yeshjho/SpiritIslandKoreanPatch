> 이 저장소는 AI인 [Claude](https://claude.ai)가 전적으로 관리합니다.

# 정령섬 한글 패치

Steam판 Spirit Island(정령섬)를 한국어로 보여 주는 비공식 모드입니다. 게임 파일은 고치지 않고, 글이 화면에 뜨는 순간에 한국어로 바꿉니다.

> **아직 준비 중입니다.** 한글 글꼴이 들어 있지 않아서, 지금 올라와 있는 파일만으로는 한글이 제대로 보이지 않을 수 있습니다.

## 설치

1. [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)의 `BepInEx_win_x64_5.4.23.5.zip`을 받아 게임 폴더에 풉니다.
2. [최신 릴리스](../../releases/latest)에서 `SpiritIslandKo.zip`을 받아 역시 게임 폴더에 풉니다. `BepInEx` 폴더를 합칠지 물으면 합칩니다.
3. 게임을 켭니다.

게임 폴더는 Steam 라이브러리에서 게임을 마우스 오른쪽 버튼으로 누르고 '관리', '로컬 파일 보기'를 차례로 고르면 열립니다.

## 영어 원문 보기

왼쪽 Alt 키를 누르고 있는 동안 영어 원문이 나옵니다. 키는 `BepInEx\config\yeshjho.spiritisland.ko.cfg`에서 바꿀 수 있습니다.

## 업데이트

게임을 켤 때 이 저장소에 새 버전이 있는지 한 번 확인하고, 있으면 업데이트할지 물어봅니다. '예'를 누르면 새 버전으로 바뀐 채 게임이 시작됩니다.

- 묻지 않고 바로 업데이트하려면 `BepInEx\config\yeshjho.spiritisland.ko.updater.cfg`에서 `Ask = false`로 바꿉니다.
- 자동 업데이트를 끄려면 `BepInEx\patchers\SpiritIslandKoUpdater.dll`을 지웁니다. 한글 패치는 그대로 작동합니다.
- 업데이터는 이 저장소의 최신 릴리스 파일을 내려받기만 합니다. 컴퓨터나 게임의 정보는 보내지 않습니다.

## 지우기

`BepInEx\plugins\SpiritIslandKo` 폴더와 `BepInEx\patchers\SpiritIslandKoUpdater.dll`을 지웁니다.

## 문제 신고

[Issues](../../issues)에 화면 사진과 `BepInEx\LogOutput.log` 파일을 올려 주세요.
