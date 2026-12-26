"""Budynki i wyposażenie ziemskich kosmodromów.

  python narzedzia/modele/budynki.py [nazwy]

Zapisuje mods/core/models/*.model. Rozstawiają je pliki mods/core/sites.
Oś X modelu patrzy na wschód, Z na południe, a y = 0 to grunt.
"""
import sys

from bryla import *
from detale import *

BUDYNKI = {}
BETONOWY, JASNY_BETON, CIEMNY_BETON = "#A9A49A", "#C4C0B6", "#7F7B74"
RDZA, KRATA, ZOLTY = "#8A4B32", "#6E7378", "#D8A21E"
BLACHA_BIALA, BLACHA_SZARA, GRANAT = "#DEDFDD", "#A7ACB0", "#27405E"
SMOLA, KRESKI = "#4A4A4B", "#E9E8E2"


def budynek(function):
    """Zapamiętuje model pod nazwą funkcji, z myślnikami."""
    BUDYNKI[function.__name__.replace("_", "-")] = function
    return function


def razem(shapes):
    """Suma wielu brył naraz; dodawanie po jednej trwałoby długo."""
    shapes = list(shapes)
    result = object.__new__(Bryla)
    for name in ("points", "normals", "places", "colors", "materials",
                 "panels"):
        setattr(result, name, np.concatenate(
            [getattr(shape, name) for shape in shapes]))
    starts = np.cumsum([0] + [len(shape.points) for shape in shapes[:-1]])
    result.faces = np.concatenate(
        [shape.faces + start for shape, start in zip(shapes, starts)])
    return result


def blok(x, y, z, material=BETON, color=BETONOWY, faza=0.0, panels=(0, 0)):
    """Prostopadłościan stojący na y = 0."""
    return skrzynka((x, y, z), material, color, faza, panels).przesun(
        0, y / 2, 0)


def slup(r, h, material=STAL, color=STALOWY, boki=16):
    return tocz([(r, 0), (r, h), (0, h)], material, color, boki)


def kratownica(dol, gora, h, sekcje, grubosc, color=KRATA, material=FARBA,
               krzyz=True):
    """Wieża z kątowników o boku dol u podstawy i gora na szczycie."""
    def rog(i, k):
        half = (dol + (gora - dol) * i / sekcje) / 2
        x, z = ((-1, -1), (1, -1), (1, 1), (-1, 1))[k % 4]
        return x * half, h * i / sekcje, z * half

    parts = []
    for k in range(4):
        parts.append(pret(
            rog(0, k), rog(sekcje, k), 1.5 * grubosc, material, color))
        for i in range(sekcje):
            parts.append(pret(
                rog(i + 1, k), rog(i + 1, k + 1), grubosc, material, color))
            parts.append(pret(
                rog(i, k), rog(i + 1, k + 1), 0.7 * grubosc, material, color))
            if krzyz:
                parts.append(pret(
                    rog(i, k + 1), rog(i + 1, k), 0.7 * grubosc, material,
                    color))
    return razem(parts)


def porecz(points, h=1.1, color=ZOLTY, krok=2.0):
    """Barierka wzdłuż łamanej (x, y, z)."""
    parts = []
    for a, b in zip(points, points[1:]):
        a, b = np.array(a, float), np.array(b, float)
        for level in (0.55, 1.0):
            parts.append(pret(a + (0, h * level, 0), b + (0, h * level, 0),
                              0.05, FARBA, color))
        count = max(int(np.linalg.norm(b - a) / krok), 1)
        for t in np.linspace(0, 1, count + 1):
            p = a + (b - a) * t
            parts.append(pret(p, p + (0, h, 0), 0.05, FARBA, color))
    return razem(parts)


def barierki(x, z, y, **opcje):
    """Barierka dookoła prostokąta o połowach x, z na wysokości y."""
    return porecz([(-x, y, -z), (x, y, -z), (x, y, z), (-x, y, z),
                   (-x, y, -z)], **opcje)


def schody(w, h, bieg, color=KRATA):
    """Jeden bieg schodów w stronę +x."""
    count = max(int(h / 0.4), 2)
    parts = [skrzynka((bieg / count, 0.05, w), STAL, color).przesun(
        bieg * (i + 0.5) / count, h * (i + 1) / count, 0)
        for i in range(count)]
    for z in (-w / 2, w / 2):
        parts.append(pret((0, 0.05, z), (bieg, h, z), 0.14, FARBA, color))
        parts.append(pret(
            (0, 1.1, z), (bieg, h + 1.1, z), 0.05, FARBA, ZOLTY))
    return razem(parts)


def dach(x, z, y, wznios, material=BLACHA, color=BLACHA_SZARA, okap=0.5,
         szczyt=(BLACHA, BLACHA_BIALA)):
    """Dach dwuspadowy z kalenicą wzdłuż z, nad ścianami na wysokości y."""
    hx, hz = x / 2 + okap, z / 2 + okap
    drop = wznios * okap / (x / 2)
    parts = []
    for s in (-1, 1):
        top = [(0, y + wznios, -hz), (0, y + wznios, hz),
               (s * hx, y - drop, hz), (s * hx, y - drop, -hz)]
        low = [(p[0], p[1] - 0.25, p[2]) for p in top]
        face = (0, 1, 2, 3) if s > 0 else (3, 2, 1, 0)
        parts.append(wielokat(top, [face], material, color))
        parts.append(wielokat(low, [face[::-1]], material, color))
        parts.append(wielokat(
            top + low, [(2, 6, 7, 3) if s > 0 else (3, 7, 6, 2),
                        (1, 5, 6, 2) if s > 0 else (2, 6, 5, 1),
                        (3, 7, 4, 0) if s > 0 else (0, 4, 7, 3)],
            FARBA, SZARY))
    for s in (-1, 1):
        gable = [(-x / 2, y, s * z / 2), (x / 2, y, s * z / 2),
                 (0, y + wznios, s * z / 2)]
        parts.append(wielokat(
            gable, [(0, 1, 2) if s > 0 else (2, 1, 0)], *szczyt))
    return razem(parts)


def klimatyzator(s=1.0):
    fan = tocz([(0.55 * s, 0), (0.55 * s, 0.25 * s), (0.45 * s, 0.25 * s),
                (0.4 * s, 0.12 * s), (0, 0.1 * s)], FARBA, CIEMNY, 20)
    return blok(2.6 * s, 1.5 * s, 1.6 * s, FARBA, "#C9CBCA", 0.06, (0, 0.5)) \
        + fan.przesun(-0.65 * s, 1.5 * s, 0) \
        + fan.przesun(0.65 * s, 1.5 * s, 0)


def drzwi(w=1.2, h=2.2, color="#4C5B66"):
    """Drzwi z ościeżnicą na ścianie z = 0, patrzące na +z."""
    return blok(w + 0.24, h + 0.14, 0.12, FARBA, "#D0D0CC", 0.02) \
        + blok(w, h, 0.2, FARBA, color, 0.02) \
        + skrzynka((0.14, 0.05, 0.3), STAL, STALOWY).przesun(
            0.36 * w, 1.05, 0)


def wrota(w, h, skrzydla=4, color="#8D979E"):
    """Przesuwna brama hangaru na ścianie z = 0, patrząca na +z."""
    step = w / skrzydla
    leaves = [blok(step - 0.12, h, 0.35, BLACHA, color, 0.03).przesun(
        -w / 2 + step * (i + 0.5), 0, 0.2 if i % 2 else 0.5)
        for i in range(skrzydla)]
    frame = [blok(1.0, h + 1.2, 1.1, FARBA, ZOLTY, 0.05).przesun(
        s * (w / 2 + 0.5), 0, 0.3) for s in (-1, 1)]
    lintel = blok(w + 2, 1.2, 1.1, FARBA, ZOLTY, 0.05).przesun(0, h, 0.3)
    return razem(leaves + frame + [lintel])


def attyka(x, z, y, color=JASNY_BETON, h=0.9):
    """Murek wokół płaskiego dachu i jego pokrycie."""
    parts = [skrzynka((x, 0.1, z), ASFALT, "#6F6E6C").przesun(0, y, 0)]
    for s in (-1, 1):
        parts.append(blok(x + 0.3, h, 0.3, BETON, color, 0.04).przesun(
            0, y - 0.3, s * z / 2))
        parts.append(blok(0.3, h, z + 0.3, BETON, color, 0.04).przesun(
            s * x / 2, y - 0.3, 0))
    return razem(parts)


def lampa(r=0.18):
    return kula(r, LAMPA, "#FFE2B8", 12)


def czerwone(r=0.35):
    """Światło ostrzegawcze dla samolotów."""
    return slup(r * 0.6, 0.3, FARBA, CIEMNY, 10) \
        + kula(r, LAMPA, "#FF2A18", 14).przesun(0, 0.3 + r, 0)


# ---- wyrzutnie ----

def stol(bok, gruby, otwor, noga):
    """Stół startowy: góra na y = 0, rusztowany otwór i uchwyty."""
    side = (bok - otwor) / 2
    parts = []
    for turn in range(4):
        parts.append(skrzynka(
            (bok - side, gruby, side), STAL, "#74777A", 0.12, (2, 0)
        ).przesun(-side / 2, -gruby / 2, (otwor + side) / 2)
            .obroc("y", 90 * turn))
    # Ruszt nad otworem, żeby stanęła na nim także mała rakieta.
    for i in np.linspace(-0.5, 0.5, 7):
        if abs(i) == 0.5:
            continue
        for turn in (0, 90):
            parts.append(skrzynka(
                (0.16, 0.5, otwor), STAL, "#5C4A40").przesun(
                    i * otwor, -0.27, 0).obroc("y", turn))
    parts.append(tocz(
        [(1.15, -0.5), (1.35, -0.5), (1.35, 0), (1.15, 0), (1.15, -0.5)],
        STAL, "#54443B", 48))
    clamp = blok(0.5, 0.55, 0.9, FARBA, ZOLTY, 0.05) \
        + skrzynka((0.3, 0.3, 0.8), STAL, STALOWY, 0.04).przesun(0, 0.6, -0.3)
    parts.append(clamp.przesun(0, 0, 3.0).wokol(4, 45))
    for x in (-1, 1):
        for z in (-1, 1):
            place = (x * (bok / 2 - 1.4), -gruby - noga,
                     z * (bok / 2 - 1.4))
            parts.append(blok(2, noga, 2, BETON, CIEMNY_BETON, 0.1).przesun(
                *place))
    parts.append(barierki(bok / 2 - 0.15, bok / 2 - 0.15, 0))
    pipes = [przewod(
        [(bok / 2 - 2, -gruby - 0.4, z), (bok / 2 + 1, -gruby - 0.5, z),
         (bok / 2 + 2, -gruby - noga + 0.6, z),
         (bok / 2 + 7, -gruby - noga + 0.5, z)], 0.22, STAL, STALOWY)
        for z in (-3, -2, 2.4)]
    return razem(parts + pipes)


@budynek
def wyrzutnia_duza():
    """Wzgórze z betonu z rowem na płomienie, rampą i stołem 18 m nad
    gruntem."""
    h, trench, half, deep = 12.0, 14.0, 52.0, 46.0
    slope = 14.0
    parts = []
    for s in (-1, 1):
        x0, x1, x2 = s * trench / 2, s * half, s * (half + slope)
        top = [(x0, h, -deep), (x1, h, -deep), (x1, h, deep), (x0, h, deep)]
        low = [(x0, 0, -deep - slope), (x2, 0, -deep - slope),
               (x2, 0, deep + slope), (x0, 0, deep + slope)]
        order = [(0, 3, 2, 1), (1, 2, 6, 5), (0, 1, 5, 4), (2, 3, 7, 6),
                 (0, 4, 7, 3)]
        if s < 0:
            order = [f[::-1] for f in order]
        parts.append(wielokat(
            top + low, order, BETON, JASNY_BETON, (8, 8)))
        parts.append(barierki(
            (half - trench / 2) / 2, deep - 0.5, h).przesun(
                s * (half + trench / 2) / 2, 0, 0))
        # Cegła ogniotrwała w rowie i torowisko dla ruchomej wieży.
        parts.append(skrzynka((0.3, h - 0.5, 60), CEGLA, "#8E7F70").przesun(
            s * (trench / 2 - 0.14), h / 2, 0))
        parts.append(skrzynka((1.2, 0.3, 80), STAL, "#6C6660").przesun(
            s * 20, h + 0.1, 0))
    # Odbijacz płomieni: garb na dnie rowu.
    ridge = [(-9, 0.05), (9, 0.05), (4.5, 3.4), (0.6, 7.6), (-0.6, 7.6),
             (-4.5, 3.4)]
    parts.append(wytlocz(ridge, trench - 0.8, ABLATOR, "#4E4640").obroc(
        "y", 90))
    # Rampa na południe, 5 procent.
    ramp = 240.0
    a = [(-11, h, deep), (11, h, deep), (11, 0.1, deep + ramp),
         (-11, 0.1, deep + ramp)]
    low = [(x * 1.7, -0.5, z) for x, _, z in a]
    parts.append(wielokat(
        a, [(3, 2, 1, 0)], BETON, CIEMNY_BETON, (8, 8)))
    parts.append(wielokat(
        a + low, [(1, 2, 6, 5), (3, 0, 4, 7)], TRAWA, "#5E6B3B"))
    parts.append(stol(18, 2.6, 6, 3.4).przesun(0, 18, 0))
    for x in (-34, 34):
        for z in (-36, 36):
            parts.append(maszt_reflektorow(18).przesun(x, h, z))
    # Dysze zalewające stół wodą podczas startu.
    for turn in range(6):
        parts.append((rura(gladka(
            [(9.6, 0, 0), (9.6, 5, 0), (9.0, 6.2, 0), (7.6, 6.6, 0)], 5),
            0.35, FARBA, "#C8CBCD", 14) + rura(
                [(7.7, 6.6, 0), (6.9, 6.7, 0)], 0.55, FARBA, "#C8CBCD", 14)
        ).obroc("y", 20 + 60 * turn).przesun(0, h, 0))
    return razem(parts)


def maszt_reflektorow(h):
    """Słup z tablicą lamp; świeci w stronę środka układu."""
    lamps = [
        (tocz([(0.05, 0), (0.42, 0.05), (0.5, 0.42), (0.42, 0.42)],
              FARBA, SZARY, 14)
         + tocz([(0.44, 0.38), (0, 0.38)], LAMPA, "#FFF1D6", 14))
        .obroc("x", 65).przesun(x * 1.15, h + 0.5 + y * 1.1, 0)
        for x in (-1.5, -0.5, 0.5, 1.5) for y in (0, 1)]
    frame = [pret((-2.4, h + 0.4 + y, -0.2), (2.4, h + 0.4 + y, -0.2), 0.14,
                  FARBA, KRATA) for y in (0, 1.1, 2.0)]
    return razem(lamps + frame) + kratownica(
        1.3, 0.7, h, max(int(h / 2.4), 3), 0.09)


@budynek
def reflektory():
    return maszt_reflektorow(28) + blok(3, 0.5, 3, BETON, BETONOWY, 0.05)


def ramie(length, h=2.6, color=KRATA):
    """Kratowy pomost wzdłuż -x, z kabiną na końcu."""
    parts = []
    count = int(length / 2.2)
    for z in (-1.1, 1.1):
        for y in (0, h):
            parts.append(pret((0, y, z), (-length, y, z), 0.16, FARBA, color))
        for i in range(count):
            a, b = -length * i / count, -length * (i + 1) / count
            parts.append(pret((a, 0, z), (b, h, z), 0.1, FARBA, color))
            parts.append(pret((b, 0, z), (b, h, z), 0.1, FARBA, color))
    parts.append(skrzynka((length, 0.08, 2.1), STAL, "#8B8F92").przesun(
        -length / 2, 0.05, 0))
    parts.append(skrzynka((length, 0.08, 2.3), STAL, "#8B8F92").przesun(
        -length / 2, h + 0.1, 0))
    return razem(parts)


@budynek
def wieza_obslugi():
    """Wieża z windą, schodami, żurawiem i trzema ramionami na zachód."""
    side, floors, step = 11.0, 12, 6.0
    top = floors * step
    parts = [kratownica(side, side, top, floors, 0.34)]
    for i in range(1, floors + 1):
        y = i * step
        parts.append(skrzynka((side, 0.18, side), STAL, "#80858A").przesun(
            0, y, 0))
        parts.append(barierki(side / 2, side / 2, y + 0.09))
        parts.append(schody(1.1, step / 2, 4.6).przesun(
            -2.3, y - step, 3.2))
        parts.append(schody(1.1, step / 2, 4.6).obroc("y", 180).przesun(
            2.3, y - step / 2, 4.4))
        for x, z in ((-1, 1), (1, -1)):
            parts.append(lampa().przesun(
                x * (side / 2 + 0.1), y - 0.6, z * (side / 2 + 0.1)))
        # Szafy i zbiorniki na piętrach, każde piętro inne.
        if i % 2:
            parts.append(blok(1.6, 2.2, 0.9, FARBA, "#C2C7CA", 0.05).przesun(
                3.4, y, -3.5))
        else:
            parts.append(slup(0.55, 2.6, FARBA, BIALY, 20).przesun(
                3.6, y, -3.6))
    parts.append(blok(3.2, top + 4, 3.2, BLACHA, "#B9BEC1", 0.05).przesun(
        1.6, 0, -1.2))
    for y, length in ((15, 11), (32, 11.5), (50, 11.5)):
        parts.append(ramie(length).przesun(-side / 2, y, 0))
    # Kabina dla załogi na końcu najwyższego ramienia.
    parts.append(skrzynka((2.8, 3.0, 2.8), FARBA, BIALY, 0.12, (1.4, 1.5))
                 .przesun(-side / 2 - 11.6, 51.4, 0))
    for y in (15, 32, 50):
        parts.append(przewod(
            [(-side / 2 - 1, y + 2.9, 0.8), (-side / 2 - 5, y + 2.2, 1.5),
             (-side / 2 - 11, y + 3.1, 0.9)], 0.13, GUMA, CIEMNY))
    # Rury wzdłuż wieży.
    for k, (color, r) in enumerate((
            ("#D9D9D4", 0.28), ("#C46A3A", 0.18), ("#4F7CA8", 0.18),
            ("#D9D9D4", 0.22))):
        parts.append(slup(r, top - 4, FARBA, color, 14).przesun(
            -4.4 + 0.8 * k, 0, -side / 2 - 0.4))
    # Żuraw.
    parts.append(kratownica(3, 2.4, 9, 4, 0.18, "#C6402B").przesun(0, top, 0))
    boom = kratownica(1.5, 1.0, 26, 13, 0.11, "#C6402B").obroc("z", 90)
    parts.append(boom.przesun(5, top + 8, 0))
    parts.append(blok(3, 1.6, 2, BETON, CIEMNY_BETON).przesun(
        5, top + 6.5, 0))
    parts.append(czerwone().przesun(0, top + 9, 0))
    parts.append(slup(0.09, 12, FARBA, BIALY, 8).przesun(4.5, top, 4.5))
    return razem(parts)


@budynek
def maszt_odgromowy():
    """Kratowy maszt 90 m z białą izolowaną końcówką."""
    parts = [kratownica(9, 2.2, 78, 15, 0.26, "#9A9EA1")]
    for k in range(5):
        parts.append(kratownica(
            9 - 6.8 * k / 5, 9 - 6.8 * (k + 0.02) / 5, 0.4, 1, 0.3,
            "#C6402B").przesun(0, 78 * k / 5, 0))
    parts.append(slup(0.75, 20, FARBA, BIALY, 20).przesun(0, 78, 0))
    parts.append(slup(0.08, 6, STAL, STALOWY, 8).przesun(0, 98, 0))
    parts.append(czerwone().przesun(1.4, 78, 0))
    parts.append(blok(13, 0.8, 13, BETON, BETONOWY, 0.1))
    return razem(parts)


@budynek
def maszt_ostrosup():
    """Cienki odgromnik z rur, jaki stoi przy mniejszych wyrzutniach."""
    legs = [pret((3.2 * np.sin(t), 0, 3.2 * np.cos(t)), (0, 52, 0), 0.32,
                 FARBA, "#B8BCBE") for t in (0, 2.094, 4.189)]
    rings = []
    for y in range(6, 50, 6):
        r = 3.2 * (1 - y / 52)
        corners = [(r * np.sin(t), y, r * np.cos(t))
                   for t in (0, 2.094, 4.189, 6.283)]
        rings += [pret(a, b, 0.14, FARBA, "#B8BCBE")
                  for a, b in zip(corners, corners[1:])]
        up = 3.2 * (1 - (y + 6) / 52)
        rings += [pret((r * np.sin(t), y, r * np.cos(t)),
                       (up * np.sin(t + 2.094), y + 6,
                        up * np.cos(t + 2.094)), 0.1, FARBA, "#B8BCBE")
                  for t in (0, 2.094, 4.189) if y < 46]
    return razem(legs + rings) + slup(0.1, 9, STAL, STALOWY, 8).przesun(
        0, 51, 0) + blok(8, 0.5, 8, BETON, BETONOWY, 0.06)


@budynek
def wyrzutnia_tulipan():
    """Płyta na filarach nad rowem; rakietę trzymają cztery odchylane
    kratownice. Stół jest 9 m nad gruntem."""
    parts = [stol(16, 2.0, 6.5, 6.9).przesun(0, 9, 0)]
    # Zaplecze i skarpa na południu, wylot płomieni na północ.
    back = [(-26, 0, 8), (26, 0, 8), (26, 9, 8), (-26, 9, 8),
            (-40, 0, 40), (40, 0, 40), (26, 9, 24), (-26, 9, 24)]
    parts.append(wielokat(
        back, [(1, 0, 3, 2), (3, 7, 6, 2)], BETON, JASNY_BETON, (4, 4)))
    parts.append(wielokat(
        back, [(4, 5, 6, 7), (5, 1, 2, 6), (0, 4, 7, 3)], TRAWA, "#7A7748"))
    chute = [(-13, 0.05), (8, 0.05), (8, 5.5), (3, 4.0), (-2, 1.6)]
    parts.append(wytlocz(chute[:3] + [(5.5, 4.8), (1, 2.2)], 15, BETON,
                         CIEMNY_BETON).obroc("y", -90))
    arm = kratownica(2.2, 1.0, 17, 8, 0.16, "#4F7F63") \
        + blok(2.8, 3.4, 2.4, FARBA, "#4F7F63", 0.1).przesun(0, -3, 0)
    parts.append(arm.obroc("x", 24).przesun(0, 10.4, 6.2).wokol(4, 45))
    # Dwie połówki wieży obsługi, odchylone na boki.
    for s in (-1, 1):
        half = kratownica(5, 4, 34, 9, 0.2, "#4F7F63")
        for i in range(1, 10):
            half += skrzynka((6.4 - i * 0.11, 0.14, 6.4 - i * 0.11), STAL,
                             "#8B8F92").przesun(0, 34 * i / 9, 0)
            half += barierki(3.1 - i * 0.05, 3.1 - i * 0.05, 34 * i / 9)
        parts.append(half.obroc("z", -s * 32).przesun(s * 13.5, 9, 0))
        parts.append(blok(5, 9, 7, BETON, CIEMNY_BETON, 0.1).przesun(
            s * 12.5, 0, 0))
        parts.append(maszt_reflektorow(30).obroc("y", 180).przesun(
            s * 32, 0, 34))
    parts.append(barierki(26, 7.8, 9).przesun(0, 0, 16))
    return razem(parts)


@budynek
def wyrzutnia_mala():
    """Płyta z niskim stołem i lekką wieżą; stół 3 m nad gruntem."""
    parts = [
        blok(34, 0.3, 34, BETON, JASNY_BETON, 0.1, (4.2, 4.2)),
        stol(8, 0.8, 3.4, 1.9).przesun(0, 3, 0),
        tocz([(3.6, 0.3), (0.2, 1.7), (0, 1.7)], ABLATOR, "#4E4640", 4),
        kratownica(2.6, 2.2, 27, 10, 0.14, "#C6402B").przesun(7.5, 0.3, 0),
        maszt_reflektorow(12).obroc("y", 215).przesun(14, 0.3, 14),
        maszt_reflektorow(12).obroc("y", 145).przesun(-14, 0.3, 14),
    ]
    for y in range(3, 28, 3):
        parts.append(skrzynka((2.8, 0.1, 2.8), STAL, "#8B8F92").przesun(
            7.5, y, 0))
    for y in (8, 17):
        parts.append(pret((6.3, y, 0), (1.9, y + 0.4, 0), 0.24, FARBA,
                          "#C6402B"))
    parts.append(przewod([(12, 0.6, -5), (7, 0.7, -4), (4.2, 1.6, -2.5)],
                         0.12, STAL, STALOWY))
    parts.append(blok(3, 2.4, 2, FARBA, "#C2C7CA", 0.06, (1, 0)).przesun(
        13, 0.3, -5))
    parts.append(czerwone(0.25).przesun(7.5, 27.3, 0))
    return razem(parts)


# ---- zbiorniki ----

@budynek
def kula_paliwowa():
    """Izolowana kula na ciekły tlen albo wodór, 20 m średnicy."""
    r, up = 10.0, 13.0
    parts = [kula(r, FARBA, BIALY, 64, (3.1, 3.1)).przesun(0, up, 0)]
    leg = slup(0.45, up, FARBA, "#D5D6D3", 16)
    parts.append(leg.przesun(0, 0, r - 0.3).wokol(10))
    for i in range(10):
        a, b = np.radians(36 * i), np.radians(36 * (i + 1))
        parts.append(pret(
            (np.sin(a) * (r - .3), 0.8, np.cos(a) * (r - .3)),
            (np.sin(b) * (r - .3), up - 2.5, np.cos(b) * (r - .3)), 0.12,
            STAL, STALOWY))
    # Schody okrążające kulę i pomost na szczycie.
    stairs = []
    for t in np.linspace(0, 1, 46):
        turn = t * 2.6
        height = 0.4 + t * (up + r - 0.6)
        reach = np.sqrt(max(r * r - (height - up) ** 2, 1.5)) \
            if height > up else r
        stairs.append((np.sin(turn) * (reach + 0.9), height,
                       np.cos(turn) * (reach + 0.9)))
    parts += [skrzynka((1.2, 0.08, 1.2), STAL, KRATA).przesun(*p)
              for p in stairs]
    parts.append(rura([(x, y + 1.1, z) for x, y, z in stairs], 0.04, FARBA,
                      ZOLTY, 6))
    parts.append(slup(1.6, 0.3, STAL, KRATA, 24).przesun(0, up + r, 0))
    parts.append(przewod([(0, up - r, 0), (0, 1.4, 0), (4, 0.9, 0),
                          (16, 0.9, 0)], 0.35, STAL, STALOWY))
    parts.append(tocz([(14, 0), (14, 0.35), (13.6, 0.4), (0, 0.4)], BETON,
                      BETONOWY, 48))
    return razem(parts)


@budynek
def zbiorniki_lezace():
    """Pięć poziomych zbiorników wysokiego ciśnienia na siodłach."""
    parts = [blok(24, 0.35, 20, BETON, BETONOWY, 0.05, (4, 4))]
    tank = tocz(luk((0, 1.4), 1.4, -90, 0, 8)
                + luk((0, 14.6), 1.4, 0, 90, 8), FARBA, BIALY, 40,
                panels=(0, 3)).obroc("x", 90).przesun(0, 2.4, -8)
    for i in range(5):
        x = -8.8 + 4.4 * i
        parts.append(tank.przesun(x, 0, 0))
        for z in (-4.5, 4.5):
            parts.append(blok(2.2, 1.3, 0.6, BETON, CIEMNY_BETON).przesun(
                x, 0.35, z))
        parts.append(rura([(x, 1.1, 7), (x, 0.8, 8.4)], 0.12, STAL, STALOWY))
    parts.append(rura([(-9.6, 0.8, 8.5), (10, 0.8, 8.5)], 0.18, STAL,
                      STALOWY, 14))
    return razem(parts)


@budynek
def zbiorniki_stojace():
    """Bateria pionowych zbiorników kriogenicznych i pompownia."""
    parts = [blok(34, 0.4, 16, BETON, BETONOWY, 0.05, (4, 4))]
    for i in range(6):
        x, z = -13 + 5.2 * i, -2.2 if i % 2 else 2.2
        parts.append(tocz(
            [(0, 0.8), (1.9, 1.0), (2.05, 1.4), (2.05, 15.2)]
            + luk((0, 15.2), 2.05, 0, 90, 8), FARBA, BIALY, 40,
            panels=(0, 3.2)).przesun(x, 0.4, z))
        parts.append(razem(
            [slup(0.16, 1.4, STAL, KRATA, 8).przesun(
                1.6 * np.sin(t), 0.4, 1.6 * np.cos(t))
             for t in (0.8, 2.4, 3.9, 5.5)]).przesun(x, 0, z))
        parts.append(rura([(x + 2.2, 0.8, z), (x + 2.2, 17, z),
                           (x + 0.6, 17.8, z)], 0.08, STAL, STALOWY, 8))
        parts.append(rura([(x, 1.0, z), (x, 0.9, 7)], 0.14, STAL, STALOWY))
    parts.append(rura([(-14, 0.9, 7), (15, 0.9, 7)], 0.24, STAL, STALOWY, 14))
    parts.append(razem(
        [blok(2.2, 1.7, 1.6, FARBA, "#4F7CA8", 0.08).przesun(x, 0.4, 6)
         for x in (-6, 0, 6)]))
    return razem(parts)


@budynek
def wieza_cisnien():
    """Zbiornik wody do zalewania wyrzutni, 60 m."""
    r = 8.5
    bowl = tocz(
        [(2.2, 0), (1.7, 3), (1.7, 40), (2.6, 43.5), (6, 46.5), (r, 50),
         (r, 53)] + [(r * np.cos(t), 53 + 5 * np.sin(t))
                     for t in np.linspace(0.05, np.pi / 2, 10)],
        FARBA, "#E3E5E4", 56, panels=(3.4, 3.4))
    parts = [bowl, blok(9, 0.6, 9, BETON, BETONOWY, 0.08)]
    parts.append(tocz([(r + 0.02, 50.6), (r + 0.06, 50.7), (r + 0.06, 52.1),
                       (r + 0.02, 52.2)], FARBA, "#2F5F9E", 56))
    parts.append(rura([(3, 0, 0), (3, 38, 0), (2.4, 43, 0)], 0.6, FARBA,
                      "#D0D3D3", 18))
    ring = [(np.sin(t) * (r + 0.7), 50, np.cos(t) * (r + 0.7))
            for t in np.linspace(0, 2 * np.pi, 25)]
    parts.append(porecz(ring, krok=3))
    parts.append(tocz([(r, 49.9), (r + 0.9, 49.9), (r + 0.9, 50),
                       (r, 50)], STAL, KRATA, 48))
    parts.append(czerwone().przesun(0, 58, 0))
    return razem(parts)


# ---- hale i biura ----

@budynek
def hala_montazowa():
    """Pionowa montownia, 112 x 96 x 104 m, z dwiema wysokimi bramami."""
    x, y, z = 112.0, 104.0, 72.0
    low_x, low_y, low_z = 96.0, 42.0, 40.0
    parts = [
        blok(x, y, z, BLACHA, BLACHA_BIALA, 0.4, (14, 8)),
        blok(low_x, low_y, low_z, BLACHA, BLACHA_BIALA, 0.3, (12, 7))
        .przesun(0, 0, -(z + low_z) / 2),
        attyka(x - 1, z - 1, y, "#C7C9C9", 1.8),
        attyka(low_x - 1, low_z - 1, low_y, "#C7C9C9", 1.4).przesun(
            0, 0, -(z + low_z) / 2),
    ]
    # Ciemne pilastry i pasy żaluzji, które dają skalę.
    for px in (-56, -40, -5.5, 5.5, 40, 56):
        parts.append(blok(2.4, y + 1, 1.2, FARBA, "#5B6469", 0.1).przesun(
            px, 0, z / 2))
        parts.append(blok(2.4, y + 1, 1.2, FARBA, "#5B6469", 0.1).przesun(
            px, 0, -z / 2 + 0.1))
    for s in (-1, 1):
        for pz in (-24, 0, 24):
            parts.append(blok(1.2, y + 1, 2.4, FARBA, "#5B6469", 0.1)
                         .przesun(s * x / 2, 0, pz))
        for level in (30, 58, 86):
            parts.append(skrzynka((0.5, 6, 19), BLACHA, "#7E878C", 0.05)
                         .przesun(s * (x / 2 + 0.1), level, 12))
            parts.append(skrzynka((0.5, 2.4, 19), OKNA, "#8D979E", 0.0,
                                  (2.4, 2.4)).przesun(
                s * (x / 2 + 0.1), level + 7.2, -12))
    for bay in (-23, 23):
        # Brama z segmentów, które wsuwają się do góry jeden za drugi.
        for k in range(8):
            wide = 26.0 if k > 1 else 34.0
            parts.append(skrzynka((wide, 10.6, 0.7), BLACHA,
                                  "#9FA8AD" if k % 2 else "#AAB2B6", 0.1)
                         .przesun(bay, 5.6 + 11 * k, z / 2 + 0.5 - 0.07 * k))
        for s in (-1, 1):
            parts.append(blok(1.0, 68, 1.4, FARBA, "#3E474C").przesun(
                bay + s * 13.6, 22, z / 2 + 0.4))
    # Godło: orbita wokół planety.
    badge = wytlocz([(9 * np.cos(t), 9 * np.sin(t))
                     for t in np.linspace(0, 2 * np.pi, 48)[:-1]], 0.4,
                    FARBA, GRANAT)
    planet = wytlocz([(3.4 * np.cos(t), 3.4 * np.sin(t))
                      for t in np.linspace(0, 2 * np.pi, 32)[:-1]], 0.8,
                     FARBA, BIALY)
    orbit = rura([(8 * np.cos(t), 2.6 * np.sin(t), 0.45)
                  for t in np.linspace(0, 2 * np.pi, 49)], 0.42, FARBA,
                 "#E08A2C", 8).obroc("z", 28)
    parts.append((badge + planet + orbit).skaluj(0.5, 0.5, 1).przesun(
        0, 95, z / 2 + 0.9))
    for px in (-40, -20, 0, 20, 40):
        parts.append(klimatyzator(3).przesun(px, y, -14))
        parts.append(slup(1.4, 3, FARBA, SZARY, 20).przesun(px + 9, y, 12))
        parts.append(klimatyzator(2).przesun(px * 0.9, low_y, -56))
    for px in range(-44, 45, 8):
        parts.append(skrzynka((6, 2.4, 0.3), OKNA, "#8D979E", 0, (2, 2.4))
                     .przesun(px, 30, -(z / 2 + low_z) - 0.05))
    parts.append(wrota(24, 20, 6).obroc("y", 180).przesun(
        -20, 0, -(z / 2 + low_z)))
    parts.append(drzwi().przesun(0, 0, z / 2 + 0.05))
    for sx in (-1, 1):
        for sz in (-1, 1):
            parts.append(czerwone(0.8).przesun(
                sx * (x / 2 - 2), y + 1, sz * (z / 2 - 2)))
    parts.append(blok(150, 0.25, 60, BETON, JASNY_BETON, 0.05, (8, 8))
                 .przesun(0, 0, z / 2 + 30))
    return razem(parts)


@budynek
def hangar():
    """Hala integracji poziomej, 40 x 90 m, z biurami z boku."""
    x, y, z = 40.0, 16.0, 90.0
    parts = [
        blok(x, y, z, BLACHA, BLACHA_BIALA, 0.1, (6, 0)),
        dach(x, z, y, 5.0, okap=0.8),
        wrota(28, 14).przesun(0, 0, z / 2),
        wrota(28, 14).obroc("y", 180).przesun(0, 0, -z / 2),
        blok(12, 8, 60, BETON, JASNY_BETON, 0.1, (6, 4)).przesun(26, 0, -8),
        attyka(12, 60, 8).przesun(26, 0, -8),
        skrzynka((0.3, 5.6, 54), OKNA, JASNY_BETON, 0, (3, 2.8)).przesun(
            32.05, 4.2, -8),
        blok(x + 1.2, 1.2, z + 0.6, FARBA, GRANAT, 0.05).przesun(
            0, y - 2.6, 0),
        blok(44, 0.2, 40, BETON, JASNY_BETON, 0.05, (8, 8)).przesun(
            0, 0, z / 2 + 20),
    ]
    for pz in range(-40, 41, 16):
        parts.append(slup(1.0, 1.6, FARBA, SZARY, 20).przesun(0, 20.8, pz))
        parts.append(skrzynka((0.4, 1.6, 10), OKNA, BLACHA_BIALA, 0,
                              (2, 1.6)).przesun(-x / 2 - 0.02, 11, pz))
    for pz in (-28, -12, 6):
        parts.append(klimatyzator(1.3).przesun(26, 8, pz))
    parts.append(drzwi(1.8, 2.4).obroc("y", 90).przesun(32.1, 0, 15))
    for s in (-1, 1):
        parts.append(lampa(0.3).przesun(s * 16, 15.2, z / 2 + 0.6))
    return razem(parts)


@budynek
def centrum_kontroli():
    """Dwa piętra biur, a nad nimi sala lotów z pochyłym oknem."""
    parts = [
        blok(60, 9, 32, OKNA, "#B9B4A8", 0, (3, 3)),
        blok(61, 0.6, 33, BETON, JASNY_BETON, 0.05),
        blok(61, 0.5, 33, BETON, JASNY_BETON, 0.05).przesun(0, 4.4, 0),
        blok(62, 0.9, 34, BETON, JASNY_BETON, 0.08).przesun(0, 9, 0),
    ]
    # Szyby pochylone do przodu, żeby nie odbijały słońca do środka.
    front = [(-24, 9.9, 13), (24, 9.9, 13), (24, 16.4, 16.6),
             (-24, 16.4, 16.6)]
    parts.append(wielokat(front, [(0, 1, 2, 3)], OKNA, "#4A5257", (4, 6.4)))
    parts.append(blok(48, 6.5, 24, BETON, "#D3CFC5", 0.05, (6, 3.2)).przesun(
        0, 9.9, 0.5))
    for px in np.linspace(-24, 24, 13):
        parts.append(pret((px, 9.9, 13.1), (px, 16.4, 16.7), 0.3, FARBA,
                          "#394146"))
    parts.append(blok(52, 1.1, 32, FARBA, "#2F373C", 0.12).przesun(
        0, 16.4, 1.5))
    parts.append(attyka(50, 28, 17.6, "#D3CFC5").przesun(0, 0, 1))
    # Wejście z zadaszeniem.
    parts.append(blok(12, 0.4, 6, BETON, JASNY_BETON, 0.05).przesun(
        0, 4.2, 18.6))
    for px in (-5, 5):
        parts.append(slup(0.25, 4.2, STAL, STALOWY, 16).przesun(px, 0, 21))
    parts.append(skrzynka((8, 3.6, 0.3), SZKLO, "#1C262C").przesun(
        0, 1.9, 16.2))
    for px, s in ((-16, 1.0), (-8, 0.7), (15, 1.3)):
        parts.append(antena(3.0 * s).przesun(px, 17.6, -4))
    parts.append(kratownica(1.6, 0.6, 22, 9, 0.1, "#C6402B").przesun(
        20, 17.6, -8))
    parts.append(czerwone().przesun(20, 39.6, -8))
    for px in (-10, 0, 8):
        parts.append(klimatyzator(1.4).przesun(px, 17.7, -9))
    return razem(parts)


@budynek
def biurowiec():
    parts = [
        blok(42, 18, 16, OKNA, "#C9C3B4", 0, (3, 3.6)),
        blok(6, 21, 7, BETON, "#A39C8E", 0.05, (0, 3.6)).przesun(0, 0, -6),
        attyka(42, 16, 18),
        blok(9, 0.35, 5, BETON, JASNY_BETON, 0.05).przesun(0, 3.4, 10),
        skrzynka((7, 3, 0.3), SZKLO, "#1C262C").przesun(0, 1.6, 8.1),
    ]
    for i in range(1, 5):
        parts.append(blok(42.6, 0.4, 16.6, BETON, JASNY_BETON, 0.04).przesun(
            0, 3.6 * i - 0.2, 0))
    for px in (-14, -7, 9, 15):
        parts.append(klimatyzator(1.1).przesun(px, 18, 1))
    for px in (-3.8, 3.8):
        parts.append(slup(0.16, 3.4, STAL, STALOWY, 12).przesun(px, 0, 12))
    return razem(parts)


@budynek
def magazyn():
    parts = [
        blok(22, 7, 40, BLACHA, "#B9C1C4", 0.05, (0, 0)),
        blok(22.3, 1.1, 40.3, BETON, CIEMNY_BETON, 0.05),
        dach(22, 40, 7, 3, color="#8C5A49", szczyt=(BLACHA, "#B9C1C4")),
        wrota(9, 5.4, 2).skaluj(1, 1, 0.6).przesun(-3, 0, 20),
        drzwi().przesun(7, 0, 20),
        lampa().przesun(7, 3, 20.3),
    ]
    for pz in (-14, -5, 4, 13):
        for s in (-1, 1):
            parts.append(skrzynka((0.2, 1.4, 4), OKNA, "#B9C1C4", 0,
                                  (1.3, 1.4)).przesun(s * 11.03, 5, pz))
    return razem(parts)


@budynek
def barak():
    """Ceglany budynek z dwuspadowym dachem."""
    parts = [
        blok(10, 4, 28, CEGLA, "#9A5B45"),
        blok(10.3, 0.7, 28.3, BETON, CIEMNY_BETON, 0.04),
        dach(10, 28, 4, 3.4, FARBA, "#5C3A33", 0.6, (CEGLA, "#9A5B45")),
        drzwi(1.1, 2.1, "#3E5A46").przesun(0, 0.1, 14),
        lampa(0.14).przesun(1.1, 2.6, 14.2),
        blok(1.1, 3.2, 1.1, CEGLA, "#87503D").przesun(2, 5.4, -6),
    ]
    for pz in np.arange(-11, 12, 4.4):
        for s in (-1, 1):
            parts.append(skrzynka((0.1, 1.7, 1.5), FARBA, BIALY, 0.02)
                         .przesun(s * 5.02, 2.3, pz))
            parts.append(skrzynka((0.14, 1.5, 0.6), SZKLO, "#1C262C")
                         .przesun(s * 5.02, 2.3, pz - 0.34))
            parts.append(skrzynka((0.14, 1.5, 0.6), SZKLO, "#1C262C")
                         .przesun(s * 5.02, 2.3, pz + 0.34))
    return razem(parts)


@budynek
def bunkier():
    """Schron obserwacyjny obsypany ziemią."""
    mound = tocz([(13, 0), (11, 1.6), (8, 3.2), (4.5, 4.1), (0, 4.4)],
                 TRAWA, "#6E7A48", 40, 60).skaluj(1.25, 1, 1)
    front = blok(9, 3.8, 3, BETON, CIEMNY_BETON, 0.15, (3, 0)).przesun(
        0, 0, 10)
    slit = skrzynka((6.4, 0.55, 0.4), SZKLO, "#11181C").przesun(
        0, 2.4, 11.45)
    wings = [blok(0.8, 3, 7, BETON, CIEMNY_BETON, 0.1).obroc(
        "y", s * 40).przesun(s * 6.6, 0, 11.6) for s in (-1, 1)]
    return razem([mound, front, slit, *wings,
                  slup(0.12, 3, STAL, STALOWY, 8).przesun(3, 4, 2)])


@budynek
def latarnia_morska():
    """Ceglana latarnia, 38 m."""
    parts = [
        tocz([(4.0, 0), (4.0, 1.4), (3.6, 1.6), (3.3, 9), (2.5, 28)],
             CEGLA, "#9C4A38", 48),
        tocz([(2.5, 28), (3.4, 28.8), (3.4, 29.1), (0, 29.1)], BETON,
             JASNY_BETON, 40),
        tocz([(1.6, 29.1), (1.6, 32.6)], SZKLO, "#26333A", 12),
        tocz([(2.1, 32.6), (2.1, 32.9), (0.5, 34.8), (0.3, 35.6), (0, 36)],
             FARBA, "#3A5145", 24),
        kula(0.7, LAMPA, "#FFF1D6", 20).przesun(0, 30.8, 0),
        slup(0.05, 2, STAL, STALOWY, 6).przesun(0, 35.8, 0),
        porecz([(3.2 * np.sin(t), 29.1, 3.2 * np.cos(t))
                for t in np.linspace(0, 2 * np.pi, 17)], krok=3,
               color="#3A3C3F"),
        drzwi(1.1, 2.2, "#3A5145").przesun(0, 0.1, 3.95),
    ]
    for y in (7, 13, 19, 25):
        r = 3.6 - 1.1 * y / 28
        parts.append(skrzynka((0.7, 1.3, 0.3), SZKLO, "#1C262C").przesun(
            0, y, r))
    house = blok(9, 3.4, 7, CEGLA, "#9C4A38") + dach(
        9, 7, 3.4, 3, FARBA, "#5C3A33", 0.4, (CEGLA, "#9C4A38"))
    parts.append(house.przesun(-8, 0, 0))
    return razem(parts)


@budynek
def straznica():
    parts = [
        blok(4, 3, 4, OKNA, "#C9C3B4", 0, (1.3, 3)),
        blok(6.4, 0.4, 14, FARBA, "#2F373C", 0.08).przesun(4, 4.6, 0),
        slup(0.2, 4.6, STAL, STALOWY, 12).przesun(6.6, 0, 5),
        slup(0.2, 4.6, STAL, STALOWY, 12).przesun(6.6, 0, -5),
        blok(4.4, 0.3, 4.4, BETON, JASNY_BETON).przesun(0, 3, 0),
        blok(0.4, 1.1, 0.4, FARBA, ZOLTY).przesun(2.8, 0, 3),
    ]
    for k in range(8):
        parts.append(skrzynka((0.75, 0.14, 0.1), FARBA,
                              CZERWONY if k % 2 else BIALY).przesun(
            3.4 + 0.75 * k, 1.0, 3))
    return razem(parts)


# ---- łączność ----

def antena(r):
    """Czasza na podstawie; wysokość około 2,4 r."""
    dish = tocz(
        [(r * t, 0.32 * r * t * t) for t in np.linspace(0.02, 1, 14)]
        + [(r, 0.32 * r + 0.03 * r)]
        + [(r * t, 0.32 * r * t * t + 0.03 * r)
           for t in np.linspace(0.98, 0.02, 14)], FARBA, "#E9E9E5", 48,
        panels=(0.5 * r, 0.33 * r))
    struts = [pret((np.sin(t) * 0.8 * r, 0.24 * r, np.cos(t) * 0.8 * r),
                   (0, 0.95 * r, 0), 0.025 * r, FARBA, BIALY)
              for t in (0.5, 2.6, 4.7)]
    horn = tocz([(0.09 * r, 0.9 * r), (0.09 * r, 1.02 * r), (0, 1.02 * r)],
                FARBA, SZARY, 16)
    ribs = [pret((np.sin(t) * 0.9 * r, 0.24 * r, np.cos(t) * 0.9 * r),
                 (0, -0.22 * r, 0), 0.03 * r, FARBA, BIALY)
            for t in np.linspace(0, 2 * np.pi, 13)[:-1]]
    head = razem([dish, horn, *struts, *ribs]).obroc("x", 48).przesun(
        0, 1.35 * r, 0.1 * r)
    base = tocz([(0.42 * r, 0), (0.34 * r, 0.7 * r), (0.2 * r, 0.8 * r),
                 (0, 0.8 * r)], FARBA, BIALY, 24)
    fork = [skrzynka((0.1 * r, 0.75 * r, 0.3 * r), FARBA, BIALY, 0.02 * r)
            .przesun(s * 0.26 * r, 1.05 * r, 0) for s in (-1, 1)]
    return razem([head, base, *fork])


@budynek
def antena_duza():
    return antena(13) + blok(16, 0.8, 16, BETON, BETONOWY, 0.1, (4, 4)) \
        + blok(6, 3.2, 4, BETON, JASNY_BETON, 0.05).przesun(9, 0, 6)


@budynek
def antena_srednia():
    return antena(5) + blok(7, 0.5, 7, BETON, BETONOWY, 0.08)


@budynek
def radar_kopula():
    """Radar pod osłoną z płyt, na wieży."""
    dome = tocz(luk((0, 0), 5.2, -48, 90, 9), FARBA, "#EDEDE9", 18, 1,
                (1.6, 1.6)).przesun(0, 16.8, 0)
    return razem([
        dome, kratownica(7.5, 6, 12.5, 4, 0.22, KRATA),
        blok(8.4, 0.4, 8.4, STAL, KRATA, 0.05).przesun(0, 12.5, 0),
        barierki(4.2, 4.2, 12.9), blok(3, 12.5, 3, BLACHA, "#B9BEC1"),
        blok(11, 0.4, 11, BETON, BETONOWY, 0.05)])


# ---- drogi i place; cienkie płyty leżące na gruncie ----

def plyta(x, z, grub, material, color, panels=(0, 0)):
    return blok(x, grub, z, material, color, 0.03, panels)


def kreska(x, z, y, w, d, color=KRESKI):
    return skrzynka((w, 0.02, d), FARBA, color).przesun(x, y, z)


@budynek
def droga():
    """100 m drogi wzdłuż z, 8 m szerokości, z latarnią."""
    parts = [plyta(12, 100, 0.10, TRAWA, "#8A7F62"),
             plyta(8, 100, 0.16, ASFALT, SMOLA)]
    for z in range(-46, 50, 8):
        parts.append(kreska(0, z, 0.165, 0.14, 4))
    for s in (-1, 1):
        parts.append(kreska(s * 3.7, 0, 0.165, 0.12, 100))
    for z in (-25, 25):
        pole = slup(0.09, 8, STAL, SZARY, 10) + rura(gladka(
            [(0, 8, 0), (-0.4, 8.7, 0), (-1.8, 9.0, 0)], 5), 0.06, STAL,
            SZARY, 8) + skrzynka((0.8, 0.12, 0.3), FARBA, SZARY).przesun(
                -2.0, 9.0, 0) + skrzynka((0.6, 0.05, 0.22), LAMPA,
                                         "#FFD9A0").przesun(-2.0, 8.92, 0)
        parts.append(pole.przesun(5.2, 0, z))
    return razem(parts)


@budynek
def droga_transportera():
    """100 m drogi dla gąsienic: dwa pasy żwiru i trawa pośrodku."""
    parts = [plyta(40, 100, 0.12, TRAWA, "#77724E")]
    for s in (-1, 1):
        parts.append(plyta(12, 100, 0.24, BETON, "#B3A78E").przesun(
            s * 13.5, 0, 0))
    return razem(parts)


@budynek
def plac_beton():
    """Betonowy plac 60 x 60 m."""
    return plyta(60, 60, 0.18, BETON, JASNY_BETON, (6, 6))


@budynek
def parking():
    parts = [plyta(60, 36, 0.17, ASFALT, SMOLA)]
    for z in (-13, 0, 13):
        for x in np.arange(-27, 28, 2.7):
            parts.append(kreska(x, z, 0.175, 0.1, 5))
    return razem(parts)


@budynek
def pas_startowy():
    """250 m pasa 45 m szerokości, wzdłuż z."""
    parts = [plyta(60, 250, 0.10, ASFALT, "#5A5853"),
             plyta(45, 250, 0.18, BETON, "#97948C", (7.5, 7.5))]
    for z in (-93, -31, 31, 93):
        parts.append(kreska(0, z, 0.185, 0.9, 32))
    for s in (-1, 1):
        parts.append(kreska(s * 21.5, 0, 0.185, 0.9, 250))
        for z in range(-100, 101, 50):
            parts.append((slup(0.12, 0.35, FARBA, ZOLTY, 10)
                          + kula(0.14, LAMPA, "#FFF1D6", 10).przesun(
                              0, 0.42, 0)).przesun(s * 24, 0.1, z))
    return razem(parts)


@budynek
def pas_prog():
    """Początek pasa: 100 m z zebrą i numerem kierunku."""
    parts = [plyta(60, 100, 0.10, ASFALT, "#5A5853"),
             plyta(45, 100, 0.18, BETON, "#97948C", (7.5, 7.5))]
    for x in np.arange(-19.8, 20, 3.6):
        parts.append(kreska(x, 30, 0.185, 1.8, 30))
    for s in (-1, 1):
        parts.append(kreska(s * 21.5, 0, 0.185, 0.9, 100))
        parts.append(kreska(s * 9, -25, 0.185, 6, 40))
    for x in np.arange(-20, 21, 4):
        parts.append(kula(0.16, LAMPA, "#39E05A", 10).przesun(x, 0.25, 48))
    return razem(parts)


@budynek
def tory():
    """100 m toru kolejowego wzdłuż z, rozstaw 1520 mm."""
    parts = [wielokat(
        [(-2.4, 0, -50), (2.4, 0, -50), (2.4, 0, 50), (-2.4, 0, 50),
         (-1.7, 0.35, -50), (1.7, 0.35, -50), (1.7, 0.35, 50),
         (-1.7, 0.35, 50)],
        [(7, 6, 5, 4), (6, 2, 1, 5), (4, 0, 3, 7)], BETON, "#857A6B")]
    sleeper = skrzynka((2.6, 0.16, 0.26), BETON, "#8D8A84").przesun(
        0, 0.4, 0)
    parts += [sleeper.przesun(0, 0, z) for z in np.arange(-49.5, 50, 1.0)]
    for s in (-1, 1):
        parts.append(skrzynka((0.075, 0.16, 100), STAL, "#8C7A6C").przesun(
            s * 0.76, 0.56, 0))
    return razem(parts)


@budynek
def ogrodzenie():
    """50 m płotu wzdłuż x."""
    parts = []
    for x in np.arange(-25, 25.1, 2.5):
        parts.append(slup(0.04, 2.6, STAL, SZARY, 6).przesun(x, 0, 0))
    for y in np.arange(0.1, 2.7, 0.25):
        parts.append(skrzynka((50, 0.018, 0.018), STAL, SZARY).przesun(
            0, y, 0))
    return razem(parts)


@budynek
def rurociag():
    """50 m estakady z rurami wzdłuż x."""
    parts = []
    for x in np.arange(-22.5, 23, 7.5):
        parts.append(blok(0.5, 1.2, 3.2, BETON, CIEMNY_BETON, 0.05).przesun(
            x, 0, 0))
    for z, r, color in ((-1.1, 0.34, "#D9DAD7"), (-0.2, 0.24, "#D9DAD7"),
                        (0.5, 0.16, "#C46A3A"), (1.1, 0.2, "#4F7CA8")):
        parts.append(rura([(-25, 1.2 + r, z), (25, 1.2 + r, z)], r, FARBA,
                          color, 18, False))
        for x in np.arange(-20, 21, 10):
            parts.append(rura([(x - 0.1, 1.2 + r, z), (x + 0.1, 1.2 + r, z)],
                              1.3 * r, STAL, STALOWY, 18))
    return razem(parts)


# ---- pojazdy ----

def kolo(r, w):
    return tocz([(0, 0), (0.6 * r, 0), (0.62 * r, 0.08 * w), (r, 0.12 * w),
                 (r, 0.88 * w), (0.62 * r, 0.92 * w), (0.6 * r, w), (0, w)],
                GUMA, "#1A1B1C", 22).obroc("z", -90).przesun(-w / 2, 0, 0) \
        + tocz([(0, -0.01), (0.55 * r, 0.0), (0.55 * r, w + 0.01),
                (0, w + 0.02)], STAL, STALOWY, 14).obroc("z", -90).przesun(
                    -w / 2, 0, 0)


@budynek
def samochod():
    """Auto osobowe wzdłuż z; barwę daje tint."""
    body = wytlocz([(-2.2, 0.35), (2.15, 0.35), (2.2, 0.75), (1.3, 0.95),
                    (-2.15, 1.0)], 1.75, FARBA, "#FFFFFF", 0.08)
    cabin = wytlocz([(-1.9, 0.95), (1.1, 0.92), (0.3, 1.45), (-1.4, 1.48)],
                    1.5, SZKLO, "#161C20", 0.06)
    roof = skrzynka((1.5, 0.05, 1.35), FARBA, "#FFFFFF", 0.02).przesun(
        -0.55, 1.48, 0)
    car = (body + cabin + roof).obroc("y", 90)
    wheels = [kolo(0.33, 0.22).przesun(s * 0.8, 0.33, z)
              for s in (-1, 1) for z in (-1.35, 1.35)]
    lights = [skrzynka((0.3, 0.12, 0.05), LAMPA, "#FFF1D6").przesun(
        s * 0.6, 0.72, -2.21) for s in (-1, 1)]
    return razem([car, *wheels, *lights])


@budynek
def cysterna():
    """Ciągnik z naczepą na ciekły tlen, wzdłuż z."""
    cab = skrzynka((2.5, 2.4, 2.2), FARBA, "#C8372D", 0.15).przesun(
        0, 2.0, -6.6)
    glass = skrzynka((2.2, 0.9, 0.1), SZKLO, "#161C20").przesun(
        0, 2.5, -7.7)
    tank = tocz(luk((0, 0.6), 1.25, -90, 0, 6) + luk((0, 9.4), 1.25, 0, 90,
                                                     6), STAL, "#D5D7DA", 36,
                panels=(0, 2)).obroc("x", 90).przesun(0, 2.35, -4.6)
    frame = skrzynka((1.1, 0.3, 14), STAL, CIEMNY).przesun(0, 0.95, 0)
    wheels = [kolo(0.52, 0.5).przesun(s * 1.0, 0.52, z)
              for s in (-1, 1) for z in (-6.8, -3.6, 3.0, 4.2, 5.4)]
    return razem([cab, glass, tank, frame, *wheels])


@budynek
def transporter():
    """Gąsienicowy transporter z platformą, 40 x 35 m."""
    parts = [skrzynka((35, 3.2, 40), STAL, "#8D8F8B", 0.2, (3.5, 0))
             .przesun(0, 6.2, 0),
             skrzynka((36, 0.3, 41), STAL, "#74766F").przesun(0, 8, 0),
             barierki(18, 20.5, 8.1)]
    for sx in (-1, 1):
        for sz in (-1, 1):
            for off in (-2.2, 2.2):
                belt = wytlocz(
                    [(-5.2, 0.9), (-4.2, 0.02), (4.2, 0.02), (5.2, 0.9),
                     (5.2, 2.2), (4.2, 3.0), (-4.2, 3.0), (-5.2, 2.2)],
                    2.4, STAL, "#5C5048", 0.1).obroc("y", 90)
                parts.append(belt.przesun(sx * 13 + off, 0, sz * 14))
            parts.append(blok(4, 2.4, 4, STAL, CIEMNY, 0.1).przesun(
                sx * 13, 2.6, sz * 14))
            parts.append(lampa(0.3).przesun(sx * 17, 7.4, sz * 20.3))
        parts.append(blok(2.6, 2.6, 4, FARBA, BIALY, 0.08).przesun(
            sx * 16, 4.4, sx * 20))
    return razem(parts)


@budynek
def wagon():
    """Wagon cysterna, wzdłuż z; koła na torze z modelu tory."""
    tank = tocz(luk((0, 0.8), 1.5, -90, 0, 6) + luk((0, 11), 1.5, 0, 90, 6),
                FARBA, "#C9B27A", 36, panels=(0, 2.4)).obroc("x", 90).przesun(
                    0, 3.1, -5.9)
    parts = [tank, skrzynka((2.6, 0.35, 13.4), STAL, CIEMNY).przesun(
        0, 1.55, 0), slup(0.6, 0.6, FARBA, "#C9B27A", 20).przesun(0, 4.5, 0)]
    for z in (-5, -3.2, 3.2, 5):
        for s in (-1, 1):
            parts.append(kolo(0.47, 0.13).przesun(s * 0.76, 1.1, z))
    return razem(parts)


@budynek
def transformatory():
    """Rozdzielnia prądu."""
    parts = [plyta(26, 16, 0.2, BETON, BETONOWY, (4, 4))]
    for x in (-7, 7):
        parts.append(blok(4, 3.4, 2.8, FARBA, "#8FA19A", 0.1, (0.4, 0))
                     .przesun(x, 0.2, 0))
        for s in (-1, 0, 1):
            horn = tocz([(0.12, 0)] + [
                (0.24 if i % 2 else 0.12, 0.12 * i) for i in range(1, 14)],
                FARBA, "#6B4336", 14)
            parts.append(horn.przesun(x + s * 1.1, 3.6, 0))
            parts.append(rura([(x + s * 1.1, 5.2, 0), (x + s * 1.1, 8, 0)],
                              0.03, STAL, STALOWY, 6))
        parts.append(kratownica(1.2, 0.8, 8.2, 5, 0.08).przesun(x - 4, 0, 0))
        parts.append(kratownica(1.2, 0.8, 8.2, 5, 0.08).przesun(x + 4, 0, 0))
        parts.append(kratownica(0.8, 0.8, 8, 7, 0.07).obroc("z", 90).przesun(
            x + 4, 8.1, 0))
    return razem(parts)


@budynek
def zegar_startowy():
    """Wielki zegar odliczania na trawniku, 8 m; tarcza patrzy na +z."""
    parts = [
        blok(9.4, 0.8, 2.2, BETON, JASNY_BETON, 0.1),
        skrzynka((8.0, 2.3, 0.9), FARBA, "#1D2023", 0.08).przesun(
            0, 2.4, 0),
        skrzynka((8.3, 0.25, 1.0), FARBA, BIALY, 0.05).przesun(0, 3.65, 0)]
    # T-00:00:00 z siedmiu kresek na cyfrę.
    for i in range(6):
        x = -2.3 + 0.95 * i + 0.35 * (i // 2)
        for y in (-0.7, 0.7):
            parts.append(skrzynka((0.5, 0.12, 0.06), LAMPA, "#FFB52E")
                         .przesun(x, 2.4 + y, 0.48))
            for s in (-1, 1):
                parts.append(skrzynka((0.12, 0.56, 0.06), LAMPA, "#FFB52E")
                             .przesun(x + 0.3 * s, 2.4 + y / 2, 0.48))
    for x in (-3.5, -3.1):
        parts.append(skrzynka((0.3, 0.12, 0.06), LAMPA, "#FFB52E")
                     .przesun(x, 2.4, 0.48))
    return razem(parts)


@budynek
def trybuna():
    """Kryta trybuna dla prasy, 40 m; widzowie patrzą na +z."""
    parts = [
        blok(40, 0.5 + 0.45 * k, 1.0, BETON, BETONOWY, 0.03).przesun(
            0, 0, 6 - k) for k in range(12)]
    parts += [
        blok(38, 0.45, 0.4, FARBA, GRANAT, 0.05).przesun(
            0, 0.5 + 0.45 * k, 5.8 - k) for k in range(11)]
    for x in range(-18, 19, 9):
        parts.append(slup(0.2, 10, FARBA, BIALY).przesun(x, 0, -6.2))
        parts.append(slup(0.2, 9, FARBA, BIALY).przesun(x, 0, 4.6))
    parts.append(skrzynka((42, 0.35, 15), BLACHA, BLACHA_BIALA, 0.05)
                 .obroc("x", 5).przesun(0, 9.7, -0.8))
    return razem(parts)


@budynek
def hala_pionowa():
    """Wąska hala, w której rakieta stoi pionowo: 34 x 86 x 38 m."""
    x, y, z = 34.0, 86.0, 38.0
    parts = [
        blok(x, y, z, BLACHA, BLACHA_BIALA, 0.3, (8, 6)),
        attyka(x - 1, z - 1, y, "#C7C9C9", 1.6),
        blok(14, 9, 30, BETON, JASNY_BETON, 0.1, (6, 4)).przesun(24, 0, 0),
        attyka(14, 30, 9).przesun(24, 0, 0),
        wrota(9, 8).przesun(-10, 0, -z / 2 - 0.6)]
    for k in range(9):
        parts.append(skrzynka(
            (18, 8.3, 0.7), BLACHA, "#9FA8AD" if k % 2 else "#AAB2B6", 0.1)
            .przesun(0, 4.4 + 8.6 * k, z / 2 + 0.6 - 0.05 * k))
    for px in (-17, -9.6, 9.6, 17):
        parts.append(blok(1.4, y + 1, 1.2, FARBA, GRANAT, 0.1).przesun(
            px, 0, z / 2))
    for s in (-1, 1):
        for level in (24, 48, 72):
            parts.append(skrzynka((0.4, 2.0, 24), OKNA, "#8D979E", 0,
                                  (2.4, 2)).przesun(
                s * (x / 2 + 0.1), level, 0))
        parts.append(czerwone().przesun(s * 16, y + 1.6, 18))
    return razem(parts)


@budynek
def maszty_flag():
    """Trzy maszty z flagami."""
    parts = []
    for i, colors in enumerate(((BIALY, "#D4213D"), (GRANAT, GRANAT),
                                (BIALY, "#2F5F9E"))):
        x = 5 * (i - 1)
        parts.append(slup(0.08, 14, FARBA, BIALY, 10).przesun(x, 0, 0))
        t = np.linspace(0, 1, 13)
        for half, color in enumerate(colors):
            for a, b in zip(t, t[1:]):
                def at(u, v):
                    return (x + 0.1 + 3.6 * u, 13.6 - v - 0.25 * u,
                            0.32 * u * np.sin(7 * u + i))
                corners = [at(a, 1.1 * half + 1.1), at(b, 1.1 * half + 1.1),
                           at(b, 1.1 * half), at(a, 1.1 * half)]
                parts.append(wielokat(
                    corners, [(0, 1, 2, 3), (3, 2, 1, 0)], TKANINA, color))
    return razem(parts)


def main(names):
    for nazwa, function in BUDYNKI.items():
        if not names or nazwa in names:
            zapisz(nazwa, function())


if __name__ == "__main__":
    main(sys.argv[1:])
