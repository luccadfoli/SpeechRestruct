#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
ARCH="${1:-$(uname -m)}"
case "$ARCH" in arm64|x86_64) ;; *) echo "Unsupported architecture: $ARCH" >&2; exit 1;; esac
[[ "$(uname -s)" == Darwin ]] || { echo "Build this application on macOS with Xcode command-line tools." >&2; exit 1; }
OUT="$ROOT/.local/macos/$ARCH"
APP="$OUT/SpeechRestruct.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
python3 "$ROOT/scripts/export-prompts.py" --check
cp "$ROOT/macos/Info.plist" "$APP/Contents/Info.plist"
python3 - "$APP/Contents/Info.plist" <<'PY'
import os, pathlib, plistlib, re, sys
path=pathlib.Path(sys.argv[1])
data=plistlib.loads(path.read_bytes())
tag=os.environ.get('RELEASE_TAG','')
if tag:
    match=re.fullmatch(r'v?(\d+\.\d+\.\d+)(?:[-.][A-Za-z0-9.-]+)?',tag)
    if not match: raise SystemExit('Use a version tag such as v0.10.0-macos-preview')
    data['CFBundleShortVersionString']=match.group(1)
data['CFBundleVersion']=os.environ.get('GITHUB_RUN_NUMBER','1')
path.write_bytes(plistlib.dumps(data))
PY
cp "$ROOT/shared/dictation.json" "$APP/Contents/Resources/dictation.json"
cp "$ROOT/THIRD-PARTY.md" "$APP/Contents/Resources/THIRD-PARTY.md"
SDK="$(xcrun --sdk macosx --show-sdk-path)"
xcrun swiftc -swift-version 5 -parse-as-library -O -target "$ARCH-apple-macosx13.3" -sdk "$SDK" \
  "$ROOT"/macos/Sources/*.swift -o "$APP/Contents/MacOS/SpeechRestruct" \
  -framework AppKit -framework SwiftUI -framework AVFoundation -framework ApplicationServices \
  -framework ServiceManagement -framework Security -framework CryptoKit
# Reuse the exact supplied artwork; image conversion is done by Apple's native tools.
mkdir -p "$OUT/SpeechRestruct.iconset"
for SIZE in 16 32 128 256 512; do
  sips -s format png -z "$SIZE" "$SIZE" "$ROOT/macos/assets/icon.png" --out "$OUT/SpeechRestruct.iconset/icon_${SIZE}x${SIZE}.png" >/dev/null
  DOUBLE=$((SIZE * 2))
  sips -s format png -z "$DOUBLE" "$DOUBLE" "$ROOT/macos/assets/icon.png" --out "$OUT/SpeechRestruct.iconset/icon_${SIZE}x${SIZE}@2x.png" >/dev/null
done
iconutil -c icns "$OUT/SpeechRestruct.iconset" -o "$APP/Contents/Resources/SpeechRestruct.icns"
if [[ "${BUNDLE_RUNTIME:-0}" == 1 ]]; then
  bash "$ROOT/macos/bundle-runtime.sh" "$ARCH" "$APP"
fi
if [[ -d "$APP/Contents/Resources/Runtime" ]]; then
  while IFS= read -r -d '' BINARY; do codesign --force --sign - "$BINARY"; done < <(find "$APP/Contents/Resources/Runtime" -type f \( -name '*.dylib' -o -name 'llama-server' -o -name 'whisper-cli' \) -print0)
fi
codesign --force --sign "${MACOS_SIGN_IDENTITY:--}" "$APP"
codesign --verify --deep --strict "$APP"
if [[ "${BUNDLE_RUNTIME:-0}" == 1 ]]; then
  STAGING="$OUT/dmg"
  mkdir -p "$STAGING"
  ditto "$APP" "$STAGING/SpeechRestruct.app"
  [[ -L "$STAGING/Applications" ]] || ln -s /Applications "$STAGING/Applications"
  SUFFIX=arm64; [[ "$ARCH" == x86_64 ]] && SUFFIX=x64
  hdiutil create -volname SpeechRestruct -srcfolder "$STAGING" -ov -format UDZO "$OUT/SpeechRestruct-macOS-$SUFFIX.dmg"
  shasum -a 256 "$OUT/SpeechRestruct-macOS-$SUFFIX.dmg" > "$OUT/SpeechRestruct-macOS-$SUFFIX.dmg.sha256"
fi
echo "Built $APP"
