#!/bin/bash
# Builds Nimbus.app for macOS and zips it for a GitHub release.
#
# Run on a Mac, from this folder:
#     ./build-mac.sh            -> Apple Silicon (M1/M2/M3/M4) build
#     ./build-mac.sh x64        -> Intel Mac build
#     ./build-mac.sh all        -> both
#
# Needs the .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0).
# Output: dist/Nimbus.app (last build) and dist/Nimbus-mac-arm64.zip / Nimbus-mac-x64.zip
set -euo pipefail
cd "$(dirname "$0")"

ARCHES=("arm64")
case "${1:-arm64}" in
  x64)  ARCHES=("x64") ;;
  all)  ARCHES=("arm64" "x64") ;;
esac

mkdir -p dist

# ---- app icon (.icns) from Assets/nimbus.png ----
make_icon() {
  local out="$1"
  local set="dist/nimbus.iconset"
  rm -rf "$set"; mkdir -p "$set"
  for size in 16 32 128 256 512; do
    sips -z $size $size Assets/nimbus.png --out "$set/icon_${size}x${size}.png" >/dev/null
    sips -z $((size*2)) $((size*2)) Assets/nimbus.png --out "$set/icon_${size}x${size}@2x.png" >/dev/null
  done
  iconutil -c icns "$set" -o "$out"
  rm -rf "$set"
}

for arch in "${ARCHES[@]}"; do
  echo "==> Building for osx-$arch"
  publish="dist/publish-$arch"
  rm -rf "$publish"
  dotnet publish NimbusMac.csproj -c Release -r "osx-$arch" --self-contained true \
    -p:PublishSingleFile=false -p:UseAppHost=true -o "$publish"

  app="dist/Nimbus.app"
  rm -rf "$app"
  mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
  cp -R "$publish/." "$app/Contents/MacOS/"
  cp Info.plist "$app/Contents/Info.plist"
  make_icon "$app/Contents/Resources/nimbus.icns"
  chmod +x "$app/Contents/MacOS/Nimbus"

  # Ad-hoc signature: required to run on Apple Silicon. (Not notarized, so the first
  # time you open it: right-click Nimbus.app -> Open -> Open.)
  codesign --force --deep --sign - "$app"

  zip="dist/Nimbus-mac-$arch.zip"
  rm -f "$zip"
  ditto -c -k --keepParent "$app" "$zip"
  echo "==> $zip"
done

echo
echo "Done. Try it:  open dist/Nimbus.app"
