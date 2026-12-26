# Free Orbit

Symulator lotów kosmicznych na własnym silniku: C# i Vulkan 1.3, bez
bibliotek zewnętrznych i docelowo bez JIT (NativeAOT).

## Uruchamianie

Potrzebny jest .NET SDK 10. Pod Linuksem zamiast `Kosmos.Windows` wpisz
`Kosmos.Linux`.

```powershell
dotnet run --project src/Kosmos.Windows
```

Testy fizyki i modów, bez okna. Z nazwą grupy, na przykład `--test lot`,
sprawdzają tylko ją; zła nazwa wypisuje wszystkie:

```powershell
dotnet run --project src/Kosmos.Windows -- --test
```

Szybki podgląd obrazu, bez okna na ekranie (`--ukryte`): gra ustawia statek
na 72 km z prędkością 7000 m/s i nosem 70° od kierunku lotu, zapisuje po
jednym obrazie na `--kadr` (obrót kamery, wzniesienie, odległość w metrach,
sekundy lotu) i się zamyka. Czwarta liczba w `--proba` to pogoda, od 1
(bezchmurnie) do 7 (burza), piąta to numer platformy z menu, od 0, a szósta
to sinus wysokości Słońca (ujemny = noc). `--shadery` bierze shadery
z folderu, więc po ich zmianie wystarczy `./shadery.ps1`, bez budowania gry:

```powershell
dotnet run --project src/Kosmos.Windows -- --ukryte --shadery shaders --proba 72,7000,70 --kadr 180,10,150,5 --kadr 90,5,130,1 --zrzuty zrzuty
```

Po każdej zmianie w `shaders/`:

```powershell
./shadery.ps1
```

Dalsze przełączniki próby:

| Przełącznik | Co robi |
|---|---|
| `--rakieta husarz` | wybiera rakietę |
| `--czlon 2` | tyle członów już odpadło |
| `--rozloz` | panele, anteny i spadochrony są rozłożone |
| `--ciag` | leci na pełnym ciągu; bez tego nie ma paliwa |
| `--mapa 3` | mapa układu z tym ciałem na środku, -1 to statek |
| `--cel 4` | wybrane ciało, do którego leci |
| `--skala 1` | stała dokładność obrazu, 0.3 do 2 |
| `--dotyk` | przyrządy z telefonu na ekranie; działa też w grze |
| `--telefon` | zwykłe ustawienia takie jak na telefonie |
| `--pas 118` | tyle pikseli z boku zasłania wyspa z kamerą |
| `--ekran ustawienia` | pokazuje ten ekran albo `pauza` |
| `--ster 1` | trzymany ster pochylenia, -1 do 1 |
| `--odrzuc` | odrzuca człon przed pierwszym obrazem |
| `--obrot 2` | kamera obraca się o tyle stopni na klatkę |

Każdy build i każdy test zwiększa numer w `numer-budowania.txt`, który gra
pokazuje w menu.

## Sterowanie

| Klawisz | Co robi |
|---|---|
| W S A D Q E | obrót rakiety |
| Shift, Ctrl | więcej i mniej ciągu; Z pełny, X zero |
| Spacja | odrzuca pracujący człon |
| C | otwiera spadochrony (poniżej 250 m/s) |
| 1 2 3 | trzymanie nosa: w stronę ruchu, przeciw niemu, pionowo |
| , . | wolniejszy i szybszy czas |
| M, Tab | mapa układu, następne ciało na środku |
| F5, F9 | szybki zapis i powrót do niego |
| Esc | pauza |

Po najechaniu część rakiety dostaje obrys, a prawy przycisk otwiera jej menu.
Na iPhonie są drążek, suwak ciągu i przycisk członu, a gdy zostanie
ostatni człon, także spadochronu; dwa palce przybliżają, a przytrzymanie części to prawy przycisk. Dookoła wyspy z kamerą widać paliwo
i prąd; rysuje je gra, bo systemowa wyspa działa tylko, gdy gra jest w tle.
Można to wyłączyć w ustawieniach. Gdy gra muzyka z innego programu, wyspa jest
dla niego, a muzyka gry milknie.

## Ustawienia

Jakość ustawia naraz chmury, drzewa i cienie; każde można też zmienić osobno.
„Ostrość” dobiera się sama do szybkości karty. „Licznik klatek” pokazuje, ile
trwa każdy etap obrazu. Nowe ustawienie dopisuje się w `Option.cs`.

## Układ przyrządów

W pauzie „Ułóż przyrządy”: przeciągnij przyrząd tam, gdzie wolisz, a za prawy
dolny róg go powiększ. Układ zostaje w `%LOCALAPPDATA%\kosmos\uklad.json`,
a pod Linuksem w `~/.local/share/kosmos/uklad.json`.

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

To samo robi GitHub po każdej zmianie (`.github/workflows/windows.yml`), razem
z testami; gotowy folder jest na stronie przebiegu w części Artifacts.

Linux, uruchomione pod Linuksem (wymagania na początku skryptu):

```sh
linux/appimage.sh
```

AppImage wymaga Vulkana 1.3, X11 albo XWayland i glibc 2.34 lub nowszego
(pilnuje tego `src/Kosmos.Linux/glibc.c`).

iPhone i iPad z iOS 16 lub nowszym: plik IPA buduje GitHub po każdej zmianie
(`.github/workflows/ios.yml`). Jest do pobrania po zalogowaniu na stronie
przebiegu w zakładce Actions, w części Artifacts. Nie ma podpisu Apple, więc
wgrywa się go programem, który podpisuje własnym Apple ID, na przykład
AltStore albo Sideloadly. LiveContainer, AltStore i SideStore pobierają
najnowszą wersję same, gdy doda się w nich źródło:

```
https://github.com/deltaspacesystems-ksp/free-orbit/releases/download/iphone/source.json
```

Na Macu z Xcode i MoltenVK plik IPA robi:

```sh
sh src/Kosmos.Phone/zbuduj.sh iphoneos folder-z-MoltenVK wynik
```

Mody wrzuca się na telefonie w aplikacji Pliki do folderu Free Orbit/mods.

## Budowa

| Gdzie | Co |
|---|---|
| `src/Kosmos.Core` | cała gra: fizyka, mody, kamera, HUD, testy |
| `src/Kosmos.Core/Network` | gra w sieci: gospodarz, gość i serwer |
| `src/Kosmos.Core/Modding` | interpreter modów w C# |
| `src/Kosmos.Mods` | `FreeOrbit.Api.dll`: to, co widzą mody |
| `src/Kosmos.TestMod`, `src/Kosmos.BadMod` | mody do testów |
| `przyklady` | przykładowy mod z kodem |
| `src/Kosmos.Core/Rendering` | rysowanie przez Vulkana |
| `src/Kosmos.Core/Vulkan` | własne wiązania Vulkana |
| `src/Kosmos.Core/Desktop` | pętla gry i klawisze, wspólne dla komputerów |
| `src/Kosmos.Windows`, `src/Kosmos.Linux` | samo okno danego systemu |
| `src/Kosmos.Phone` | iPhone: okno, dźwięk i budowanie IPA |
| `narzedzia` | przeliczanie map, orbit, nieba, muzyki i modeli |
| `shaders` | GLSL i skompilowane `.spv`, wbudowywane w plik gry |
| `mods/core` | gra podstawowa, ładowana tą samą drogą co mody |
| `linux` | budowanie AppImage |

Fizyka (`NBody.cs`) to pełne n-body: wszystkie ciała przyciągają się nawzajem,
a statek przyciągają wszystkie naraz. Całkowanie to Runge-Kutta 4. rzędu na
`double`, z krokiem dobieranym do najszybszego ruchu. „Ciało odniesienia"
służy tylko ekranowi, kamerze i autopilotowi.

Zderzenia (`Contacts.cs`): kadłub to kapsuły (`Hull.cs`), a budynki, głazy
i inne statki stawiają mu opór. Zbyt mocne uderzenie go niszczy. Ramiona wieży
tuż przy rakiecie są wyjątkiem, bo i tak odchylają się przy starcie.

Prąd (`Electricity.cs`) liczy się w woltach, amperach i watach: panele według
odległości i kąta do Słońca, akumulator z napięciem zależnym od naładowania
i oporem wewnętrznym. Bez prądu statek nie słucha sterów.

## Obraz

Klatka powstaje w przebiegach (`Renderer.Targets.cs`), a każdy to jeden
shader:

| Shader | Co robi |
|---|---|
| `model.vert`, `model.frag` | części i budynki: siatki 3D z materiałami PBR |
| `shadow.frag` | mapa cieni, które chmury rzucają na grunt i powietrze |
| `volume.frag` | chmury, dym i powietrze w połowie rozdzielczości |
| `smooth.frag` | łączy je z poprzednimi klatkami i usuwa szum |
| `scene.frag` | grunt, rakieta, płomień i gwiazdy |
| `glow.frag` | poświata wokół jasnych miejsc |
| `screen.frag` | wyostrzenie i kolory jak na filmie |

Rozdzielczość dobiera się sama do szybkości karty. Wiersz `OBRAZ`,
który wypisuje `--proba` (w grze jest w menu), pokazuje jej bieżący ułamek i czas pracy karty nad klatką.

Teren z bliska (`Relief.cs`, `relief.glsl`) dokłada do map kratery, skały
i fakturę gruntu, a głazy (`RockField.cs`) to osobne siatki.

Płomień (`Plume.cs`) liczy się z ciśnień: przy gruncie jest wąski, w próżni
szeroki, a po uderzeniu w grunt rozlewa się na boki. Dym (`SmokeTrail.cs`)
hamuje w powietrzu, płynie z wiatrem i też kładzie się na gruncie. To tylko
obraz: `World` nic o nim nie wie.

## API silnika

`World` to cały stan gry bez grafiki. Gra, serwer i testy używają tylko jego,
a mody z kodem sięgają do niego przez `FreeOrbit.Api`.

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
- Te same wejścia dają co do bitu ten sam świat na każdym systemie. Funkcje
  takie jak sinus liczy `Portable.cs`, bo systemowe różnią się na ostatnich
  bitach. Testy pilnują, że odcisk świata wszędzie jest ten sam.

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
  parts/  sites/  models/  maps/  music/  sky/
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
- Powietrze ciągnie każdą część osobno, więc rakieta ze statecznikami sama
  leci nosem do przodu, a goła potrafi się przewrócić. `dryCenter` to środek
  masy bez paliwa (0 podstawa, 1 czubek, zwykle 0.42), a `sideLimit` to siła
  z boku w niutonach, która łamie kadłub (zwykle 0,6 ciągu).
- `parts/` to części: `kind`, `model`, `length` i `radius` w metrach, `mass`
  i `fuel` w kilogramach, a dla silników `thrust`, `isp`, `exit` (promień
  wylotu), `nozzles` i `flame`. Prąd opisują `power` w watach (ujemne to
  zużycie), `volts`, `fuelRate` ogniwa i `halfLife` generatora. Wszystkie pola opisuje `Part.cs`.
- Rakieta to lista `parts` od dołu. `stage` mówi, z którym członem część
  odpada (0 = nigdy), `copies` i `ring` rozstawiają kopie wokół osi, a `up`
  wiesza część z boku na tej wysokości.
- `gimbal` to wychylenie dysz w stopniach, zwykle 5; to one skręcają rakietę
  pod ciągiem. `canopies` dzieli spadochron na czasze z liczonej tkaniny.
- Silniki `Booster` są na paliwo stałe: zapala je pierwszy ciąg i palą się
  do końca. `limit` przy części w rakiecie (0,05 do 1) osłabia jej ciąg na
  cały lot.
- Odrzucony człon leci dalej sam i pali się z ciągiem, który miał; boczne
  rakiety odpadają każda osobno. Statki zderzają się swoimi siatkami. Zostaje ich najwyżej 16, a przy
  przyspieszonym czasie te, które wpadają w powietrze, znikają.
- `sites/` to miejsca startu: ciało, szerokość, długość i lista `buildings`
  z położeniem w metrach na wschód i północ od środka platformy. Pola
  opisuje `Site.cs`. `plan` dokłada dokładny grunt z `sites/*.plan`:
  brzegi, drogi i lasy w kwadracie 52 km. Przylądek Canaveral razem
  z budynkami rysuje `narzedzia/canaveral.py` z prawdziwych współrzędnych;
  brzegi są obrysowane ręcznie z dokładnością do kilkuset metrów.
- Modele `.model` pisze `narzedzia/modele/bryla.py`, muzykę `.music`
  `narzedzia/muzyka.py`, niebo `.sky` `narzedzia/niebo.py`, a pas planetoid
  `.belt` `narzedzia/pas.py`. Kształty chmur `sky/*.clouds` hoduje
  `narzedzia/cumulus.py`: symulacja ciepłego, wilgotnego powietrza na
  karcie graficznej (PyTorch), około 10 minut.
- `orbit` to położenie startowe. Dalej ciało prowadzi grawitacja, więc zbyt
  ciasny układ może się rozpaść.

### Mody z kodem C#

Mod może mieć też kod: zwykłe pliki DLL w folderze `code/`. Gra nie oddaje
ich systemowi, tylko wykonuje własnym interpreterem. Dzięki temu ten sam plik
działa w Windows i Linuksie, a na iPhonie, gdzie wczytywanie DLL jest
zabronione, działa bez zmian.

Gotowy przykład jest w `przyklady/miekkie-ladowanie`:

```powershell
dotnet build przyklady/miekkie-ladowanie
```

Potem skopiuj cały ten folder do `mods/`. Najkrótszy mod wygląda tak:

```csharp
using FreeOrbit;

public sealed class FuelGauge : Mod
{
    public override void Tick()
    {
        foreach (Ship ship in Game.Ships)
            ship.Show("Paliwo", $"{ship.Fuel:F0} kg");
    }
}
```

- Mod kompiluje się z biblioteką `FreeOrbit.Api.dll`, która leży obok gry.
  Poza tym projektem dopisz do `dotnet build`
  `-p:FreeOrbitApi=pełna/ścieżka/FreeOrbit.Api.dll`. Wszystko, co mod może
  zrobić, opisuje `src/Kosmos.Mods/Api.cs`.
- `Tick` działa 50 razy na sekundę, tuż przed fizyką, u każdego gracza.
  Pola moda same trafiają do zapisu gry i do graczy w sieci.
- Losowość tylko z ziarnem: `new Random(7)`. Zegara, plików, sieci i wątków
  nie ma, bo każdy gracz musi policzyć to samo.
- Działa większość języka C#: klasy, struktury, rekordy, generyki, lambdy,
  `yield`, wyjątki, wzorce i LINQ. Nie ma `async`, `catch when`, `decimal`,
  `DateTime`, `unsafe`, `lock`, tablic `[,]` ani refleksji. Z biblioteki .NET
  jest to, co w `src/Kosmos.Mods/Bcl` i `Natives.cs`.
- Gra sprawdza kod moda przy starcie. Gdy mod używa czegoś, czego nie ma,
  zostaje pominięty, a menu mówi, czego dokładnie.
- Limit na takt to 400 tysięcy rozkazów i milion nowych wartości, a stan moda
  może zająć 64 KB. Mod, który przekroczy limit albo rzuci wyjątek, zostaje
  wyłączony, u wszystkich graczy w tym samym takcie.
- Kod może mieć do 8 modów naraz.

## Źródła danych

Orbity, obroty i masy: NASA/JPL Horizons, Small-Body Database i jądra NAIF
(pck00011, gm_de440), na dzień 1 lipca 2026. Testy porównują tor ciał
z wektorami JPL po 30 dniach. Położenia planetoid pasa: JPL SBDB.

Niebo: NASA/Goddard Space Flight Center Scientific Visualization Studio,
Deep Star Maps 2020, https://svs.gsfc.nasa.gov/4851. Gwiazdy z katalogów
Hipparcos-2, Tycho-2 i Gaia DR2 (ESA/Gaia/DPAC).

Mapy w `mods/core/maps` powstały z danych publicznych, przeliczonych przez
`narzedzia/mapy.py`:

- kolory Ziemi: NASA Earth Observatory, Blue Marble Next Generation,
- światła miast: NASA Earth Observatory, Black Marble 2016,
- wysokości Ziemi: NOAA NCEI, ETOPO 2022,
- kolory Księżyca: NASA Scientific Visualization Studio, CGI Moon Kit (LROC),
- wysokości Księżyca: NASA, LOLA, LDEM_64,
- pozostałe planety, księżyce i planetoidy: USGS Astrogeology Science Center
  (mozaiki z misji MESSENGER, Magellan, Viking, MGS, Voyager, Galileo,
  Cassini, Dawn, OSIRIS-REx i New Horizons),
- Jowisz: NASA/JPL/Space Science Institute, Cassini, PIA07782,
- Saturn, Uran i Neptun: Hubble, program OPAL (PI: A. Simon),
  https://archive.stsci.edu/hlsp/opal.

Chmury, mgły i burze innych planet mają wysokości i ilości z badań:

- Wenus: pokrywa 47,5-70 km, grubość optyczna około 30 (Pioneer Venus,
  Knollenberg i Hunten 1980; Venus Express),
- Mars: pas chmur lodowych od 10 S do 30 N w porze aphelium (MRO/CRISM);
  burza całej planety raz na 3-4 lata marsjańskie, w pełni grubość 10,8
  (NASA/JPL, Opportunity, czerwiec 2018); niebieski zachód od drobnego pyłu
  (NASA/JPL, Curiosity),
- Tytan: chmury metanowe na 5-15 km, zwykle poniżej 1% nieba (Cassini VIMS),
  oderwana mgła na 500 km (Cassini, 2005),
- Jowisz: pioruny przy biegunach, nie na równiku (Juno), wiatr 515 km/h na
  równiku (Webb),
- Saturn: wielka burza z 2010 roku na 35 N (Cassini, Fischer i in. 2011),
- Uran i Neptun: pioruny i Wielka Ciemna Plama (Voyager 2), ciemna plama
  Urana z 2006 roku (Hubble). Gdzie dokładnie biją tam pioruny, nie wiadomo.

Pogoda Ziemi (`ziemia.clouds`) to prawdziwe zdjęcia satelitarne: NASA
Goddard Space Flight Center, Reto Stöckli, Blue Marble: Clouds. Rodzaje chmur
zgaduje z nich `narzedzia/chmury.py`.

Mapa to nasz format KMAP, opisany w `narzedzia/kmap.py`: sześć ścian
sześcianu w osobno spakowanych kawałkach. Gra czyta tylko te, które są
potrzebne. Na karcie są mapy ośmiu ciał największych na ekranie, w tylu
szczegółach, ile widać, a dokładniejsze dochodzą w tle podczas zbliżania.
Mapy z pierwszej wersji formatu zamienia `python narzedzia/kmap.py stara
nowa`.

NASA i NOAA nie są związane z tą grą ani jej nie popierają.

Pismo to JetBrains Mono albo Inter, do wyboru w ustawieniach gry. Oba są na
licencji SIL OFL 1.1, której treść jest w `shaders/*.LICENSE.txt`.

Interfejs rysuje Dear ImGui 1.93.1 (licencja MIT) z `zewnetrzne/imgui`,
wkompilowany w grę. Budowa, także w Debug, wymaga więc kompilatora C++.

## Muzyka

Wszystkie utwory: Kevin MacLeod (https://incompetech.com), licencja Creative
Commons Uznanie autorstwa 4.0, https://creativecommons.org/licenses/by/4.0/:
„Clean Soul”, „Deep Haze”, „Dreams Become Real”, „Echoes of Time”, „Floating
Cities”, „Frozen Star”, „Impact Lento” i „Lightless Dawn”. Zmieniony jest tylko
format pliku. Gra pokazuje tytuł i autora, gdy utwór się zaczyna.

Na iPhonie Vulkana tłumaczy na Metal MoltenVK (Khronos Group, licencja
Apache 2.0).

Kod gry nie ma na razie licencji: wszystkie prawa zastrzeżone.
