#!/bin/sh
# sprawdz.sh <folder z zbuduj.sh> <folder na obrazy>: testy gry w symulatorze,
# a potem zdjęcia działającej gry.
set -e
app=$1/Payload/FreeOrbit.app pictures=$2
name=space.delta.freeorbit
mkdir -p "$pictures"
phone=$(xcrun simctl list devices available |
    sed -n 's/^ *iPhone.*(\([0-9A-F-]\{36\}\)).*/\1/p' | head -1)
xcrun simctl boot "$phone"
xcrun simctl bootstatus "$phone"

xcrun simctl spawn "$phone" "$(cd "$app" && pwd)/FreeOrbit" --test 2>&1 |
    tee "$pictures/testy.txt"
grep -q "Wszystko OK" "$pictures/testy.txt"

xcrun simctl install "$phone" "$app"
xcrun simctl launch --console-pty "$phone" $name \
    > "$pictures/gra.txt" 2>&1 &
for second in 20 40 60
do
    sleep 20
    xcrun simctl io "$phone" screenshot "$pictures/po-$second-s.png"
done
xcrun simctl terminate "$phone" $name || true
cat "$pictures/gra.txt"
xcrun simctl shutdown "$phone"
