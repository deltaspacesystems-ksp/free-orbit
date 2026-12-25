# Free Orbit

Symulator lotów kosmicznych na własnym silniku: C# i Vulkan 1.3, bez
bibliotek zewnętrznych i docelowo bez JIT (NativeAOT).

## Uruchamianie

Potrzebny jest .NET SDK 10. Pod Linuksem zamiast `Kosmos.Windows` wpisz
`Kosmos.Linux`.

```powershell
dotnet run --project src/Kosmos.Windows
```

Testy fizyki i modów, bez okna:

```powershell
dotnet run --project src/Kosmos.Windows -- --test
```

Po każdej zmianie w `shaders/`:

```powershell
./shadery.ps1
```

## Gra w sieci

W menu „Gra w sieci” jedna osoba zakłada grę, a reszta wpisuje jej adres.
Adres widać po założeniu i w pauzie. Wszyscy muszą mieć tę samą wersję gry
i te same mody.

- Gra używa portu TCP 24680. W sieci domowej wystarczy zgodzić się na pytanie
  zapory. Przez internet trzeba przekierować ten port na routerze gospodarza
  i podać adres routera.
- Czas płynie według najwolniejszego z życzeń graczy.
- Połączenie nie jest szyfrowane i nie ma hasła: kto zna adres i ma dostęp do
  portu, może wejść.

Serwer bez okna, z portem do wyboru:

```powershell
dotnet run --project src/Kosmos.Windows -- --serwer 24680
```

Gospodarz co takt rozsyła polecenia wszystkich graczy (`Turn`), a każdy
komputer liczy z nich ten sam świat. Co 2 s goście porównują go z migawką
gospodarza i w razie różnicy przyjmują jego wersję.

## Wersje bez JIT

Oba polecenia robią mały natywny program, który nie wymaga .NET.

Windows, z zainstalowanym kompilatorem C++ z Visual Studio:

```powershell
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src/Kosmos.Windows -c Release -r win-x64
```

Pierwsza linia jest potrzebna, bo skrypt Visual Studio szuka tam `vswhere`.

Linux, uruchomione pod Linuksem (wymagania na początku skryptu):

```sh
linux/appimage.sh
```

AppImage wymaga Vulkana 1.3, X11 albo XWayland i glibc 2.34 lub nowszego
(pilnuje tego `src/Kosmos.Linux/glibc.c`). Wersji na iPhone'a jeszcze nie ma.

## Budowa

| Gdzie | Co |
|---|---|
| `src/Kosmos.Core` | cała gra: fizyka, mody, kamera, HUD, testy |
| `src/Kosmos.Core/Network` | gra w sieci: gospodarz, gość i serwer |
| `src/Kosmos.Core/Rendering` | rysowanie przez Vulkana |
| `src/Kosmos.Core/Vulkan` | własne wiązania Vulkana |
| `src/Kosmos.Core/Desktop` | pętla gry i klawisze, wspólne dla komputerów |
| `src/Kosmos.Windows`, `src/Kosmos.Linux` | samo okno danego systemu |
| `shaders` | GLSL i skompilowane `.spv`, wbudowywane w plik gry |
| `mods/core` | gra podstawowa, ładowana tą samą drogą co mody |
| `linux` | budowanie AppImage |

Fizyka (`NBody.cs`) to pełne n-body: wszystkie ciała przyciągają się nawzajem,
a statek przyciągają wszystkie naraz. Całkowanie to Runge-Kutta 4. rzędu na
`double`, z krokiem dobieranym do najszybszego ruchu. „Ciało odniesienia"
służy tylko ekranowi, kamerze i autopilotowi.

## Obraz

Klatka powstaje w przebiegach (`Renderer.Targets.cs`), a każdy to jeden
shader:

| Shader | Co robi |
|---|---|
| `shadow.frag` | mapa cieni, które chmury rzucają na grunt i powietrze |
| `volume.frag` | chmury, dym i powietrze w połowie rozdzielczości |
| `smooth.frag` | łączy je z poprzednimi klatkami i usuwa szum |
| `scene.frag` | grunt, rakieta, płomień i gwiazdy |
| `glow.frag` | poświata wokół jasnych miejsc |
| `screen.frag` | wyostrzenie i kolory jak na filmie |

Rozdzielczość dobiera się sama do szybkości karty. Wiersz `OBRAZ` w grze
pokazuje jej bieżący ułamek i czas pracy karty nad klatką.

Płomień (`Plume.cs`) liczy się z ciśnień: przy gruncie jest wąski, w próżni
szeroki, a po uderzeniu w grunt rozlewa się na boki. Dym (`SmokeTrail.cs`)
hamuje w powietrzu, płynie z wiatrem i też kładzie się na gruncie. To tylko
obraz: `World` nic o nim nie wie.

## API silnika

`World` to cały stan gry bez grafiki. Gra, serwer i testy używają tylko jego,
a w przyszłości także skrypty.

```csharp
var world = new World(Content.Load("mods"));
Craft ship = world.Spawn("jaskolka", body: 1);

world.Touchdown += craft => Console.WriteLine(craft.Crashed);
world.Apply(ship.Id, new CraftInput(Steer: default, Throttle: 1));
world.Advance();                    // jeden takt: 0,02 s razy world.Warp

byte[] snapshot = world.Save();     // zapis gry albo pakiet dla klienta
World copy = World.Load(world.Content, snapshot);
```

- `body` to numer w `world.System.Bodies`.
- `Load` wymaga tych samych modów, z którymi powstał zapis.
- Te same wejścia dają co do bitu ten sam świat. Sprawdzone w Windows
  i Linuksie na jednym komputerze, z JIT i bez, także bez rozkazów AVX.
  Innych procesorów i iPhone'a nie sprawdzono, a `Math.Sin` i podobne zależą
  od systemu, więc gra w sieci powinna mieć jeden serwer, który rozsyła
  migawki. Do porównania służy odcisk, który wypisują testy.

## Mody

Mod to folder w `mods/` obok pliku gry, a przy `dotnet run` w tym projekcie.
Pod Linuksem działa też `~/.local/share/kosmos/mods`; dla AppImage to jedyne
miejsce.

```
mods/moj-mod/
  mod.json
  bodies/nova.json      <- nazwa jak w core: zmienia tylko podane pola
  bodies/mini.json      <- nowa nazwa: nowe ciało
  rockets/ciezka.json
```

`mod.json`:

```json
{ "format": 1, "name": "Mój mod", "version": "1.0" }
```

`bodies/nova.json`, które tylko zagęszcza atmosferę:

```json
{ "atmosphere": { "density": 2.5 } }
```

- Pełną listę pól z opisami mają pliki w `mods/core`. Komentarze `//`
  i przecinki na końcu są dozwolone.
- Mody ładują się alfabetycznie po `core`, późniejszy wygrywa.
- Mod z błędem jest pomijany w całości, a powód widać na ekranie. Literówka
  w nazwie pola też jest błędem.
- `format` rośnie tylko przy zmianach, które psują stare mody.
- Chmurami steruje `clouds` (`cirrus` to cienkie smugi wysoko nad resztą),
  wiatrem `atmosphere.wind`, granatem zmierzchu `atmosphere.ozone`, a siłą
  nośną `wingArea` (przykład w `rockets/jaskolka.json`).
- `orbit` to położenie startowe. Dalej ciało prowadzi grawitacja, więc zbyt
  ciasny układ może się rozpaść.
- Mody z kodem C# (DLL) nie są możliwe: bez JIT nie da się ich wczytać.
  Skrypty wymagają interpretera, którego jeszcze nie ma.

## Źródła danych

Mapy w `mods/core/maps` powstały z danych publicznych, przeliczonych przez
`narzedzia/mapy.py`:

- kolory Ziemi: NASA Earth Observatory, Blue Marble Next Generation,
- światła miast: NASA Earth Observatory, Black Marble 2016,
- wysokości Ziemi: NOAA NCEI, ETOPO 2022,
- kolory Księżyca: NASA Scientific Visualization Studio, CGI Moon Kit (LROC),
- wysokości Księżyca: NASA, LOLA, LDEM_64.

NASA i NOAA nie są związane z tą grą ani jej nie popierają.

Pismo to JetBrains Mono na licencji SIL OFL 1.1, której treść jest
w `shaders/jetbrains-mono.LICENSE.txt`.

Kod gry nie ma na razie licencji: wszystkie prawa zastrzeżone.
