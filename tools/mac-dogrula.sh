#!/bin/bash
# DMG'yi bağlar, uygulamayı geçici bir demo profille açar, ayakta kaldığına ve veri dosyasını yazdığına bakar.
set -euo pipefail
dmg=$1
mount=$(mktemp -d); data=$(mktemp -d)
hdiutil attach "$dmg" -mountpoint "$mount" -nobrowse -quiet
app="$mount/Planlayıcı.app"
"$app/Contents/MacOS/Planlayici" --demo --veri-klasoru "$data" --ayar-dosyasi "$data/ayar.json" 2>"$data/hata.txt" &
pid=$!
trap 'kill $pid 2>/dev/null || true; hdiutil detach "$mount" -force -quiet || true' EXIT
for _ in $(seq 30); do
  windows=$(osascript -e "tell application \"System Events\" to count windows of (first process whose unix id is $pid)" 2>/dev/null || echo 0)
  [ "$windows" != 0 ] && break
  sleep 1
done
sleep 3
kill -0 $pid || { cat "$data/hata.txt"; echo "Uygulama kapandı"; exit 1; }
find "$data" -name '*.db' | grep -q . || { cat "$data/hata.txt"; echo "Veri dosyası yok"; exit 1; }
screencapture -x "${dmg%.dmg}.png" || echo "Ekran görüntüsü alınamadı"
echo "Açıldı. Görünen pencere: $windows"
