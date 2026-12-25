#!/bin/sh
# Buduje build/FreeOrbit-x86_64.AppImage. Uruchamiać pod Linuksem, bo NativeAOT
# nie kompiluje programów dla Linuksa z Windows.
#
# Potrzebne: .NET SDK 10, clang, mksquashfs (squashfs-tools) i plik
# runtime-x86_64 ze strony https://github.com/AppImage/type2-runtime/releases
# w folderze build/ albo wskazany przez zmienną APPIMAGE_RUNTIME.
#
# Gotowy plik działa na systemach z glibc nie starszym niż na komputerze, na
# którym powstał, więc wersję dla graczy budować na starszej dystrybucji.
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
build=${KOSMOS_BUILD:-$root/build}
runtime=${APPIMAGE_RUNTIME:-$build/runtime-x86_64}
app=$build/AppDir
image=$build/FreeOrbit-x86_64.AppImage

if [ ! -f "$runtime" ]; then
    echo "Brak $runtime, patrz początek tego skryptu." >&2
    exit 1
fi

publish_game() {
    dotnet publish "$root/src/Kosmos.Linux" \
        --configuration Release \
        --runtime linux-x64 \
        --artifacts-path "$build/artifacts" \
        --output "$app/usr/bin"
    # Symbole do debugowania są większe niż cała gra.
    find "$app/usr/bin" \( -name '*.dbg' -o -name '*.pdb' \) -delete
}

add_metadata() {
    cp "$root/linux/kosmos.desktop" "$root/linux/kosmos.svg" "$app/"
    ln -s kosmos.svg "$app/.DirIcon"
    ln -s usr/bin/FreeOrbit "$app/AppRun"
}

# AppImage to program montujący i obraz squashfs, sklejone w jeden plik.
pack() {
    mksquashfs "$app" "$build/app.squashfs" \
        -root-owned -noappend -comp zstd -quiet
    cat "$runtime" "$build/app.squashfs" > "$image"
    rm "$build/app.squashfs"
    chmod +x "$image"
}

rm -rf "$app"
mkdir -p "$app/usr/bin"
publish_game
add_metadata
pack
echo "Gotowe: $image"
