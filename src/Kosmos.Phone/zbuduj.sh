#!/bin/sh
# zbuduj.sh <iphoneos|iphonesimulator|macosx> <folder z MoltenVK> <wynik>
# Składa Free Orbit.app, a dla telefonu także niepodpisany plik IPA.
# Dla macosx robi sam program do --proba, patrz powloka/proba.m.
# Działa tylko na macOS z Xcode i .NET 10. Podpis nadaje program, którym
# plik wgrywa się na telefon.
set -e
sdk=$1 molten=$2 out=$3
here=$(cd "$(dirname "$0")" && pwd)
root=$here/../..
oldest=16.0
case $sdk in
    iphoneos)
        rid=ios-arm64 target=arm64-apple-ios$oldest slice=ios-arm64 ;;
    iphonesimulator)
        rid=iossimulator-arm64 target=arm64-apple-ios$oldest-simulator
        slice=ios-arm64_x86_64-simulator ;;
    macosx)
        oldest=13.0
        rid=osx-arm64 target=arm64-apple-macos$oldest
        slice=macos-arm64_x86_64 ;;
    *)  echo "Nie znam systemu $sdk" >&2; exit 1 ;;
esac
mkdir -p "$out/biblioteki"
out=$(cd "$out" && pwd)
libraries=$out/biblioteki

CXX="xcrun -sdk $sdk clang++ -target $target" \
    sh "$root/src/Kosmos.Gui/gui.sh" "$libraries"
cp "$(find "$molten" -path "*$slice/libMoltenVK.a" | head -1)" "$libraries/"

dotnet publish "$here/Kosmos.Phone.csproj" -c Release -r $rid \
    -p:PhoneLibraries="$libraries" -p:AppleMinOSVersion=$oldest \
    -o "$out/biblioteka"

if [ "$sdk" = macosx ]
then
    xcrun clang -target $target -fobjc-arc -fmodules -Wall \
        "$here/powloka/proba.m" "$out/biblioteka/Kosmos.dylib" \
        -framework Foundation -framework QuartzCore \
        -Wl,-rpath,@executable_path -o "$out/biblioteka/proba"
    ln -sfn "$(cd "$root" && pwd)/mods" "$out/biblioteka/mods"
    exit
fi

app="$out/Payload/FreeOrbit.app"
rm -rf "$out/Payload"
mkdir -p "$app/Frameworks"
cp "$here/powloka/Info.plist" "$app/"
# Po numerze programy do wgrywania poznają, że jest nowsza wersja.
if [ -n "$APP_VERSION" ]
then
    plutil -replace CFBundleShortVersionString -string "$APP_VERSION" \
        "$app/Info.plist"
    plutil -replace CFBundleVersion -string "${APP_VERSION##*.}" \
        "$app/Info.plist"
fi
cp "$out/biblioteka/Kosmos.dylib" "$app/Frameworks/"
cp -R "$root/mods" "$app/mods"

# Rozmiary ikon z zaleceń Apple, wszystkie z jednego obrazu.
icon() {
    sips -z "$2" "$2" "$here/powloka/ikona.png" \
        --out "$app/$1.png" >/dev/null
}
icon Ikona@2x 120
icon Ikona@3x 180
icon Ikona@2x~ipad 152

xcrun -sdk "$sdk" clang -target $target -fobjc-arc -fmodules -O2 -Wall \
    "$here/powloka/main.m" "$app/Frameworks/Kosmos.dylib" \
    -framework UIKit -framework QuartzCore -framework AVFAudio \
    -Wl,-rpath,@executable_path/Frameworks -o "$app/FreeOrbit"

# Symulator i część programów do wgrywania chcą choćby podpisu bez nazwiska.
codesign --force --sign - "$app/Frameworks/Kosmos.dylib"
codesign --force --sign - "$app"

if [ "$sdk" = iphoneos ]
then
    cd "$out"
    rm -f FreeOrbit.ipa
    # Mapy, modele i muzyka są już spakowane.
    zip -qry -1 FreeOrbit.ipa Payload
fi
