"""Budynki baz na Księżycu, Marsie i innych ciałach bez ziemskiego powietrza.

  python narzedzia/modele/bazy.py [nazwy]

Osie jak w budynki.py: X na wschód, Z na południe, y = 0 to grunt.
"""
import sys

from bryla import *
from budynki import (barierki, blok, czerwone, kolo, kratownica, lampa,
                     razem, schody, slup, stol)
from detale import *

BAZY = {}
REGOLIT, SPIEK, KREMOWY = "#6E6A62", "#8B877E", "#DAD5C8"
POMARANCZ, BLEKIT = "#C8642A", "#5E87A6"


def baza(function):
    """Zapamiętuje model pod nazwą funkcji, z myślnikami."""
    BAZY[function.__name__.replace("_", "-")] = function
    return function


def iluminator(r=0.32):
    """Okrągłe okno w ścianie z = 0, patrzące na +z."""
    ring = tocz([(r, 0), (r + 0.09, 0), (r + 0.09, 0.1), (r, 0.12)], STAL,
                STALOWY, 24)
    glass = tocz([(r, 0.05), (0, 0.05)], LAMPA, "#8A6A42", 24)
    return (ring + glass).obroc("x", 90)


def sluza():
    """Śluza z włazem patrzącym na +z, środek na wysokości 1,5 m."""
    parts = [
        tocz([(1.3, 0), (1.3, 1.5), (1.15, 1.65), (0, 1.65)], ALUMINIUM,
             "#C9CBCB", 40, panels=(1, 0)).obroc("x", 90).przesun(0, 1.5, 0),
        tocz([(0.72, 0), (0.72, 0.1), (0.6, 0.16), (0, 0.18)], FARBA,
             "#D8D8D2", 32).obroc("x", 90).przesun(0, 1.4, 1.62),
        skrzynka((0.5, 0.06, 0.06), STAL, "#C7A03A").przesun(0, 1.4, 1.84),
        lampa(0.12).przesun(0, 2.75, 1.7),
        skrzynka((1.4, 0.08, 1.2), STAL, KRATA_BAZY).przesun(0, 0.42, 2.3),
        schody(1.2, 0.4, 0.9, KRATA_BAZY).obroc("y", 90).przesun(
            0, 0, 3.8),
    ]
    return razem(parts)


KRATA_BAZY = "#7B8085"


def nogi(points, h, r=0.07):
    """Regulowane stopy pod modułem."""
    return razem([
        slup(r, h, STAL, STALOWY, 10).przesun(x, 0, z)
        + tocz([(0.3, 0), (0.3, 0.05), (0.08, 0.12), (0, 0.12)], STAL,
               STALOWY, 14).przesun(x, 0, z) for x, z in points])


@baza
def ladowisko():
    """Płyta ze spieczonego gruntu, 36 m, z kręgiem i światłami; jej wierzch
    jest 0,3 m nad gruntem."""
    parts = [tocz([(20, 0), (18.4, 0.3), (0, 0.3)], BETON, SPIEK, 48,
                  panels=(0, 0))]
    slabs = []
    for r in (4, 8, 12, 16):
        slabs.append(tocz([(r, 0.3), (r, 0.31), (r - 0.06, 0.31)], BETON,
                          "#4A4844", 48))
    for t in np.linspace(0, 360, 13)[:-1]:
        slabs.append(skrzynka((0.06, 0.02, 14), BETON, "#4A4844").przesun(
            0, 0.3, 11).obroc("y", t))
    ring = tocz([(10.4, 0.312), (10.4, 0.314), (9.8, 0.314)], FARBA,
                POMARANCZ, 64)
    cross = [skrzynka((0.6, 0.014, 3), FARBA, POMARANCZ).przesun(
        0, 0.31, 5.2).obroc("y", 90 * i) for i in range(4)]
    lamps = [(slup(0.16, 0.5, FARBA, SZARY, 10)
              + kula(0.15, LAMPA, "#BFE3FF" if i % 2 else "#FFE2B8", 10)
              .przesun(0, 0.6, 0)).przesun(
                  19 * np.sin(t), 0.1, 19 * np.cos(t))
             for i, t in enumerate(np.linspace(0, 2 * np.pi, 25)[:-1])]
    # Wał, który zatrzymuje pył i kamienie wyrzucane przez silniki.
    berm = tocz([(33, 0), (29, 2.3), (27.4, 2.4), (24.6, 0)], TKANINA,
                REGOLIT, 60, 50, zakres=290).obroc("y", 215)
    return razem(parts + slabs + [ring, *cross, *lamps, berm])


@baza
def habitat_walec():
    """Moduł mieszkalny 14 x 4,6 m na nogach, ze śluzą i oknami."""
    r, y = 2.3, 3.0
    hull = tocz(
        [(0, 0), (1.3, 0), (1.35, 0.2), (r, 1.1), (r, 12.9), (1.35, 13.8),
         (1.3, 14), (0, 14)], TKANINA, KREMOWY, 48, panels=(0, 0)
    ).obroc("z", 90).przesun(7, y, 0)
    parts = [hull]
    for x in np.arange(-5.8, 6, 1.45):
        parts.append(pierscien(r, 0, 0.12, 0.05, ALUMINIUM, "#BFC2C2", 48)
                     .obroc("z", 90).przesun(x, y, 0))
    parts.append(nogi([(x, z) for x in (-5, -1.7, 1.7, 5)
                       for z in (-1.6, 1.6)], 1.6, 0.1))
    for x in (-3.6, -0.7, 3.6):
        for turn in (0, 180):
            parts.append(iluminator(0.4).przesun(x, y + 0.2, r).obroc(
                "y", turn))
    parts.append(sluza().skaluj(1, 1, 0.9).przesun(1.45, 0.6, 1.7))
    # Radiatory, przewody i skrzynki na dachu.
    for x in (-4.2, 4.4):
        parts.append(skrzynka((3.6, 0.08, 1.5), FARBA, BIALY, 0.02, (0.4, 0))
                     .obroc("x", 25).przesun(x, y + r + 0.5, 0))
    parts.append(skrzynka((1.4, 0.7, 1.1), ZLOTA_FOLIA, "#D9A441", 0.06)
                 .przesun(-0.8, y + r + 0.3, 0))
    parts.append(slup(0.04, 3.2, STAL, STALOWY, 8).przesun(0.6, y + r, 0))
    parts.append(przewod([(-4, 1.0, -1.9), (-1, 0.8, -2.2), (3, 1.0, -1.9)],
                         0.09, STAL, STALOWY))
    parts.append(lampa(0.14).przesun(-6.0, y + 1.6, 1.9))
    return razem(parts)


@baza
def habitat_kopula():
    """Nadmuchiwana kopuła, 15 m średnicy, z żebrami i śluzą."""
    r = 7.5
    profil = [(r, 0), (r + 0.15, 1.2)] + [
        (r * np.cos(t), 1.2 + 6.2 * np.sin(t))
        for t in np.linspace(0.05, 1.42, 14)]
    dome = tocz(profil, TKANINA, KREMOWY, 48)
    parts = [dome]
    for i in range(12):
        t = 2 * np.pi * i / 12
        parts.append(rura(
            [(np.sin(t) * (p[0] + 0.02), p[1], np.cos(t) * (p[0] + 0.02))
             for p in profil], 0.09, TKANINA, "#B9B4A6", 8))
    parts.append(tocz([(r + 1.3, 0), (r + 1.0, 0.7), (r + 0.1, 0.8)],
                      TKANINA, REGOLIT, 48))
    parts.append(tocz([(1.6, 7.2), (1.7, 7.7), (1.3, 8.1), (0, 8.2)],
                      ALUMINIUM, STALOWY, 32))
    parts.append(tocz([(1.1, 8.15), (0.9, 8.5), (0, 8.7)], SZKLO, "#26333A",
                      24))
    parts.append(sluza().skaluj(1.15).przesun(0, 0, r - 0.6))
    for t in (55, 90, 270, 305):
        parts.append(iluminator(0.45).przesun(0, 2.0, r + 0.02).obroc("y", t))
    return razem(parts)


@baza
def habitat_zasypany():
    """Schron pod trzema metrami gruntu; widać tylko wejście i kominy."""
    mound = tocz([(13, 0), (11, 1.7), (8.6, 3.9), (5.4, 5.3), (0, 5.8)],
                 TKANINA, REGOLIT, 44, 60).skaluj(1.35, 1, 1)
    tunnel = tocz([(1.9, 0), (1.9, 5), (1.75, 5.1), (0, 5.1)], ALUMINIUM,
                  "#B9BBBB", 40, panels=(1, 1)).obroc("x", 90).przesun(
                      0, 1.6, 8.4)
    parts = [mound, tunnel, sluza().przesun(0, 0.1, 13.2)]
    for x, z in ((-5, 1), (4, -2), (7, 2)):
        parts.append(slup(0.35, 1.8, ALUMINIUM, STALOWY, 18).przesun(
            x, 4.6, z))
        parts.append(tocz([(0.55, 0), (0.55, 0.2), (0, 0.45)], ALUMINIUM,
                          STALOWY, 18).przesun(x, 6.4, z))
    parts.append(kratownica(0.7, 0.4, 9, 9, 0.05).przesun(-2, 5.4, -1))
    parts.append(czerwone(0.18).przesun(-2, 14.4, -1))
    return razem(parts)


@baza
def lacznik():
    """Korytarz 10 m wzdłuż x, do łączenia modułów."""
    tube = [(1.25 + (0.12 if i % 2 else 0), 0.25 * i) for i in range(41)]
    return tocz(tube, TKANINA, "#C2BDAE", 32, 60).obroc("z", 90).przesun(
        5, 1.7, 0) + nogi([(x, z) for x in (-3.5, 0, 3.5)
                           for z in (-0.8, 0.8)], 0.9)


@baza
def szklarnia():
    """Szklany tunel z grządkami, 18 m."""
    r, half = 3.4, 9.0
    parts = [blok(18.4, 0.7, 7.4, ALUMINIUM, "#B9BBBB", 0.05, (2, 0))]
    for x in np.arange(-half, half + 0.1, 1.5):
        parts.append(rura([(x, 0.7 + r * np.sin(t), r * np.cos(t))
                           for t in np.linspace(0, np.pi, 17)], 0.07,
                          ALUMINIUM, "#D9DBDB", 8))
    for t in np.linspace(0.3, np.pi - 0.3, 6):
        parts.append(rura([(-half, 0.7 + r * np.sin(t), r * np.cos(t)),
                           (half, 0.7 + r * np.sin(t), r * np.cos(t))],
                          0.05, ALUMINIUM, "#D9DBDB", 8))
    # Siatki nie mają przezroczystości, więc szyby to pasy między żebrami.
    random = np.random.default_rng(4)
    for z in (-2.1, 0, 2.1):
        parts.append(blok(17, 0.5, 1.3, FARBA, "#6B6F70", 0.04).przesun(
            0, 0.7, z))
        for x in np.arange(-8, 8.1, 0.5):
            size = random.uniform(0.3, 0.6)
            parts.append(kula(size, TRAWA, random.choice(
                ["#4E7A33", "#6B8F3C", "#3C6B3A"]), 8).skaluj(
                    1, random.uniform(0.7, 1.6), 1).przesun(x, 1.3, z))
    for z in (-1, 1):
        parts.append(skrzynka((16, 0.08, 0.3), LAMPA, "#F3C6FF").przesun(
            0, 3.6, z))
    parts.append(sluza().obroc("y", 90).przesun(8.9, 0, 0))
    return razem(parts)


@baza
def pole_sloneczne():
    """Sześć obrotowych paneli w dwóch rzędach."""
    parts = []
    for x in (-9, 0, 9):
        for z in (-5, 5):
            wing = skrzynka((7.6, 0.07, 4.2), OGNIWA, "#B9BBBB").przesun(
                0, 0, 0)
            wing += razem([skrzynka((0.08, 0.12, 4.3), ALUMINIUM, STALOWY)
                           .przesun(px, -0.06, 0)
                           for px in (-3.8, -1.3, 1.3, 3.8)])
            parts.append(wing.obroc("x", 38).przesun(x, 2.5, z))
            parts.append(slup(0.12, 2.4, STAL, STALOWY, 12).przesun(x, 0, z))
            parts.append(tocz([(0.7, 0), (0.6, 0.12), (0.12, 0.3)], STAL,
                              STALOWY, 20).przesun(x, 0, z))
            parts.append(rura([(x, 0.05, z), (x + 1, 0.03, 0)], 0.04, GUMA,
                              CZARNY, 6))
    parts.append(rura([(-12, 0.05, 0), (12, 0.05, 0)], 0.06, GUMA, CZARNY, 6))
    return razem(parts)


@baza
def reaktor():
    """Reaktor w wykopie z rozłożonym parasolem radiatorów."""
    parts = [tocz([(6, 0), (4.6, 1.4), (3.6, 1.5), (2.4, 0.1)], TKANINA,
                  REGOLIT, 36, 60),
             slup(0.8, 2.4, STAL, "#8B8D8E", 32),
             tocz([(0.8, 2.4), (1.1, 2.6), (1.1, 3.8), (0.5, 4.2), (0, 4.2)],
                  STAL, STALOWY, 32),
             czerwone(0.16).przesun(0, 9.2, 0),
             slup(0.12, 5, STAL, STALOWY, 12).przesun(0, 4.2, 0)]
    for i in range(12):
        fin = skrzynka((1.7, 0.05, 6.4), FARBA, "#E6E5E0", 0.01, (0.28, 0))
        parts.append(fin.obroc("x", 12).przesun(0, 5.4, 4.0).obroc(
            "y", 30 * i))
        parts.append(pret((0, 8.6, 0), (0, 4.9, 6.6), 0.05, STAL, STALOWY)
                     .obroc("y", 30 * i))
    return razem(parts)


@baza
def lazik():
    """Hermetyczny łazik na sześciu kołach, wzdłuż z."""
    cabin = tocz(luk((0, 0.8), 1.15, -90, 0, 6)
                 + luk((0, 3.4), 1.15, 0, 90, 6), FARBA, BIALY, 36,
                 panels=(0.9, 0.9)).obroc("x", 90).przesun(0, 2.0, -2.2)
    parts = [cabin, skrzynka((1.7, 0.3, 4.6), ALUMINIUM, STALOWY, 0.04)
             .przesun(0, 1.0, 0)]
    nose = [skrzynka((0.85, 0.75, 0.08), SZKLO, "#161C20", 0.02).obroc(
        "x", -24).obroc("y", s * 24).przesun(s * 0.46, 2.35, -2.14)
        for s in (-1, 1)]
    for s in (-1, 1):
        parts.append(iluminator(0.26).obroc("y", s * 90).przesun(
            s * 1.14, 2.2, -0.4))
        for z in (-1.9, 0, 1.9):
            parts.append(kolo(0.62, 0.5).przesun(s * 1.55, 0.62, z))
            parts.append(silownik((s * 0.6, 1.0, z), (s * 1.3, 0.7, z),
                                  0.06))
        parts.append(lampa(0.11).przesun(s * 0.75, 1.35, -2.4))
    parts.append(skrzynka((2.0, 0.05, 1.9), OGNIWA, "#B9BBBB").przesun(
        0, 3.25, 0.4))
    parts.append(slup(0.03, 1.4, STAL, STALOWY, 6).przesun(0.8, 3.0, 1.6))
    parts.append(skrzynka((1.5, 1.0, 0.7), ZLOTA_FOLIA, "#D9A441", 0.05)
                 .przesun(0, 1.9, 2.4))
    return razem(parts + nose)


@baza
def wytwornia_paliwa():
    """Aparatura, która robi paliwo z miejscowych surowców."""
    parts = [blok(16, 0.4, 10, ALUMINIUM, "#9EA1A2", 0.05, (2, 2))]
    for x in (-5.5, -2.4, 0.7):
        parts.append(tocz(luk((0, 1.3), 1.3, -90, 0, 6)
                          + luk((0, 5.2), 1.3, 0, 90, 6), SREBRNA_FOLIA,
                          SREBRNY, 36).przesun(x, 0.7, -2.6))
    parts.append(blok(5, 3.2, 3.4, FARBA, BIALY, 0.1, (1.25, 1.6)).przesun(
        -4.5, 0.4, 2.4))
    parts.append(slup(0.7, 6.5, STAL, "#B7B4AE", 28).przesun(1.4, 0.4, 2.4))
    parts.append(slup(0.45, 8.2, STAL, "#B7B4AE", 24).przesun(3.3, 0.4, 2.2))
    for y in (2, 4, 6):
        parts.append(pierscien(0.7, y, 0.14, 0.08).przesun(1.4, 0.4, 2.4))
    parts.append(kula(1.7, FARBA, BIALY, 36).przesun(6, 2.4, -2.2))
    parts.append(razem([slup(0.1, 2, STAL, STALOWY, 8).przesun(
        6 + 1.2 * np.sin(t), 0.4, -2.2 + 1.2 * np.cos(t))
        for t in (0.5, 2.6, 4.7)]))
    for pts in ([(-2, 2.6, 2.4), (0, 3.4, 2.4), (0.8, 3.2, 2.4)],
                [(1.4, 6.9, 2.4), (2.4, 7.8, 2.3), (3.3, 8.6, 2.2)],
                [(3.7, 1.4, 2), (5, 1.2, 0), (6, 1.0, -1.2)],
                [(-5.5, 6.9, -2.6), (-3, 7.6, -2.6), (0.7, 6.9, -2.6)]):
        parts.append(przewod(pts, 0.13, STAL, STALOWY))
    for z in (-1.2, 0, 1.2):
        parts.append(skrzynka((0.06, 2.4, 1.0), FARBA, BIALY, 0, (0, 0.2))
                     .przesun(7.4, 1.8, 2.6 + z))
    parts.append(barierki(7.9, 4.9, 0.4))
    parts.append(lampa(0.16).przesun(-2, 3.9, 4.2))
    return razem(parts)


@baza
def wiertnia():
    """Wiertnica na płozach, 14 m."""
    parts = [kratownica(3.4, 1.0, 14, 9, 0.12, POMARANCZ),
             blok(6, 0.6, 5, STAL, KRATA_BAZY, 0.05),
             slup(0.16, 14.6, STAL, STALOWY, 14),
             tocz([(0.7, 6.4), (0.8, 6.6), (0.8, 7.8), (0.5, 8.1), (0, 8.1)],
                  FARBA, "#3B4146", 24),
             blok(2, 1.9, 1.6, FARBA, BIALY, 0.08, (0.5, 0)).przesun(
                 3.4, 0.6, 0.6),
             czerwone(0.2).przesun(0, 14.4, 0)]
    pipes = [slup(0.11, 6, STAL, "#A39C90", 10).obroc("x", -6).przesun(
        -1.9 + 0.28 * i, 0.6, -1.9) for i in range(6)]
    heap = tocz([(3.2, 0), (1.6, 1.0), (0.4, 1.6), (0, 1.65)], TKANINA,
                REGOLIT, 24, 60).przesun(-5.2, 0, 1)
    return razem(parts + pipes + [heap])


@baza
def antena_bazy():
    """Czasza 4 m na maszcie i skrzynka nadajnika."""
    from budynki import antena
    return razem([antena(2.6).przesun(0, 3, 0),
                  kratownica(1.6, 1.3, 3.1, 3, 0.07),
                  blok(1.2, 1.2, 0.8, ZLOTA_FOLIA, "#D9A441", 0.05).przesun(
                      1.8, 0, 0)])


@baza
def ekran_cieplny():
    """Wielki lustrzany parasol nad modułem, przeciw blisko stojącej
    gwieździe."""
    parts = []
    for layer in range(3):
        y = 11 + 0.5 * layer
        size = 15 - 0.6 * layer
        ring = [(size * np.cos(t) * 1.3, size * np.sin(t))
                for t in np.linspace(0, 2 * np.pi, 25)[:-1]]
        parts.append(wytlocz(ring, 0.05, SREBRNA_FOLIA, SREBRNY).obroc(
            "x", 90).przesun(0, y, 0))
    for x in (-13, 0, 13):
        for z in (-9, 9):
            parts.append(kratownica(1.0, 0.8, 11.6, 10, 0.07).przesun(
                x, 0, z))
    return razem(parts)


@baza
def kula_cisnieniowa():
    """Gruba tytanowa kula na nogach, na planetę o miażdżącym powietrzu."""
    r, y = 3.6, 6.2
    parts = [kula(r, STAL, TYTAN, 56, (1.8, 1.8)).przesun(0, y, 0),
             pierscien(r, -0.25, 0.5, 0.22, STAL, "#A8A39B").przesun(0, y, 0)]
    parts.append(sruby(r + 0.24, y, 40, 0.07))
    for i in range(6):
        leg = pret((0, y - 0.4, r + 0.1), (0, 0.4, r + 2.4), 0.42, STAL,
                   "#8F8B86")
        foot = tocz([(1.0, 0), (1.0, 0.18), (0.3, 0.5), (0, 0.5)], STAL,
                    "#8F8B86", 24).przesun(0, 0, r + 2.4)
        parts.append((leg + foot).obroc("y", 60 * i))
    for t in (30, 90, 150, 210, 270, 330):
        parts.append(iluminator(0.28).skaluj(1, 1, 2.2).przesun(
            0, y + 0.9, r - 0.12).obroc("y", t))
    parts.append(tocz([(1.2, 0), (1.2, 2.2), (0, 2.2)], STAL, TYTAN, 32)
                 .przesun(0, y - r - 2.0, 0))
    # Radiator chłodziarki i przewody.
    for i in range(9):
        parts.append(tocz([(1.0, 0), (1.5, 0), (1.5, 0.06), (1.0, 0.06)],
                          STAL, "#C46A3A", 36).przesun(
                              0, y + r - 0.2 + 0.22 * i, 0))
    parts.append(slup(1.0, 2.4, STAL, TYTAN, 28).przesun(0, y + r - 0.4, 0))
    parts.append(lampa(0.2).przesun(0, y - 1.2, r - 0.2))
    return razem(parts)


@baza
def obserwatorium():
    """Kopuła z teleskopem w szczelinie."""
    r = 6.0
    parts = [tocz([(r + 0.2, 0), (r + 0.2, 4.4), (r + 0.5, 4.5),
                   (r + 0.5, 5.0), (r, 5.0)], FARBA, BIALY, 56,
                  panels=(1.6, 2.2))]
    shell = tocz(luk((0, 5), r, 0, 90, 14), FARBA, "#E9E9E5", 56,
                 panels=(1.5, 0), zakres=332).obroc("y", 14)
    inner = shell.kopia()
    inner.faces = inner.faces[:, ::-1].copy()
    inner.normals = -inner.normals
    inner.points = inner.points * (0.985, 1, 0.985)
    tube = tocz([(1.5, 0), (1.5, 5.6), (1.35, 5.6), (1.35, 0.4), (0, 0.4)],
                FARBA, "#3A4147", 36).obroc("x", 42).przesun(0, 5.4, 0)
    parts += [shell, inner, tube, sluza().przesun(4.3, 0, 4.2)]
    for s in (-1, 1):
        parts.append(rura([(s * 0.0 + np.sin(np.radians(s * 14)) * r
                            * np.cos(t), 5 + r * np.sin(t),
                            np.cos(np.radians(14)) * r * np.cos(t))
                           for t in np.linspace(0, 1.4, 14)], 0.12, STAL,
                          STALOWY, 8))
    return razem(parts)


@baza
def skrzynie():
    """Ładunek ustawiony obok lądowiska."""
    random = np.random.default_rng(7)
    parts = []
    for i in range(9):
        w, h, d = random.uniform((1, 0.8, 1), (2.4, 1.6, 1.8))
        kind, color = [(FARBA, BIALY), (ZLOTA_FOLIA, "#D9A441"),
                       (ALUMINIUM, STALOWY), (FARBA, POMARANCZ)][i % 4]
        parts.append(blok(w, h, d, kind, color, 0.06).obroc(
            "y", random.uniform(-14, 14)).przesun(
                -4 + 3.6 * (i % 3), 0, -3.4 + 3.2 * (i // 3)))
    return razem(parts)


@baza
def flaga():
    """Flaga na poprzeczce, bo bez powietrza sama nie powiewa."""
    parts = [slup(0.03, 2.4, STAL, STALOWY, 8),
             pret((0, 2.36, 0), (1.3, 2.36, 0), 0.025, STAL, STALOWY)]
    t = np.linspace(0, 1, 11)
    for half, color in enumerate((BIALY, "#D4213D")):
        for a, b in zip(t, t[1:]):
            wave = [0.05 * np.sin(9 * v) for v in (a, b)]
            y = 2.34 - 0.4 * half
            corners = [(1.28 * a, y - 0.4, wave[0]),
                       (1.28 * b, y - 0.4, wave[1]),
                       (1.28 * b, y, wave[1]), (1.28 * a, y, wave[0])]
            parts.append(wielokat(corners, [(0, 1, 2, 3), (3, 2, 1, 0)],
                                  TKANINA, color))
    return razem(parts)


@baza
def platforma_na_palach():
    """Podest 30 x 30 m na palach wbitych w lód; góra 4 m nad gruntem."""
    parts = [stol(9, 1.2, 3.4, 2.8).przesun(0, 4, 0)]
    for x in (-10.5, 10.5):
        parts.append(skrzynka((9, 0.5, 30), STAL, KRATA_BAZY, 0.05, (3, 0))
                     .przesun(x, 3.7, 0))
    for z in (-10.5, 10.5):
        parts.append(skrzynka((12, 0.5, 9), STAL, KRATA_BAZY, 0.05, (3, 0))
                     .przesun(0, 3.7, z))
    for x in (-13, -6.5, 6.5, 13):
        for z in (-13, -6.5, 6.5, 13):
            parts.append(slup(0.35, 3.6, STAL, "#8F8B86", 16).przesun(
                x, 0, z))
    parts.append(barierki(14.9, 14.9, 3.95))
    for x in (-14.5, 14.5):
        for z in (-14.5, 14.5):
            parts.append(slup(0.08, 4.5, STAL, STALOWY, 8).przesun(
                x, 3.9, z))
            parts.append(lampa(0.25).przesun(x, 8.6, z))
    parts.append(schody(1.4, 3.9, 6).obroc("y", 180).przesun(
        21, 0, 6))
    return razem(parts)


@baza
def maszt_swiatel():
    """Składany maszt z lampami, 8 m."""
    parts = [kratownica(0.6, 0.45, 7.4, 9, 0.045)]
    for t in (0, 120, 240):
        parts.append(pret((0, 2.2, 0.3), (0, 0, 2.2), 0.06, STAL, STALOWY)
                     .obroc("y", t))
        parts.append((skrzynka((0.7, 0.4, 0.14), FARBA, SZARY, 0.02)
                      + skrzynka((0.6, 0.32, 0.04), LAMPA, "#EAF2FF").przesun(
                          0, 0, 0.08)).obroc("x", 25).przesun(
                              0, 7.7, 0.4).obroc("y", t))
    return razem(parts)


@baza
def sonda_historyczna():
    """Stary lądownik, zostawiony jako pamiątka: kosz, kula i nogi."""
    parts = [kula(0.55, STAL, TYTAN, 32).przesun(0, 1.1, 0),
             tocz([(1.0, 0.1), (1.05, 0.2), (1.05, 0.32), (0.7, 0.35)], STAL,
                  "#8F8B86", 36),
             tocz([(1.1, 1.75), (1.15, 1.8), (0.4, 1.86)], STAL, TYTAN, 36),
             slup(0.4, 1.0, STAL, TYTAN, 20).przesun(0, 1.5, 0),
             rura([(0.33 * np.sin(6 * t), 2.5 + 0.5 * t,
                    0.33 * np.cos(6 * t)) for t in np.linspace(0, 2, 40)],
                  0.03, STAL, MIEDZ, 6)]
    parts.append(pret((0, 0.3, 0.9), (0, 1.0, 0.45), 0.07, STAL, TYTAN)
                 .wokol(6))
    return razem(parts)


def main(names):
    for nazwa, function in BAZY.items():
        if not names or nazwa in names:
            zapisz(nazwa, function())


if __name__ == "__main__":
    main(sys.argv[1:])
