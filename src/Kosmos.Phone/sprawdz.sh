#!/bin/sh
# sprawdz.sh <wynik iphonesimulator> <wynik macosx> <folder na obrazy>:
# testy gry w symulatorze, a potem jej zdjęcia z karty Apple tego komputera.
set -e
app=$1/Payload/FreeOrbit.app mac=$2 pictures=$3
mkdir -p "$pictures"
phone=$(xcrun simctl list devices available |
    sed -n 's/^ *iPhone.*(\([0-9A-F-]\{36\}\)).*/\1/p' | head -1)
xcrun simctl boot "$phone"
xcrun simctl bootstatus "$phone"

xcrun simctl spawn "$phone" "$(cd "$app" && pwd)/FreeOrbit" --test 2>&1 |
    tee "$pictures/testy.txt"
grep -q "Wszystko OK" "$pictures/testy.txt"

xcrun simctl shutdown "$phone"

photograph() {
    name=$1 start=$2
    shift 2
    # Wirtualna karta tych komputerów czasem przekracza swój limit czasu.
    # Błąd gry powtórzy się za każdym razem.
    for try in 1 2 3
    do
        "$mac/biblioteka/proba" --dotyk --proba "$start" "$@" \
            --zrzuty "$pictures/$name" 2>&1 |
            grep -v "mvk-info\|^.VK_" || true
        if [ -e "$pictures/$name/1.bmp" ]; then break; fi
        echo "$name: próba $try nieudana"
    done
    for picture in "$pictures/$name"/*.bmp
    do
        sips -s format png "$picture" --out "${picture%.bmp}.png" >/dev/null
        rm "$picture"
    done
}
photograph start 0,0,90,2,0 --kadr 150,8,120,2
photograph orbita 400,7700,0,2,0 --kadr 160,22,72,2
photograph ciag 3,300,90,2,0 --ciag --kadr 100,5,150,2
# Saturn: na karcie Apple za krawędzią pierścieni wychodziło kiedyś 0/0.
photograph saturn 1.2,90,90,2,0 --mapa 53 --kadr 20,40,450000000,1
# Tkanina zmienia wierzchołki co klatkę, a człon leci jako drugi statek.
photograph spadochron 2,80,-60,2 --rakieta orlik --czlon 3 --rozloz \
    --kadr 60,10,75,5,6
photograph czlon 40,1900,20,2 --ciag --odrzuc --rakieta orlik \
    --kadr 0,10,170,3,0
