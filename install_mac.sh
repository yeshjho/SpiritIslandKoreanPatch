#!/bin/bash
# 정령섬 한글 패치를 맥에 설치합니다. 게임 파일은 고치지 않고, 게임 폴더에 BepInEx와 한글 패치를 풀기만 합니다.
#
#   bash install_mac.sh                  Steam에 설치된 게임을 찾아서 설치합니다.
#   bash install_mac.sh "게임 폴더"        게임 폴더를 직접 알려 줍니다. (.app 파일이 들어 있는 폴더)
#
# BepInEx와 한글 패치의 최신 릴리스는 내려받습니다. 이 파일 옆에 그 zip이 있으면 내려받지 않고 그것을 씁니다. 여러 번 실행해도 괜찮습니다.
set -euo pipefail

BEPINEX="https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_macos_universal_5.4.23.6.zip"
BEPINEX_SHA256="2e711e21f6570da964fce4654b1976500dbe043f61778bce0008500078564638"
PATCH="https://github.com/yeshjho/SpiritIslandKoreanPatch/releases/latest/download/SpiritIslandKo.zip"
STEAM="$HOME/Library/Application Support/Steam"

stop() { printf '\n%s\n' "$1" >&2; exit 1; }
here=""
if [ -n "${BASH_SOURCE[0]:-}" ]; then here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; fi
get() {
  if [ -n "$here" ] && [ -f "$here/${1##*/}" ]; then cp "$here/${1##*/}" "$2"; return; fi
  curl -fsSL --retry 2 -o "$2" "$1" || stop "내려받지 못했습니다. 인터넷 연결을 확인하고 다시 실행해 주세요. ($1)"
}

# 게임 폴더: 받은 것, 아니면 Steam 라이브러리 가운데 게임이 있는 곳
game="${1:-}"
if [ -z "$game" ]; then
  while IFS= read -r library; do
    if [ -d "$library/steamapps/common/Spirit Island" ]; then game="$library/steamapps/common/Spirit Island"; break; fi
  done < <(printf '%s\n' "$STEAM"; sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$STEAM/steamapps/libraryfolders.vdf" 2>/dev/null || true)
fi
[ -n "$game" ] || stop "Steam에서 정령섬을 찾지 못했습니다. 게임을 먼저 설치하거나, 게임 폴더를 알려 주세요: bash install_mac.sh \"게임 폴더\""
game="$(cd "$game" 2>/dev/null && pwd)" || stop "그런 폴더가 없습니다: $1"
apps=("$game"/*.app)
[ -d "${apps[0]}" ] || stop "게임이 들어 있는 폴더가 아닙니다: $game"
printf '게임 폴더: %s\n' "$game"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# BepInEx: 애플 실리콘을 지원하는 5.4.23.6. 그보다 앞선 것에는 AppleSiliconDetourFix가 없습니다. 설정과 다른 모드는 그대로 남습니다.
if [ -f "$game/run_bepinex.sh" ] && grep -qs AppleSiliconDetourFix "$game/BepInEx/core/BepInEx.Preloader.dll"; then
  echo "BepInEx: 이미 있어서 그대로 둡니다."
else
  get "$BEPINEX" "$work/bepinex.zip"
  [ "$(shasum -a 256 "$work/bepinex.zip" | cut -d ' ' -f 1)" = "$BEPINEX_SHA256" ] || stop "받은 BepInEx 파일이 온전하지 않습니다. 다시 받아서 실행해 주세요."
  unzip -qo "$work/bepinex.zip" -d "$game"
  echo "BepInEx: 5.4.23.6을 넣었습니다."
fi

# 한글 패치
get "$PATCH" "$work/patch.zip"
unzip -qo "$work/patch.zip" -d "$game"
echo "한글 패치: 넣었습니다."

# 시작 스크립트를 실행할 수 있게 하고, 웹에서 받은 파일에 붙는 '격리' 표시를 뗍니다. 표시가 남아 있으면 맥이 BepInEx를 막습니다.
chmod u+x "$game/run_bepinex.sh"
xattr -dr com.apple.quarantine "$game/run_bepinex.sh" "$game/libdoorstop.dylib" "$game/BepInEx" 2>/dev/null || true

option="\"$game/run_bepinex.sh\" %command%"
copied="아래 글을"
if printf '%s' "$option" | LC_ALL=en_US.UTF-8 pbcopy 2>/dev/null; then copied="아래 글을 (이미 복사해 두었으니 Command+V로)"; fi
cat <<END

이제 Steam에서 한 가지만 더 하면 됩니다.

1. 라이브러리에서 Spirit Island를 마우스 오른쪽 버튼으로 누르고 '속성'을 고릅니다.
2. '일반'에 있는 '시작 옵션' 칸에 $copied 붙여 넣습니다.

   $option

3. 게임을 켭니다. 시작 옵션을 지우면 한글 패치 없이 원래대로 켜집니다.
END
