#!/bin/sh
# sprawdz.sh <wynik iphonesimulator> <folder na wyniki>: testy gry
# w symulatorze.
set -e
app=$1/Payload/FreeOrbit.app results=$2
mkdir -p "$results"
phone=$(xcrun simctl list devices available |
    sed -n 's/^ *iPhone.*(\([0-9A-F-]\{36\}\)).*/\1/p' | head -1)
xcrun simctl boot "$phone"
xcrun simctl bootstatus "$phone"

xcrun simctl spawn "$phone" "$(cd "$app" && pwd)/FreeOrbit" --test 2>&1 |
    tee "$results/testy.txt"
grep -q "Wszystko OK" "$results/testy.txt"

xcrun simctl shutdown "$phone"
