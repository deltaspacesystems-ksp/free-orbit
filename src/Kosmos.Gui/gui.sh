#!/bin/sh
# gui.sh <folder wyjściowy>: kompiluje gui.cpp z ImGui. libkosmosgui.a trafia
# do wersji wydanej, a libkosmosgui.so do Debug. Zmienna CXX
# podaje inny kompilator, na przykład dla iPhone'a.
# Bez wyjątków i RTTI biblioteka nie potrzebuje libstdc++ na komputerze
# gracza. shortcut: schowek działa tylko w samej grze; dopisać obsługę X11,
# gdy ktoś będzie chciał wklejać adresy z zewnątrz.
set -e
here=$(cd "$(dirname "$0")" && pwd)
imgui=$here/../../zewnetrzne/imgui
mkdir -p "$1"
cd "$1"
for file in "$here/gui.cpp" "$imgui"/imgui.cpp "$imgui"/imgui_draw.cpp \
    "$imgui"/imgui_tables.cpp "$imgui"/imgui_widgets.cpp
do
    ${CXX:-c++} -std=c++17 -O2 -fPIC -fvisibility=hidden -fno-exceptions -fno-rtti \
        -fno-threadsafe-statics -DNDEBUG -DIMGUI_DISABLE_OBSOLETE_FUNCTIONS \
        -DIMGUI_DISABLE_DEMO_WINDOWS -DIMGUI_DISABLE_DEBUG_TOOLS \
        -I "$imgui" -c "$file"
done
objects="gui.o imgui.o imgui_draw.o imgui_tables.o imgui_widgets.o"
rm -f libkosmosgui.a
ar rcs libkosmosgui.a $objects
${CXX:-c++} -shared -nostdlib++ -o libkosmosgui.so $objects -lm
