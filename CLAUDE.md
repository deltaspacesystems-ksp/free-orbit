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
- Systemy: Windows, Linux (AppImage), potem iPhone. `Kosmos.Core` nie zależy
  od systemu; nowy komputer to nowa implementacja `IWindow`.
- Fizyka to pełne n-body, bez stref wpływu. Światło też liczone z fizyki.
- Zawartość gry to dane w `mods/`. Gra podstawowa jest zwykłym modem.
- Stan zmienia się tylko przez `World`, stałym taktem i deterministycznie.
  To fundament gry w sieci, zapisów i skryptów.
- W fizyce nie używać metod `Quaternion` i `Vector3` z `System.Numerics`:
  liczą inaczej na procesorach z FMA i bez. Są `Vector3D` i `Turning`.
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
  `RingSpot.cs` i `rings.glsl`. Zmieniać razem, a potem uruchomić `./shadery.ps1`.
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
2. Prawdziwy teren z map wysokości NASA: najpierw Księżyc, potem Mars
   i Ziemia. Lądowanie na terenie, obrót planet. Mapa Księżyca to LDEM_64
   z https://imbrium.mit.edu/DATA/LOLA_GDR/CYLINDRICAL/IMG/ : 23040 x 11520
   liczb int16 little-endian, 0,5 m na jednostkę względem 1737,4 km, wiersze
   od bieguna północnego, kolumny od południka 0 na wschód.
3. Rakiety z części, człony, modele 3D i materiały PBR.
4. Samoloty: podwozie, stery, momenty sił.
5. Wersja na iPhone'a: okno, dotyk, budowanie IPA (wymaga macOS).
6. Skrypty modów przez interpreter. Wiatr i prądy wewnątrz chmur.
