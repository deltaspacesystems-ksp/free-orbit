# Free Orbit

W kodzie gra nazywa się nadal `Kosmos` (przestrzenie nazw i projekty).

Symulator lotów kosmicznych w stylu KSP na własnym, niskopoziomowym silniku.
Uruchamianie, budowa i mody: `README.md`. Rozmowa z autorem po polsku.

## Stałe wymagania

- C# bez JIT: Release to NativeAOT. Żadnej refleksji ani ładowania DLL.
- DLL modów wykonuje tylko własny interpreter (`Kosmos.Core/Modding`), ten
  sam na każdym systemie. Nigdy nie oddawać ich systemowi.
- Zmiana w `Kosmos.Mods` zmienia układ zapisów gier z modami, więc podnosi
  `Protocol.Version`. `Engine.cs` i `Natives.Game.cs` zmieniać razem.
- Vulkan 1.3 przez własne wiązania. Na iPhonie (IPA) przez MoltenVK.
- iPhone'a budują tylko GitHub Actions (`.github/workflows/ios.yml`); na tym
  komputerze nie pobierać MoltenVK ani środowiska iOS.
- Systemy: Windows, Linux (AppImage), iPhone. `Kosmos.Core` nie zależy
  od systemu; nowy komputer to nowa implementacja `IWindow`.
- Fizyka to pełne n-body, bez stref wpływu. Światło też liczone z fizyki.
- Zawartość gry to dane w `mods/`. Gra podstawowa jest zwykłym modem.
- Stan zmienia się tylko przez `World`, stałym taktem i deterministycznie.
  To fundament gry w sieci, zapisów i skryptów.
- W fizyce nie używać metod `Quaternion` i `Vector3` z `System.Numerics`:
  liczą inaczej na procesorach z FMA i bez. Są `Vector3D` i `Turning`.
  Zamiast `Math.Sin`, `Pow` i podobnych jest `Portable`. Nie używać też
  `double.Lerp` ani `Vector256.Sum`.
- Dane z plików i z sieci są sprawdzane przy wejściu.
- `Game` nie woła `World.Apply` ani `Advance`, tylko `Session`: gra solo to
  `Host` bez gości. Każda zmiana wiadomości podnosi `Protocol.Version`.
- Po każdej zmianie: `dotnet run --project src/Kosmos.Windows -- --test`.
  Obraz sprawdzać przez `--proba` z README, nie przez otwieranie okna.
  Zmiana, która nie rusza fizyki, nie może zmienić odcisku świata.
- Te pary opisują te same bajty: `SceneData.cs` i `shaders/common.glsl`,
  `SkyLight.cs` i tabela nieba w `common.glsl` i `atmosphere.glsl`,
  `PassData` w `Renderer.Targets.cs` i `pass.glsl`, `SmokeTrail.Describe`
  i `smoke.glsl`, `Fleet.cs` i `rocketspace.glsl`, `WakeFlow.cs`
  i `plasma.glsl`, `Gui.cs`, `gui.cpp`
  i `gui.glsl`, `SurfaceMap.cs` i `narzedzia/kmap.py`,
  `RingSpot.cs` i `rings.glsl`, `Relief.cs` i `relief.glsl`,
  `Body.WildnessAt` i `wildnessAt` w `terrain.glsl`, `BuiltArea.cs`
  i `builtUp` w `common.glsl`, `Model.cs`, `bryla.py` i `models.glsl`,
  numery materiałów w `bryla.py` i `materials.glsl`, `ModelList.cs`
  i `models.glsl`, `Vertex` w `Chutes.cs` i `ModelVertex` w `models.glsl`,
  `RockField.cs` i `glazy.py`, `Flames.cs`
  i `plume.glsl`, `CloudField.cs`, `cloudfield.glsl` i `cumulus.py`,
  `SitePlan.cs`, `siteplan.glsl` i `canaveral.py`,
  `StarMap.cs`, `stars.glsl` i `niebo.py`, `Track.cs`
  i `muzyka.py`, `AsteroidBelt.cs` i `pas.py`, `Orbit.cs`, `Spin.cs`
  i `uklad.py` (pisze też `JplVectors.cs`), `Op` w `ModMethod.cs`
  i `EmitFor` w `Compiler.cs`, `PhoneApp.cs` i `main.m`. Zmieniać
  razem, a potem uruchomić `./shadery.ps1`.
- Obraz ma działać też na zintegrowanej karcie (Intel UHD 620). Po zmianie
  shaderów porównać czas w wierszu `OBRAZ` z czasem sprzed zmiany.

## Jak piszemy kod

Według "How do you write readable code?: 13 Principles" Petera Hurforda:
https://gist.github.com/peterhurford/3ad9f48071bd2665a8af
Poniżej wszystkie zasady, przełożone na ten projekt.

1. **Styl języka najpierw.** Konwencje C# firmy Microsoft, w shaderach GLSL
   ten sam układ co w istniejących plikach.
2. **Do 80 znaków w linii.** Dłuższe wyrażenie łam na przecinkach
   i operatorach. Dotyczy kodu, komentarzy i shaderów.
3. **Potok zamiast zagnieżdżania.** Kolejne kroki jako łańcuch LINQ albo
   metod, czytany od lewej do prawej, a nie `a(b(c(d)))`.
4. **Wyrównuj podobne linie,** gdy kilka przypisań stoi obok siebie.
5. **Nie powtarzaj się.** Drugi raz ten sam kod to sygnał na wspólną
   funkcję albo pętlę.
6. **Dokumentuj.** Publiczne typy i metody mają `///`: co robią, jednostki,
   zakresy, co znaczy wynik. Przy nieoczywistych przykład użycia.
7. **Nazwy tłumaczą się same.** `throttle`, nie `t`. Krótkie symbole tylko
   we wzorach, gdzie są przyjęte w fizyce, z opisem obok.
8. **Komentarz mówi dlaczego, kod mówi co.** Nie opisuj tego, co widać.
9. **Bez zmiennych na jeden raz,** jeśli łańcuch jest równie czytelny.
10. **Funkcja zamiast bloku z nagłówkiem w komentarzu.** Długą funkcję
    dziel na nazwane kroki.
11. **Styl funkcyjny, gdzie pasuje:** przekształcenia danych zamiast pętli
    dopisujących do listy. Wyjątek: gorące ścieżki bez alokacji.
12. **Sprawdź na kimś innym.** Jeśli bez tłumaczenia nie wiadomo, co kod
    robi, popraw kod albo dopisz komentarz.
13. **Refaktoryzuj, gdy znasz już cel,** małymi krokami i tylko przy
    przechodzących testach. Powtórzenie jest lepsze niż zła abstrakcja.

## Kolejność dalszych prac

1. Wersja dla graczy: AppImage sprawdzony na prawdziwej karcie graficznej
   (dotąd tylko na programowej, lavapipe).
2. iPhone: sprawdzić na prawdziwym telefonie szybkość, pamięć i dotyk.
3. Składanie własnych rakiet z części w grze. Człon z bocznymi rakietami na
   paliwo stałe liczy się dziś jako jeden, uśredniony silnik.
4. Samoloty: podwozie, stery, momenty sił.
5. Wiatr i prądy wewnątrz chmur.

Repozytorium git leży na dysku E, `.git` to plik ze ścieżką. Duże dane też
tylko na E: `E:/claude-projects/Kosmos-dane`.
