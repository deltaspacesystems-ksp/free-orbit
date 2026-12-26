@echo off
rem gui.cmd <folder wyjsciowy>: kompiluje gui.cpp z ImGui kompilatorem MSVC.
rem kosmosgui.lib trafia do wersji wydanej, a kosmosgui.dll do Debug.
setlocal
set "finder=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`"%finder%" -latest -products * ^
 -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 ^
 -property installationPath`) do set "studio=%%i"
if not defined studio echo gui.cmd: error: brak kompilatora MSVC& exit /b 1
call "%studio%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
if not exist "%~1" mkdir "%~1"
cd /d "%~1" || exit /b 1
set "imgui=%~dp0..\..\zewnetrzne\imgui"
cl /nologo /c /O2 /MT /GR- /EHs-c- /DNDEBUG /DIMGUI_DISABLE_OBSOLETE_FUNCTIONS ^
 /DIMGUI_DISABLE_WIN32_DEFAULT_IME_FUNCTIONS /DIMGUI_DISABLE_DEMO_WINDOWS ^
 /DIMGUI_DISABLE_DEBUG_TOOLS /utf-8 /I "%imgui%" "%~dp0gui.cpp" ^
 "%imgui%\imgui.cpp" "%imgui%\imgui_draw.cpp" ^
 "%imgui%\imgui_tables.cpp" "%imgui%\imgui_widgets.cpp" >gui.log ^
 || (type gui.log & exit /b 1)
set "objects=gui.obj imgui.obj imgui_draw.obj imgui_tables.obj"
set "objects=%objects% imgui_widgets.obj"
link /nologo /dll /out:kosmosgui.dll /implib:kosmosgui-import.lib ^
 %objects% user32.lib shell32.lib >gui.log || (type gui.log & exit /b 1)
lib /nologo /out:kosmosgui.lib %objects%
