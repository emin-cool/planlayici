#!/bin/bash
# macOS'ta çalışır: tools/paketle-mac.sh arm64|x64
# dagitim/ içine kendi kendine yeten, geçici (ad-hoc) imzalı Planlayıcı.app ve DMG üretir.
set -euo pipefail
cd "$(dirname "$0")/.."
arch=$1
case $arch in
  arm64) name=Planlayici-Mac-Apple-Silicon ;;
  x64) name=Planlayici-Mac-Intel ;;
  *) echo "arm64 ya da x64 yaz" >&2; exit 1 ;;
esac
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
work=$(mktemp -d)
app="$work/dmg/Planlayıcı.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" dagitim

dotnet publish src/Planlayici.Mac -c Release -r "osx-$arch" --self-contained true \
  -p:DebugType=none -p:DebugSymbols=false --artifacts-path "$work/yayin" -o "$app/Contents/MacOS" --nologo -v q

mkdir "$work/Simge.iconset"
for size in 16 32 128 256 512; do
  sips -z $size $size assets/simge-1024.png --out "$work/Simge.iconset/icon_${size}x${size}.png" >/dev/null
  sips -z $((size * 2)) $((size * 2)) assets/simge-1024.png --out "$work/Simge.iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$work/Simge.iconset" -o "$app/Contents/Resources/Simge.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIdentifier</key><string>io.github.emin-cool.planlayici</string>
  <key>CFBundleName</key><string>Planlayıcı</string>
  <key>CFBundleDisplayName</key><string>Planlayıcı</string>
  <key>CFBundleExecutable</key><string>Planlayici</string>
  <key>CFBundleIconFile</key><string>Simge</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>CFBundleDevelopmentRegion</key><string>tr</string>
  <key>CFBundleLocalizations</key><array><string>tr</string><string>en</string></array>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.productivity</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST

# Developer ID yok: kullanıcı ilk açılışta Gizlilik ve Güvenlik'ten izin verir.
codesign --force --deep --sign - "$app"
codesign --verify --deep "$app"
ln -s /Applications "$work/dmg/Applications"
for try in 1 2 3; do # hdiutil derleme makinelerinde arada bir "Resource busy" verir
  hdiutil create -volname "Planlayıcı" -srcfolder "$work/dmg" -ov -format UDZO "dagitim/$name.dmg" && break
  [ $try = 3 ] && exit 1
  sleep 5
done
rm -r "$work"
ls -l "dagitim/$name.dmg"
