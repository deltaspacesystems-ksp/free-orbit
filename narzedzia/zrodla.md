# Raptor 3, egzemplarz pokazany w sierpniu 2024 r.

[SpaceX, Starship][1] podaje dla rodziny Raptor średnicę 1,3 m,
wysokość 2,9 m, ciekły metan i ciekły tlen. Tabela [SpaceX][2]
dla wersji 3 podaje 1525 kg bez instalacji, 1720 kg z instalacją,
280 ton siły (2 745 862 N) i impuls właściwy 350 s. Nie przypisuję
tej wartości do konkretnego ciśnienia otoczenia.

W grze zostaje 3,10 m z mocowaniem i promień wylotu 0,65 m (szacunki).
Na [zdjęciu porównawczym][2] wysokość do szerokości wylotu to
ok. 810/358, wysokość osi dolnego pierścienia do wysokości 333/810.
Widać grafitowy półmat, chłodne srebro kołnierzy i ciemne przewody.
[Hala][3] i [stanowisko][4] pokazują bieg kolektora i spód głowicy.
Stop, rodzaj powłoki, chropowatość, wnętrze dyszy i niewidoczna
strona osprzętu są przybliżeniami. Model nie odwzorowuje oznakowania.

[1]: https://www.spacex.com/vehicles/starship?embed=true
[2]: https://danielmarin.naukas.com/files/2024/08/imagen-14.png
[3]: https://pbs.twimg.com/media/GUEhHSYbMAA8HAy.jpg
[4]: https://danielmarin.naukas.com/files/2024/08/GUEhKc9a0AA93nW-1536x1345.jpeg

## Kontrola proporcji 01d

Porównanie z przodu, lewy kadr zdjęcia [2] i Cycles, po 430 × 855 px.
Wysokość w osi 812 i 805 px. Szerokość płaszcza na wysokości y = 812,
tuż nad podstawą, wynosi 353 i 344 px (próg jasności 130/255).
Błąd stosunku szerokości do wysokości to 1,7%. Środek pierścienia
nad dzwonem wypada na y ≈ 508 i 504. Licząc od dołu, 333/812 wobec
331/805 daje ok. 0,3% różnicy. Dokładność odczytu to kilka pikseli.
Pokrywy i armatura są prostsze niż na zdjęciu, połysk bardziej równy,
a na płaszczu brakuje miejscowych otarć. Zdjęcie nie określa geometrii
tyłu ani przebiegu kanałów wewnątrz odlewu.

## Raptor 3, kontrola profilu 02

Ponownie porównałem [widok z przodu][2], [widok z dołu][3] i [bok][4].
Na wszystkich widać półmatowy, gładki płaszcz. Na ujęciu ze stanowiska
widać dwa cienkie obwody pod kolektorem, na zdjęciu z hali także skośną
pokrywę przy pompie. Przebarwienia cieplne i śladowy osad wewnątrz,
szron przy króćcu, ślady toczenia i liczba kanałów (256) są szacunkami
artystycznymi. Zdjęcia nie pokazują wnętrza ani stanu po schłodzeniu.
Szron jest częścią mapy, niezależną od temperatury symulacji.

Próg jasności 130/255 jak w 01d. Wysokości w osi 812 i 804 px.
Przekroje leżą na tej samej części wysokości, licząc od dołu.
Wiersze zdjęcia [2] po kadrowaniu do 430 × 855 px, szerokości w px.
Błąd to 100 × (szerokość modelu × 812 / szerokość zdjęciowa / 804 − 1).

| y | Zdjęcie | Cycles | Błąd proporcji |
|---|--------:|-------:|---------------:|
| 812 | 353 | 344 | −1,58% |
| 780 | 347 | 338 | −1,62% |
| 740 | 331 | 324 | −1,14% |
| 700 | 312 | 308 | −0,30% |
| 660 | 290 | 286 | −0,40% |
| 620 | 264 | 261 | −0,15% |
| 580 | 235 | 232 | −0,29% |
| 550 | 209 | 208 | +0,51% |
| 530 | 194 | 192 | −0,05% |

Odczyt obrysu zależy od światła i perspektywy. W modelu kołnierze
odbijają światło bardziej równomiernie, a odlew rozdzielacza ma
prostsze krawędzie. Tylna armatura pozostaje przybliżeniem.

## 03. Księżyc

- [NASA, Moon Fact Sheet][mf]. Promień średni 1737,4 km, masa
  7,346 × 10²² kg, przyspieszenie 1,62 m/s², albedo geometryczne 0,12.
- [NASA, The Once and Future Moon][al]. Morza mają albedo 0,07–0,10,
  wyżyny 0,11–0,18. Drobiny skał i pył pokrywają ciemne bazalty mórz.
- [Clementine UVVIS][uv], plik `cl_4040/document/volinfo.htm`,
  rozdział o normalizacji fotometrycznej. Dla 415 i 750 nm
  odpowiednio b₀ = 2,31 i 1,60, h = 0,062 i 0,054, g₁ = −0,222
  i −0,218, g₂ = 0,39 i 0,40, udział obu składowych po 0,5.
- [LRO, widok ukośny][ty] i [zbliżenie][cp]. Tycho ma 85 km średnicy,
  masyw w środku ma 15 km szerokości i ponad 2 km wysokości nad dnem.
  Jasne zbocza mocno odcinają się od cienia. W [pełni][fm] widać
  przede wszystkim jasne smugi wyrzuconego materiału na ciemnych morzach.

[mf]: https://nssdc.gsfc.nasa.gov/planetary/factsheet/moonfact.html
[al]: https://www.nasa.gov/pdf/143711main_Once.and.Future.Moon.pdf
[uv]: https://planetarydata.jpl.nasa.gov/img/data/clem1-l-u-5-dim-uvvis-v1.0/
[ty]: https://science.nasa.gov/resource/tycho-crater-oblique-view/
[cp]: https://science.nasa.gov/resource/tycho-craters-central-peak-on-the-moon/
[fm]: https://commons.wikimedia.org/wiki/File:FullMoon2010.jpg

Współczynniki zieleni w grze są przybliżeniem między filtrami sondy.
Dwa płaty Henyeya i Greensteina i zanik cieni ziaren dają wartość
względem pełni. Wielomian podziału na odbicie Lamberta i Lommela-Seeligera
zatrzymuję na 75° (oszacowanie poza głównym zakresem obserwacji).
Kompensacja półtonów i lokalny kontrast mapy są doborem wizualnym.
Gra korzysta z istniejących map, bez danych ze zdjęcia porównawczego.

Pełnia z 384 400 km, próbna kamera 0,62°, 3° W i 6° S, obrót kadru
o 14° w prawo. Po lewej kadr Gregory'ego H. Revery, 22 X 2010,
[CC BY-SA 3.0][cc]. Porównanie na tej samej licencji.
Odległości środków kraterów względem średnicy tarczy (ok. 776 px).
Odczyt ręczny z dokładnością około 2 px, bez odtwarzania efemerydy zdjęcia.

| Od Tycho do | Zdjęcie | Gra | Różnica względna |
| --- | ---: | ---: | ---: |
| Kopernika | 0,448 | 0,450 | +0,46% |
| Platona | 0,727 | 0,730 | +0,38% |
| Arystarcha | 0,603 | 0,604 | +0,16% |

Średnia zieleni wewnątrz 94% promienia to 91/255 na fotografii
i 119/255 w grze. Ekspozycje są różne. W grze wyżyny są jaśniejsze,
promienie Tycho mniej wyraźne, a przy krawędzi widać drobne schodki.
Nie ma lustrzanego połysku. Wewnątrz tarczy zniknęły czarne punkty
wynikające z błędu precyzji obliczania wysokości z odległości Ziemi.

[cc]: https://creativecommons.org/licenses/by-sa/3.0/

### Tycho z orbity, etap 03a

Według [NASA, LRO NAC][cp] środek leży na 43,37° S i 11,32° W.
Od dna do wału jest ok. 4,7 km, do szczytu ok. 2 km. NASA podaje
średnicę ok. 82 km [w opisie masywu][cp] i ok. 85 km [w opisie
krateru][ty]. Zachowano mapę wysokości gry. Kratery poniżej jej
rozdzielczości są syntetyczne. Szerokość pasów 4070 m w rzucie na oś,
mieszanie, wzmocnienie kontrastu i ekspozycja to dobór wizualny.

Porównanie z [ukośnym zdjęciem LRO][ty], po 952 × 717 px.
Szacowany kierunek na zachód, kamera 10,8° nad płaszczyzną styczną
przy celu, odległość 148 km, pionowe pole 17° przed kadrowaniem.
Próba 0,0,90,1,40,0.79. Oświetlenie dobrane w przybliżeniu po cieniach.
Kamera pomiarowa nie wchodzi do gry.

| Stosunek w kadrze | LRO | Gra | Błąd względny |
| --- | ---: | ---: | ---: |
| Mediana wysokości pasa nieba do wysokości | 121/717 | 121/717 | 0% |
| Od góry do szczytu względem wysokości | 340/717 | 350/717 | +2,9% |
| Szerokość jasnego masywu do szerokości | 266/952 | 226/952 | −15% |

Niebo liczono do pierwszego piksela jaśniejszego od 45/255.
Szczyt i podstawę odczytano ręcznie z niepewnością ok. 10 px.
Na zdjęciu widać ostrzejsze żebra masywu i ciemniejszy przedni wał.
W grze zbocza są gładsze, a cień z tyłu szczytu jest dłuższy.
Oba obrazy są szare, bez połysku. Średnia jasność wierszy 250–469
wynosi 124/255 na zdjęciu i 135/255 w grze.

Morze Spokoju, odległość 18 km, obrót 90°, wzniesienie 67°, Słońce
0,65 w próbie. Po odjęciu rozmycia Gaussa o promieniu 6 px największa
korelacja pozioma przy przesunięciu o 8 km spadła z 0,152 do 0,017.
Pomiar uwzględnia perspektywę płaskiego gruntu z tolerancją ±9 px.
Wciąż można rozpoznać podobne pary kraterów w różnych ułożeniach.

### Morze Spokoju przy niskim Słońcu, etap 03b

[Plan lotu Apollo 11][sp4029] zakładał wysokość Słońca 10,8°.
[Raport NASA][ap11rap] opisuje odcienie od ciemnej szarości do prawie
białej w kierunku przeciwnym do Słońca i głazy do ok. 0,61 m (2 stóp)
w polu widzenia załogi. Na [zdjęciu LRO][ap11lro] wykonanym przy Słońcu
o 28° wyżej niż poprzednio cienie są krótsze. Na [drugim ujęciu][ap11pad]
wokół lądownika widać jasny grunt. W grze baza ma inny układ i skalę.

[sp4029]: https://www.nasa.gov/wp-content/uploads/static/history/SP-4029.pdf
[ap11rap]:
//nasa.gov/wp-content/uploads/static/history/alsj/a11/A11_PAOMissionReport.html
[ap11lro]: https://science.nasa.gov/photojournal/apollo-11-second-look/
[ap11pad]: https://science.nasa.gov/resource/apollo-11-landing-site/

Porównanie z [panoramą z okna Eagle][a11pan] (Neil Armstrong, Apollo 11,
NASA). W grze kamera próbna 144 m na południe od platformy, obrót 235°,
wzniesienie 11°, pole pionowe 52°, odległość od celu 6 m. Sinus wysokości
Słońca 0,20 (11,54°). Kierunek i kadrowanie dobrano wzrokowo. Parametry
ekspozycji i wielkość grudek są szacunkowe. Pył widać w skupiskach
centymetrowych, pojedyncze ziarna pozostają poniżej rozdzielczości.

[a11pan]: https://apod.nasa.gov/apod/ap240720.html

Oba wycinki mają 1025 × 461 px. Mediany jasności w skali 0–255,
wiersze 85–224, kolumny 160–399 i 640–879. Wysokość nieba do pierwszego
piksela powyżej 45/255 służy wyłącznie do ustawienia kadru.

| Stosunek | Zdjęcie | Gra | Różnica względna |
| --- | ---: | ---: | ---: |
| Pas nieba do wysokości | 53/461 | 53/461 | 0% |
| Jasność po lewej do pełnej skali | 115/255 | 118/255 | +2,6% |
| Jasność po prawej do pełnej skali | 162/255 | 157/255 | −3,1% |
| Prawa strona do lewej | 1,409 | 1,331 | −5,5% |

W grze jaśniejsze są pojedyncze wały nad horyzontem. Dalej od bazy
kratery są za gęste. Zdjęcie pokazuje więcej drobnych odłamków i większy
kontrast w zagłębieniach. Głazy w grze są większe, miejscami zbyt
zaokrąglone i cieplejsze od pyłu. Oba podłoża są matowe. W kadrze gry
cień budowli przecina lewą stronę, na zdjęciu widać części lądownika.
Nie ma wspólnych głazów, których położenie można by zmierzyć.

### Kratery wokół bazy na Morzu Spokoju, etap 03c

Na [panoramie NASA][a11pan] szeroka, płytka misa z prawej ma ok. 12 m
średnicy według [opisu NASA][opis03c]. Na zdjęciu [LRO][ap11lro]
odcinek 200 m zajmuje ok. 166 z 800 px. Średnicę Little West szacuję
z tego obrazu na ok. 38 m (32 px), z niepewnością kilku metrów.
[Inne oświetlenie][ap11pad] pokazuje jasny wyrzut i ciemne dna.
Na zdjęciach nie ma placu gry. Promień 170 m pochodzi z danych bazy.
Stopień zasypania kraterów i zasięg niwelacji to szacunki wizualne.
Położenie małych kraterów jest proceduralne, nie odtwarza mapy Apollo.

[opis03c]: https://apod.nasa.gov/apod/ap120830.html

Porównanie z oknem Eagle jak w 03b. Ten sam kierunek i światło.
Kadr gry 1320 × 594 px od (130, 83), zmniejszony do 1025 × 461 px.
Wysokość nieba dopasowana kadrowaniem. Mediany z tych samych pól
co w 03b opisują jasność obrazu po ekspozycji, nie albedo.

| Stosunek | Zdjęcie | Gra | Różnica względna |
| --- | ---: | ---: | ---: |
| Pas nieba do wysokości | 53/461 | 53/461 | 0% |
| Jasność po lewej do pełnej skali | 115/255 | 116/255 | +0,87% |
| Jasność po prawej do pełnej skali | 162/255 | 162/255 | 0% |
| Prawa strona do lewej | 1,409 | 1,397 | −0,86% |

Na zdjęciu widać drobniejsze ostre odłamki, większe zagłębienie w środku
i elementy lądownika przy krawędziach. W grze sylwetki głazów są bardziej
obłe, na lewo pada cień budowli. Obie powierzchnie matowe, szare.
Ułożenie głazów jest inne. Zgodność jasności nie mierzy zgodności
kształtu ani położenia kraterów.

Próba 90,60,650,0 przy sinusie wysokości Słońca 0,18 i 0,76.
Po odjęciu rozmycia Gaussa o promieniu 3 px zmierzono największą
korelację poziomą z poprawką na perspektywę i tolerancją ±4 px.
Dla 30 m spadła z 0,042 do 0,011 i z 0,067 do 0,037.
Dla 240 m spadła z 0,011 do 0,001 i z 0,022 do 0,005.
Pomiar obejmuje także zabudowania. Wzór drobnych warstw wraca
po 24 km w płaszczyźnie mapy, największa warstwa nadal zmienia układ.
