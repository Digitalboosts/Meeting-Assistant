#!/usr/bin/env bash
# Build a macOS .app bundle + .dmg for Meeting Assistant (Avalonia).
#
# Usage:
#   scripts/package-macos.sh [arm64|x64] [version]
#
# Examples:
#   scripts/package-macos.sh arm64 1.0.0     # Apple Silicon
#   scripts/package-macos.sh x64   1.0.0     # Intel
#
# Output: dist/MeetingAssistant-<version>-osx-<arch>.dmg
#
# Signing + notarization (optional, needs an Apple Developer account $99/yr) is
# applied automatically IF these env vars are set:
#   APPLE_SIGN_IDENTITY   e.g. "Developer ID Application: Your Name (TEAMID)"
#   APPLE_NOTARY_PROFILE  a notarytool keychain profile name (see `xcrun notarytool store-credentials`)
# Leave them unset for an unsigned beta build (users right-click -> Open the first time).

set -euo pipefail

ARCH="${1:-arm64}"
VERSION="${2:-1.0.0}"
case "$ARCH" in
  arm64) RID="osx-arm64" ;;
  x64)   RID="osx-x64"   ;;
  *) echo "arch must be arm64 or x64"; exit 1 ;;
esac

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJ="$ROOT/src/MeetingAssistant.Desktop"
DIST="$ROOT/dist"
APP="$DIST/Meeting Assistant.app"
PUBLISH="$DIST/publish-$RID"

# .NET 10 via Homebrew (adjust if yours lives elsewhere)
export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet@10/libexec}"
export PATH="/opt/homebrew/opt/dotnet@10/bin:$PATH"

echo "==> Cleaning"
rm -rf "$APP" "$PUBLISH"
mkdir -p "$DIST"

echo "==> Publishing self-contained $RID (.NET 10)"
dotnet publish "$PROJ" \
  -c Release -f net10.0 -r "$RID" \
  --self-contained true \
  -p:PublishSingleFile=false \
  -p:Version="$VERSION" \
  -o "$PUBLISH"

echo "==> Building .app bundle"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$PUBLISH/." "$APP/Contents/MacOS/"
sed "s/__VERSION__/$VERSION/g" "$ROOT/scripts/macos/Info.plist" > "$APP/Contents/Info.plist"
# Optional icon: scripts/macos/AppIcon.icns -> Resources/AppIcon.icns
[ -f "$ROOT/scripts/macos/AppIcon.icns" ] && cp "$ROOT/scripts/macos/AppIcon.icns" "$APP/Contents/Resources/AppIcon.icns" || true
chmod +x "$APP/Contents/MacOS/MeetingAssistant"

# ---- Optional: code sign + notarize ----
if [ -n "${APPLE_SIGN_IDENTITY:-}" ]; then
  echo "==> Codesigning with: $APPLE_SIGN_IDENTITY"
  # entitlements let the app allocate executable memory (needed by the .NET runtime)
  ENT="$(mktemp -t ma_entitlements).plist"
  cat > "$ENT" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>com.apple.security.cs.allow-jit</key><true/>
  <key>com.apple.security.cs.allow-unsigned-executable-memory</key><true/>
  <key>com.apple.security.cs.disable-library-validation</key><true/>
  <key>com.apple.security.device.audio-input</key><true/>
</dict></plist>
PLIST
  # sign nested dylibs first, then the app
  find "$APP/Contents/MacOS" -type f \( -name "*.dylib" -o -name "*.so" \) -exec \
    codesign --force --timestamp --options runtime -s "$APPLE_SIGN_IDENTITY" {} \;
  codesign --force --timestamp --options runtime --entitlements "$ENT" \
    -s "$APPLE_SIGN_IDENTITY" "$APP"
  codesign --verify --deep --strict --verbose=2 "$APP"
fi

echo "==> Creating .dmg"
DMG="$DIST/MeetingAssistant-$VERSION-$RID.dmg"
rm -f "$DMG"
STAGE="$(mktemp -d)"
cp -R "$APP" "$STAGE/"
ln -s /Applications "$STAGE/Applications"
hdiutil create -volname "Meeting Assistant" -srcfolder "$STAGE" -ov -format UDZO "$DMG"
rm -rf "$STAGE"

if [ -n "${APPLE_SIGN_IDENTITY:-}" ]; then
  codesign --force --timestamp -s "$APPLE_SIGN_IDENTITY" "$DMG"
  if [ -n "${APPLE_NOTARY_PROFILE:-}" ]; then
    echo "==> Notarizing (this can take a few minutes)"
    xcrun notarytool submit "$DMG" --keychain-profile "$APPLE_NOTARY_PROFILE" --wait
    xcrun stapler staple "$DMG"
  fi
fi

echo ""
echo "Done: $DMG"
[ -z "${APPLE_SIGN_IDENTITY:-}" ] && echo "NOTE: unsigned build. First launch: right-click the app -> Open -> Open."
