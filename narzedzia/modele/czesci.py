"""Modele i dane części rakiet. Uruchomienie zapisuje wszystkie:

  python narzedzia/modele/czesci.py            (albo nazwy wybranych)

Część w stosie stoi na y = 0, a przyczepiona z boku ma środek w miejscu
styku i patrzy w +Z.
"""
import json
import sys

import numpy as np

from bryla import *
from detale import *

PARTS = FOLDER.parent / "parts"
CZESCI = {}


def czesc(nazwa, name, kind, about, **dane):
    """Rejestruje funkcję, która modeluje część o tych danych."""
    def add(function):
        CZESCI[nazwa] = (function, dict(
            name=name, about=about, kind=kind, model=nazwa, **dane))
        return function
    return add


def kolo_dysz(promien, ile, obrot=0):
    """Środki dysz: jedna na osi i reszta w kręgu, obrót w stopniach."""
    katy = np.radians(obrot + 360 * np.arange(ile) / ile)
    return [[0, 0, 0]] + [
        [round(promien * float(np.sin(k)), 3), 0,
         round(promien * float(np.cos(k)), 3)] for k in katy]


def obwod(r, y, h, material, color, wystaje=0.004):
    """Namalowany pas."""
    return tocz([(r + wystaje, y), (r + wystaje, y + h)],
                material, color, 96)


def okno(szer, wys, r_kadluba=None):
    """Okno z grubą ramą; płaskie, w płaszczyźnie z = 0."""
    n = 24
    t = np.linspace(0, 2 * np.pi, n, endpoint=False)
    def oval(sx, sy):
        c, s = np.cos(t), np.sin(t)
        return np.stack([np.sign(c) * np.abs(c) ** 0.6 * sx,
                         np.sign(s) * np.abs(s) ** 0.6 * sy], 1)
    frame = wytlocz(oval(szer / 2 + 0.05, wys / 2 + 0.05), 0.05,
                    ALUMINIUM, "#77797C", 0.015)
    glass = wytlocz(oval(szer / 2, wys / 2), 0.062, SZKLO, "#0A0D12", 0.005)
    return frame + glass


# ---------------------------------------------------------------- kapsuły

@czesc("kapsula-orzel", "Kapsuła Orzeł", "Capsule",
       "Trzyosobowa kapsuła. Sama wraca tępym dnem do przodu.",
       length=3.3, radius=1.95, mass=5600, charge=36000, power=-450,
       heatLimit=2400)
def kapsula_orzel():
    r, slope = 1.95, np.radians(32.5)
    top_r = 0.72
    top = 0.32 + (r - 0.1 - top_r) / np.tan(slope)
    shell = tocz(
        [(r - 0.02, 0.02), (r + 0.02, 0.1), (r, 0.22), (r - 0.1, 0.32),
         (top_r, top)], FARBA, "#D9D8D3", 96, panels=(1.02, 0.74))
    result = shell
    # Dolny pas z odsłoniętą osłoną.
    result += tocz(
                   [(0, -0.24), (0.7, -0.21), (1.3, -0.13), (1.75, -0.03),
                    (r - 0.02, 0.02)], ABLATOR, "#4A3A2C", 96)
    result += pierscien(r + 0.005, 0.09, 0.05, 0.014, STAL, STALOWY, 96)
    # Tunel z włazem i portem.
    result += tocz(
        [(top_r, top), (top_r + 0.05, top + 0.03), (top_r + 0.05, top + 0.12),
         (top_r - 0.04, top + 0.17), (top_r - 0.04, top + 0.42),
         (top_r - 0.12, top + 0.5), (0.44, top + 0.5), (0.42, top + 0.44),
         (0, top + 0.44)], ALUMINIUM, "#A9ABAE", 64)
    result += sruby(top_r + 0.05, top + 0.075, 36, 0.014)
    for a in (0, 120, 240):
        petal = wytlocz(
            [(-0.16, 0), (0.16, 0), (0.09, 0.2), (-0.09, 0.2)], 0.04,
            STAL, STALOWY, 0.01).obroc("x", -14)
        result += petal.przesun(0, top + 0.47, 0.5).obroc("y", a)

    def na_stozku(mesh, height, turn, out=0.0):
        """Kładzie płaski element na ścianie stożka."""
        radius = r - 0.1 - (height - 0.32) * np.tan(slope) + out
        return mesh.obroc("x", -np.degrees(slope)).przesun(
            0, height, radius).obroc("y", turn)

    # Właz boczny z oknem, okna do cumowania i boczne.
    door = wytlocz([(-0.42, -0.48), (0.42, -0.48), (0.36, 0.48),
                    (-0.36, 0.48)], 0.05, FARBA, "#CFCEC8", 0.02)
    door += wytlocz([(-0.45, -0.51), (0.45, -0.51), (0.39, 0.51),
                     (-0.39, 0.51)], 0.02, ALUMINIUM, "#55575A", 0.005)
    door += okno(0.24, 0.24).przesun(0, 0.14, 0.012)
    door += skrzynka((0.2, 0.05, 0.05), STAL, STALOWY, 0.01).przesun(
        0.12, -0.24, 0.04)
    result += na_stozku(door, 1.12, 0)
    for turn in (52, -52):
        result += na_stozku(okno(0.34, 0.26), 1.5, turn, 0.005)
    for turn in (27, -27):
        result += na_stozku(okno(0.2, 0.3), 1.78, turn, 0.005)
    # Silniczki w parach, zagłębione w poszyciu.
    port = tocz([(0.085, -0.02), (0.085, 0.02), (0.06, 0.02), (0.03, -0.03),
                 (0, -0.03)], DYSZA, "#3B3631", 24).obroc("x", 90)
    plate = wytlocz([(-0.24, -0.13), (0.24, -0.13), (0.24, 0.13),
                     (-0.24, 0.13)], 0.03, STAL, "#8B8D90", 0.01)
    pod = plate + port.przesun(-0.11, 0, 0.018) + port.przesun(0.11, 0, 0.018)
    for turn in (90, 180, 270):
        result += na_stozku(pod, 0.62, turn)
        result += na_stozku(pod.obroc("z", 90), 2.02, turn + 30)
    # Poręcze, anteny i znaki.
    for turn in (14, -14):
        result += na_stozku(porecze(0, -0.3, 0.6), 1.12, turn)
    for turn in (150, 210, 330):
        ant = walec(0.09, 0.03, FARBA, "#B9B6AC", 0.01, 24).obroc("x", 90)
        result += na_stozku(ant, 0.95, turn)
    stripe = wytlocz([(-0.36, -0.12), (0.36, -0.12), (0.36, 0.12),
                      (-0.36, 0.12)], 0.012, FARBA, "#B3202A", 0)
    result += na_stozku(stripe, 0.85, 135)
    white = wytlocz([(-0.36, -0.12), (0.36, -0.12), (0.36, 0.12),
                     (-0.36, 0.12)], 0.012, FARBA, "#F2F1EC", 0)
    result += na_stozku(white, 1.02, 135, -0.002)
    return result


@czesc("kapsula-iskierka", "Kapsuła Iskierka", "Capsule",
       "Ciasna kapsuła dla jednej osoby, z karbowanej blachy.",
       length=2.3, radius=1.0, mass=1350, charge=7200, power=-120,
       heatLimit=2300)
def kapsula_iskierka():
    r = 1.0
    result = tocz([(0, -0.1), (0.5, -0.07), (0.85, 0.0), (r, 0.08)],
                  ABLATOR, "#5A4632", 72)
    result += pierscien(r, 0.07, 0.07, 0.012, STAL)
    # Płyty z żebrami: czarny nikiel, jak na pierwszych kapsułach.
    result += tocz([(r, 0.12), (0.98, 0.2), (0.45, 1.5)],
                   BLACHA, "#24262A", 72, panels=(0.52, 0.42))
    result += pierscien(0.45, 1.46, 0.08, 0.02, STAL, TYTAN)
    result += tocz([(0.44, 1.52), (0.44, 2.02), (0.36, 2.12), (0.36, 2.26),
                    (0.3, 2.3), (0, 2.3)], BLACHA, "#2A2C30", 48,
                   panels=(0.3, 0.25))
    angle = np.degrees(np.arctan(0.53 / 1.3))

    def on_wall(mesh, h, turn, out=0.0):
        rr = 0.98 - (h - 0.2) * 0.53 / 1.3 + out
        return mesh.obroc("x", -angle).przesun(0, h, rr).obroc("y", turn)
    result += on_wall(okno(0.2, 0.34), 1.18, 0, 0.005)
    door = wytlocz([(-0.3, -0.34), (0.3, -0.34), (0.22, 0.34),
                    (-0.22, 0.34)], 0.03, FARBA, "#303338", 0.008)
    for x in (-0.2, -0.07, 0.07, 0.2):
        door += skrzynka((0.05, 0.56, 0.03), STAL, "#3A3D42", 0.01).przesun(
            x * 0.9, 0, 0.012)
    result += on_wall(door, 0.75, 70)
    result += on_wall(okno(0.14, 0.14), 0.95, -40, 0.0)
    for turn in (90, 210, 330):
        result += on_wall(
            tocz([(0.05, -0.01), (0.05, 0.012), (0.025, -0.012), (0, -0.012)],
                 DYSZA, "#4B453E", 20).obroc("x", 90), 0.36, turn)
    # Trzy silniki hamujące na pasach pod osłoną.
    pack = walec(0.36, 0.2, FARBA, "#55585C", 0.03, 32).przesun(0, -0.32, 0)
    for a in (0, 120, 240):
        pack += dysza(0.05, 0.13, 0.2).przesun(0, -0.46, 0.18).obroc("y", a)
    for a in (60, 180, 300):
        pack += pret((0, -0.2, 0.3), (0, 0.1, 1.01), 0.05, STAL,
                     STALOWY).obroc("y", a)
    return result + pack


@czesc("kabina-ladownika", "Kabina lądownika", "Capsule",
       "Lekka kabina dwuosobowa. Tylko do próżni, bez osłony cieplnej.",
       length=2.6, radius=1.6, mass=2200, charge=28000, power=-250,
       heatLimit=900)
def kabina_ladownika():
    # Wielościenny kadłub: przednia ściana ze skośnymi oknami.
    def bryla_scian(front, back, low, high, color, material=FARBA):
        points = [(*p, z) for p, z in
                  [(q, -back) for q in low] + [(q, front) for q in high]]
        n = len(low)
        faces = [tuple(range(n))[::-1], tuple(range(n, 2 * n))]
        faces += [(i, (i + 1) % n, n + (i + 1) % n, n + i)
                  for i in range(n)]
        return wielokat(points, faces, material, color, (0.6, 0.6))
    big = [(-1.35, 0.35), (-0.8, 0.12), (0.8, 0.12), (1.35, 0.35),
           (1.35, 1.6), (0.85, 2.15), (-0.85, 2.15), (-1.35, 1.6)]
    small = [(-1.0, 0.5), (-0.6, 0.3), (0.6, 0.3), (1.0, 0.5),
             (1.0, 1.3), (0.62, 1.9), (-0.62, 1.9), (-1.0, 1.3)]
    result = bryla_scian(1.35, 0.7, big, small, "#A9ABA9", ALUMINIUM)
    rear = bryla_scian(-0.6, 1.5, big, big, "#1F2124", FARBA)
    result += rear
    result += skrzynka((1.7, 1.2, 0.5), ZLOTA_FOLIA, ZLOTY, 0.08).przesun(
        0, 1.1, -1.6)
    for side in (-1, 1):
        # Trójkątne okna patrzące w dół, na lądowisko.
        window = wytlocz([(0, -0.34), (0.36, 0.2), (-0.3, 0.26)], 0.05,
                         SZKLO, "#090B10", 0.01)
        frame = wytlocz([(0.0, -0.42), (0.45, 0.24), (-0.38, 0.32)], 0.04,
                        FARBA, "#2A2C2F", 0.01)
        w = (window + frame).skaluj(side, 1, 1).obroc("x", 8)
        result += w.przesun(side * 0.5, 1.28, 1.36)
        tank = kula(0.52, ZLOTA_FOLIA, ZLOTY, 40).skaluj(1, 1.05, 1)
        result += tank.przesun(side * 1.55, 1.0, -0.55)
        result += rcs(0.13).obroc("y", 90 * side).przesun(
            side * 1.42, 1.72, 0.6)
        result += pret((side * 1.35, 1.6, 0.35), (side * 1.42, 1.72, 0.6),
                       0.06, ALUMINIUM, STALOWY)
    hatch = wytlocz([(-0.38, -0.4), (0.38, -0.4), (0.38, 0.4),
                     (-0.38, 0.4)], 0.06, ALUMINIUM, "#C3C4C2", 0.03)
    result += hatch.przesun(0, 0.72, 1.36)
    result += skrzynka((0.04, 0.24, 0.05), STAL, STALOWY, 0.01).przesun(
        0.28, 0.72, 1.42)
    # Port cumowniczy na dachu, radar i antena.
    result += walec(0.48, 0.36, ALUMINIUM, "#97999C", 0.05, 48).przesun(
        0, 2.1, -0.35)
    result += tocz([(0.4, 2.46), (0.12, 2.2), (0, 2.2)], FARBA, "#2B2D30", 40
                   ).przesun(0, 0.0, -0.35)
    dish = tocz([(0, 0), (0.18, 0.03), (0.32, 0.12), (0.33, 0.125),
                 (0.18, 0.05), (0, 0.02)][::-1], FARBA, BIALY, 32)
    result += dish.obroc("x", 70).przesun(0.35, 2.3, 0.75)
    result += rura([(0.35, 2.05, 0.6), (0.35, 2.3, 0.7)], 0.03, STAL, STALOWY)
    # Podstawa w złotej folii.
    base = wytlocz(
        [(np.cos(a) * 1.5, np.sin(a) * 1.5) for a in
         np.linspace(0, 2 * np.pi, 8, endpoint=False) + np.pi / 8],
        0.16, ZLOTA_FOLIA, ZLOTY, 0.03).obroc("x", 90)
    return result + base.przesun(0, 0.1, 0)


@czesc("rdzen-sondy", "Rdzeń sondy Wróbel", "Probe",
       "Komputer z autopilotem w ośmiokątnym pudle pod złotą folią.",
       length=0.62, radius=0.62, mass=160, charge=3600, power=-35)
def rdzen_sondy():
    a = np.linspace(0, 2 * np.pi, 8, endpoint=False) + np.pi / 8
    ring = [(np.cos(t) * 0.62, np.sin(t) * 0.62) for t in a]
    result = wytlocz(ring, 0.5, ZLOTA_FOLIA, ZLOTY, 0.025).obroc(
        "x", -90).przesun(0, 0.31, 0)
    result += walec(0.45, 0.06, ALUMINIUM, STALOWY, 0.01).przesun(0, 0.56, 0)
    result += walec(0.45, 0.06, ALUMINIUM, STALOWY, 0.01)
    for i in range(8):
        turn = 45 * i
        if i % 2:
            # Żaluzje chłodzące elektronikę.
            panel = skrzynka((0.34, 0.36, 0.02), ALUMINIUM, "#C9CBCE", 0.004)
            for y in np.linspace(-0.14, 0.14, 7):
                panel += skrzynka((0.3, 0.03, 0.02), ALUMINIUM, "#9FA2A6",
                                  0.004).obroc("x", 28).przesun(0, y, 0.015)
        else:
            panel = skrzynka((0.2, 0.2, 0.09), FARBA, "#2B2D31", 0.012)
            panel += walec(0.035, 0.03, STAL, STALOWY, 0.004, 16).obroc(
                "x", 90).przesun(0.05, 0.03, 0.045)
        result += panel.przesun(0, 0.31, 0.585).obroc("y", turn)
    for turn in (30, 150, 270):
        result += pret((0, 0.05, 0.63), (0, 0.57, 0.63), 0.022, WEGIEL,
                       GRAFIT).obroc("y", turn)
    tracker = tocz([(0.05, 0), (0.05, 0.12), (0.075, 0.2), (0.068, 0.2),
                    (0.04, 0.13), (0, 0.13)], FARBA, "#17181A", 24)
    result += tracker.obroc("x", 35).przesun(0.2, 0.6, 0.2)
    return result + tracker.obroc("x", 35).przesun(-0.2, 0.6, 0.2)


# --------------------------------------------------------------- moduły

@czesc("modul-serwisowy", "Moduł serwisowy", "Tank",
       "Paliwo, tlen i chłodnice dla kapsuły, razem z silnikiem.",
       length=4.0, radius=1.85, mass=6200, fuel=18400, thrust=91000,
       isp=314, exit=0.75, charge=80000, power=900, flame="Hypergolic",
       nozzles=[[0, -0.32, 0]])
def modul_serwisowy():
    r = 1.85
    result = tocz([(0, 0.9), (r - 0.05, 0.9), (r, 0.95), (r, 3.94),
                   (r - 0.05, 4.0), (0, 4.0)], ALUMINIUM, "#C8CACC", 96,
                  panels=(0.97, 1.0))
    for y in (0.95, 3.8):
        result += pierscien(r, y, 0.08, 0.016)
        result += sruby(r + 0.012, y + 0.04, 60, 0.01)
    # Chłodnice: białe płaty z rurkami.
    for turn in (0, 90, 180, 270):
        plate = tocz([(r + 0.02, 1.2), (r + 0.035, 1.22), (r + 0.035, 2.35),
                      (r + 0.02, 2.37)], FARBA, "#F1F0EB", 20, zakres=52)
        for y in np.linspace(1.3, 2.27, 10):
            plate += tocz([(r + 0.034, y - 0.012), (r + 0.047, y),
                           (r + 0.034, y + 0.012)], FARBA, "#E3E2DC", 20,
                          zakres=52)
        result += plate.obroc("y", turn - 26)
        result += rcs(0.16).przesun(0, 3.1, r + 0.01).obroc("y", turn + 45)
        box = skrzynka((0.7, 0.5, 0.05), FARBA, "#B9BABB", 0.015)
        box += skrzynka((0.5, 0.03, 0.03), STAL, STALOWY).przesun(0, 0.1, 0.03)
        result += box.przesun(0, 2.95, r).obroc("y", turn)
    result += drabina_przewodow(r, 1.0, 3.75, 0.22, 0.09).obroc("y", 40)
    skirt = tocz([(0.3, 0.86), (r - 0.03, 0.9)], ZLOTA_FOLIA, "#C89B45", 64)
    result += skirt
    result += dysza(0.16, 0.78, 1.25, color="#6E6A66").przesun(0, -0.32, 0)
    return result + pierscien(0.3, 0.8, 0.12, 0.05, STAL)


@czesc("modul-mieszkalny", "Moduł mieszkalny", "Structure",
       "Ciśnieniowy dom na orbicie: koje, stół i osłona od okruchów.",
       length=6.4, radius=2.1, mass=11500, charge=20000, power=-600)
def modul_mieszkalny():
    r = 2.1
    result = tocz(
        [(0.85, 0), (0.85, 0.18), (1.0, 0.24), (r - 0.08, 0.95),
         (r, 1.1), (r, 5.3), (r - 0.08, 5.45), (1.0, 6.16), (0.85, 6.22),
         (0.85, 6.4), (0, 6.4)], FARBA, "#E6E5E0", 96, panels=(1.1, 0.7))
    result += tocz([(0, 0), (0.85, 0)], ALUMINIUM, "#8C8E91", 48)
    for y in (1.08, 2.45, 3.85, 5.24):
        result += pierscien(r, y, 0.1, 0.03, ALUMINIUM, "#C7C9CB", 96)
    for turn in (0, 180):
        result += okno(0.46, 0.46).przesun(0, 3.15, r + 0.01).obroc("y", turn)
        result += okno(0.3, 0.3).przesun(0, 4.55, r + 0.01).obroc(
            "y", turn + 40)
    for turn in (20, 75, 130, 200, 255, 310):
        result += porecze(r, 1.6, 0.55).obroc("y", turn)
        result += porecze(r, 4.2, 0.55).obroc("y", turn + 18)
    # Skrzynki z aparaturą i przewody amoniaku.
    random = np.random.default_rng(4)
    for i in range(9):
        w, h = random.uniform(0.35, 0.8, 2)
        box = skrzynka((w, h, 0.14), TKANINA if i % 3 else FARBA,
                       "#EFEDE4" if i % 3 else "#9EA1A5", 0.03)
        result += box.przesun(
            0, random.uniform(1.6, 4.8), r + 0.05).obroc("y", 40 * i + 12)
    for turn in (100, 106, 285):
        result += przewod([(0, 1.2, r + 0.05), (0.05, 2.4, r + 0.06),
                           (-0.04, 3.8, r + 0.06), (0, 5.2, r + 0.05)],
                          0.022, STAL, "#D6D7D8").obroc("y", turn)
    result += sruby(0.86, 0.09, 24, 0.022) + sruby(0.86, 6.31, 24, 0.022)
    flag = skrzynka((0.7, 0.44, 0.01), FARBA, "#F2F1EC").przesun(0, 0.0, 0)
    flag += skrzynka((0.7, 0.22, 0.014), FARBA, "#B3202A").przesun(0, -0.11, 0)
    return result + flag.przesun(0, 5.0, r + 0.02).obroc("y", 180)


@czesc("wezel", "Węzeł łączący", "Structure",
       "Sześć włazów. Z takich rosną stacje.",
       length=3.2, radius=1.7, mass=4100, power=-80)
def wezel():
    r = 1.5
    ball = tocz([(0.8, 0)] + luk((0, 1.6), r, -58, 58, 14) + [(0.8, 3.2),
                (0, 3.2)], FARBA, "#DEDDD7", 80, panels=(0.8, 0.6))
    ball += tocz([(0, 0), (0.8, 0)], ALUMINIUM, "#85878A", 48)
    port = tocz([(0.8, 1.2), (0.8, 1.62), (0.86, 1.64), (0.86, 1.74),
                 (0.6, 1.78), (0.58, 1.7), (0, 1.7)], ALUMINIUM, "#B7B9BB",
                56)
    port += sruby(0.86, 1.69, 24, 0.02)
    port += tocz([(0.56, 1.72), (0.4, 1.76), (0, 1.77)], FARBA, "#C9C7BE", 40)
    for turn in (0, 90, 180, 270):
        ball += port.obroc("x", 90).przesun(0, 1.6, 0).obroc("y", turn)
        ball += porecze(0, -0.25, 0.5).obroc("x", 0).przesun(
            0, 1.6, r + 0.0).obroc("y", turn + 45)
        ball += okno(0.22, 0.22).obroc("x", -38).przesun(
            0, 2.55, 1.19).obroc("y", turn + 45)
    return ball + sruby(0.8, 3.1, 24, 0.02) + sruby(0.8, 0.1, 24, 0.02)


@czesc("port-cumowniczy", "Port cumowniczy", "Coupler",
       "Trzy płatki prowadzą drugi statek, a zatrzaski go trzymają.",
       length=0.5, radius=0.65, mass=240)
def port_cumowniczy():
    result = tocz([(0.6, 0), (0.65, 0.03), (0.65, 0.12), (0.58, 0.18),
                   (0.58, 0.3), (0.62, 0.33), (0.62, 0.42), (0.5, 0.45),
                   (0.46, 0.42), (0.46, 0.2), (0, 0.2)], ALUMINIUM,
                  "#A5A7AA", 72)
    result += tocz([(0.44, 0.21), (0.32, 0.27), (0, 0.29)], FARBA,
                   "#D9D7CE", 48)
    result += sruby(0.65, 0.075, 30, 0.014)
    petal = wytlocz([(-0.17, 0), (0.17, 0), (0.1, 0.19), (-0.1, 0.19)],
                    0.035, STAL, "#C2C4C7", 0.01).obroc("x", -20)
    latch = skrzynka((0.05, 0.09, 0.06), STAL, "#6E7175", 0.01)
    result += petal.przesun(0, 0.4, 0.49).wokol(3)
    result += latch.przesun(0, 0.42, 0.56).wokol(12, 15)
    return result + skrzynka((0.12, 0.02, 0.12), LAMPA, "#CFE8FF", 0.005
                             ).przesun(0, 0.3, 0)


# --------------------------------------------------------------- zbiorniki

def zbiornik(r, h, color=BIALY, material=FARBA, pasy=(), spoiny=1.2,
             wzor=None, kanal=True):
    """Zbiornik z wręgami, spoinami i osłoną przewodów."""
    e = min(0.03 * r + 0.01, 0.05)
    result = tocz([(0, 0), (r - e, 0), (r, e), (r, h - e), (r - e, h),
                   (0, h)], material, color, 96,
                  panels=(2 * np.pi * r / max(round(2 * np.pi * r / 1.9), 3),
                          h / max(round(h / spoiny), 1)))
    for y in (0.0, h - 0.07):
        result += pierscien(r, y + 0.005, 0.06, 0.012, ALUMINIUM, "#B4B6B8",
                            96)
        result += sruby(r + 0.01, y + 0.035, int(28 * r + 14), 0.009)
    for y, height, kolor in pasy:
        result += obwod(r, y, height, FARBA, kolor)
    if kanal:
        result += drabina_przewodow(
            r, 0.1, h - 0.1, 0.13 * min(r, 2) + 0.05, 0.06 * min(r, 1.6)
            + 0.02, color if material == FARBA else BIALY).obroc("y", 180)
    return result


def szachownica(r, y, h, ile=4, color=CZARNY):
    """Czarne ćwiartki, po których kamery widzą obrót rakiety."""
    piece = tocz([(r + 0.005, y), (r + 0.005, y + h / 2)], FARBA, color, 14,
                 zakres=180 / ile)
    upper = tocz([(r + 0.005, y + h / 2), (r + 0.005, y + h)], FARBA, color,
                 14, zakres=180 / ile).obroc("y", 180 / ile)
    return (piece + upper).wokol(ile)


def flaga(r, y, szer):
    """Biało-czerwona flaga na krzywiźnie kadłuba."""
    turn = np.degrees(szer / r)
    def pole(low, high, color, out):
        return tocz([(r + out, low), (r + out, high)], FARBA, color, 16,
                    zakres=turn).obroc("y", -turn / 2)
    h = szer * 0.625
    return pole(y + h / 2, y + h, "#F4F3EE", 0.006) \
        + pole(y, y + h / 2, "#C01F2E", 0.006) \
        + pole(y - 0.02, y + h + 0.02, "#6B6D70", 0.003)


@czesc("zbiornik-iskra", "Zbiornik 1,1 m", "Tank",
       "Mały zbiornik na naftę i ciekły tlen.",
       length=4.4, radius=0.55, mass=380, fuel=4300)
def zbiornik_iskra():
    return zbiornik(0.55, 4.4, "#C9D3DB", pasy=[(4.1, 0.16, "#2E7DD1"),
                                                (0.25, 0.16, "#2E7DD1")]) \
        + szachownica(0.55, 2.2, 0.9, 2) + flaga(0.55, 3.3, 0.55)


@czesc("zbiornik-pionier", "Zbiornik 2 m", "Tank",
       "Zbiornik na naftę i ciekły tlen, spawany z pięciu pierścieni.",
       length=7.6, radius=1.0, mass=2100, fuel=26000)
def zbiornik_pionier():
    return zbiornik(1.0, 7.6, "#E4E2DB", pasy=[
        (7.2, 0.18, "#E16F30"), (4.55, 0.42, CZARNY)]) \
        + szachownica(1.0, 0.4, 1.7, 2) + flaga(1.0, 5.6, 0.95)


@czesc("zbiornik-jaskolka", "Kadłub samolotu 1,7 m", "Tank",
       "Kadłub z paliwem i mocowaniem skrzydeł.",
       length=7.2, radius=0.85, mass=900, fuel=15000)
def zbiornik_jaskolka():
    return zbiornik(0.85, 7.2, "#EBEAE4", pasy=[
        (6.7, 0.12, "#B3202A"), (6.9, 0.05, "#B3202A")]) \
        + flaga(0.85, 5.6, 0.8)


@czesc("zbiornik-orlik-dlugi", "Zbiornik 3,7 m długi", "Tank",
       "Pierwszy człon średniej rakiety: 270 ton nafty i tlenu.",
       length=24, radius=1.85, mass=13500, fuel=270000)
def zbiornik_orlik_dlugi():
    result = zbiornik(1.85, 24, "#E9E8E3", spoiny=2.0,
                      pasy=[(23.2, 0.5, CZARNY)])
    result += szachownica(1.85, 9.4, 2.6, 2) + flaga(1.85, 19, 1.7)
    # Wloty do tankowania i zawory odpowietrzające.
    for y, turn in ((3.0, 90), (13.2, 95), (22.4, 80)):
        valve = walec(0.16, 0.08, STAL, STALOWY, 0.015, 24).obroc("x", 90)
        valve += sruby(0.13, 0.0, 8, 0.012)
        result += valve.przesun(0, y, 1.84).obroc("y", turn)
    return result


@czesc("zbiornik-orlik-krotki", "Zbiornik 3,7 m krótki", "Tank",
       "Drugi człon średniej rakiety.",
       length=9, radius=1.85, mass=3300, fuel=92000)
def zbiornik_orlik_krotki():
    return zbiornik(1.85, 9, "#E9E8E3", spoiny=1.8) + flaga(1.85, 5.4, 1.7)


@czesc("zbiornik-husarz", "Zbiornik 7 m", "Tank",
       "Ogromny zbiornik wodoru i tlenu pod pomarańczową pianką.",
       length=35, radius=3.5, mass=26000, fuel=462000)
def zbiornik_husarz():
    r, h = 3.5, 35
    # Kratownica pod pianką odznacza się delikatnie w pasach.
    result = tocz([(0, 0), (r - 0.05, 0), (r, 0.05), (r, h - 0.05),
                   (r - 0.05, h), (0, h)], PIANKA, "#C06A2D", 128)
    for y in np.arange(2.8, h - 1, 2.9):
        result += pierscien(r, y, 0.09, 0.02, PIANKA, "#B3602A", 128)
    for y in (0.02, 24.0, 26.6, h - 0.5):
        result += tocz([(r + 0.02, y), (r + 0.045, y + 0.06),
                        (r + 0.045, y + 0.4), (r + 0.02, y + 0.46)],
                       FARBA, "#D8D6CF", 128)
    ribs = tocz([(r + 0.03, 24.5), (r + 0.03, 26.6)], BLACHA, "#B8622C", 128)
    result += ribs
    for turn in (180, 200):
        result += drabina_przewodow(r, 0.4, h - 0.6, 0.42, 0.2).obroc(
            "y", turn)
    # Gruby przewód tlenu z górnego zbiornika.
    result += przewod([(0, 25.4, r + 0.05), (0, 24.6, r + 0.33),
                       (0, 22.0, r + 0.33), (0, 6.0, r + 0.33),
                       (0, 2.0, r + 0.33), (0, 0.9, r + 0.05)],
                      0.215, FARBA, "#D9D7CF").obroc("y", 90)
    for y in np.arange(2.5, 24, 3.4):
        result += skrzynka((0.55, 0.12, 0.3), ALUMINIUM, STALOWY, 0.02
                           ).przesun(0, y, r + 0.12).obroc("y", 90)
    return result + flaga(r, 29.5, 3.0)


@czesc("zbiornik-prosty", "Zbiornik 2 m krótki", "Tank",
       "Najprostszy zbiornik, do dowolnej rakiety.",
       length=3, radius=1.0, mass=700, fuel=9800)
def zbiornik_prosty():
    return zbiornik(1.0, 3.0, "#DDDCD6", spoiny=1.0)


@czesc("zbiornik-kulisty", "Zbiornik kulisty", "Tank",
       "Hydrazyna pod ciśnieniem, pod srebrną folią. Wisi z boku.",
       mass=45, fuel=640)
def zbiornik_kulisty():
    result = kula(0.5, SREBRNA_FOLIA, SREBRNY, 40).przesun(0, 0, 0.5)
    result += tocz([(0.5, -0.03), (0.53, -0.02), (0.53, 0.02),
                    (0.5, 0.03)], STAL, STALOWY, 40).przesun(0, 0, 0.5)
    for y in (0.35, -0.35):
        result += pret((0, y, 0.0), (0, y * 0.9, 0.3), 0.05, ALUMINIUM,
                       STALOWY)
    return result + przewod([(0, -0.5, 0.5), (0, -0.62, 0.42),
                             (0, -0.6, 0.12), (0, -0.5, 0.0)], 0.022)


@czesc("butla-ksenonu", "Butla ksenonu", "Tank",
       "Ksenon dla silnika jonowego, w butli z włókna węglowego.",
       length=0.9, radius=0.45, mass=60, fuel=420)
def butla_ksenonu():
    body = tocz(luk((0, 0.4), 0.38, -90, 0, 10) + luk((0, 0.5), 0.38, 0, 90,
                10), WEGIEL, "#16171A", 56)
    cage = pierscien(0.4, 0.02, 0.05, 0.05, ALUMINIUM, STALOWY) \
        + pierscien(0.4, 0.83, 0.05, 0.05, ALUMINIUM, STALOWY)
    cage += sum(pret((0, 0.03, 0.43), (0, 0.87, 0.43), 0.035, ALUMINIUM,
                     STALOWY).obroc("y", 60 * i) for i in range(6))
    return body + cage + walec(0.05, 0.08, STAL, STALOWY, 0.01, 16).przesun(
        0, 0.86, 0)


# --------------------------------------------------------------- silniki

@czesc("silnik-kestrel", "Silnik Pustułka", "Engine",
       "Mały silnik na naftę, chłodzony odparowaniem.",
       length=0.95, radius=0.55, mass=140, thrust=90000, isp=300, exit=0.32)
def silnik_kestrel():
    result = silnik(0.34, 0.95, seed=2)
    return result + pierscien(0.42, 0.88, 0.07, 0.12, ALUMINIUM)


@czesc("silnik-jastrzab", "Silnik Jastrząb", "Engine",
       "Silnik z turbopompą na naftę i ciekły tlen.",
       length=1.9, radius=1.0, mass=650, thrust=450000, isp=320, exit=0.62)
def silnik_jastrzab():
    result = silnik(0.66, 1.9, seed=3)
    skirt = tocz([(0.94, 1.35), (1.0, 1.4), (1.0, 1.9), (0.0, 1.9)], FARBA,
                 "#2A2C2F", 72, panels=(0.7, 0.5))
    skirt += tocz([(0.0, 1.62), (0.93, 1.4)], ALUMINIUM, "#5C5E61", 72)
    return result + skirt + sruby(1.0, 1.84, 40, 0.012)


@czesc("silnik-jaskolka", "Silnik Jerzyk", "Engine",
       "Silnik samolotu rakietowego, z regulacją ciągu.",
       length=1.4, radius=0.85, mass=420, thrust=270000, isp=315, exit=0.5)
def silnik_jaskolka():
    result = silnik(0.52, 1.4, seed=4)
    skirt = tocz([(0.78, 0.85), (0.85, 0.95), (0.85, 1.4), (0, 1.4)], FARBA,
                 "#D9D8D2", 72, panels=(0.6, 0.45))
    return result + skirt + tocz([(0, 1.1), (0.77, 0.86)], ALUMINIUM,
                                 "#505255", 64)


@czesc("wiazka-orlik", "Wiązka dziewięciu Orlików", "Engine",
       "Osiem silników w kręgu i jeden na środku, w stalowej ramie.",
       length=2.6, radius=1.85, mass=6800, thrust=7600000, isp=300, exit=0.46,
       nozzles=kolo_dysz(1.28, 8))
def wiazka_orlik():
    with uproszczone(0.42):
        one = silnik(0.46, 1.75, seed=5)
    result = one + one.przesun(0, 0, 1.28).wokol(8)
    r = 1.85
    result += tocz([(1.78, 0.62), (r, 0.72), (r, 2.55), (r - 0.05, 2.6),
                    (0, 2.6)], FARBA, "#1E2023", 96, panels=(1.45, 0.62))
    # Płyta z otworami na dzwony i osłony między nimi.
    result += tocz([(0, 1.72), (1.7, 1.72), (1.8, 0.64)], STAL, "#4A4C4F", 96)
    ring = pierscien(0.52, 0.72, 0.1, 0.05, FARBA, "#2B2D30", 48)
    result += ring + ring.przesun(0, 0, 1.28).wokol(8)
    for i in range(8):
        result += pret((0, 0.85, 0.5), (0, 0.85, 1.78), 0.05, STAL, "#55585B"
                       ).obroc("y", 45 * i + 22.5)
    return result + sruby(r, 2.5, 72, 0.014)


@czesc("silnik-orlik-prozniowy", "Silnik Orlik próżniowy", "Engine",
       "Wielki dzwon z niobu, rozżarzony w próżni do czerwoności.",
       length=3.4, radius=1.85, mass=1250, thrust=981000, isp=348, exit=1.45)
def silnik_orlik_prozniowy():
    engine = silnik(1.45, 3.3, gardlo_udzial=0.1, dzwon=0.7,
                    kolor_dyszy="#6B6763", seed=6)
    result = engine + tocz([(0, 3.18), (1.5, 3.1), (1.72, 3.22), (1.85, 3.34),
                            (1.85, 3.4), (0, 3.4)], ALUMINIUM, "#B0B2B4", 96)
    for a in (30, 150, 270):
        result += kula(0.3, WEGIEL, "#1B1C1F", 32).przesun(
            0, 2.82, 1.02).obroc("y", a)
    return result


@czesc("silnik-wodorowy", "Silnik Bielik", "Engine",
       "Wodór i tlen, spalanie w dwóch stopniach. Gazy są prawie "
       "niewidoczne.",
       length=4.6, radius=1.3, mass=3500, thrust=2180000, isp=445, exit=1.2,
       flame="Hydrogen")
def silnik_wodorowy():
    result = silnik(1.2, 4.4, dzwon=0.66, kolor_dyszy="#8C8781", seed=7)
    for y in np.linspace(0.35, 2.5, 8):
        t = 1 - y / (4.4 * 0.66)
        rr = 0.204 + (1.2 - 0.204) * (1 - (1 - t) ** 1.75 * 0.72
                                      - 0.28 * (1 - t)) + 0.05
        result += pierscien(rr, y, 0.07, 0.035, STAL, "#A09B94", 72)
    pump = turbopompa(0.34, 1.5).przesun(-0.75, 2.75, -0.35)
    result += pump + przewod(
        [(-0.75, 4.2, -0.35), (-0.7, 4.5, -0.3), (-0.3, 4.4, -0.1),
         (0, 4.1, 0)], 0.13, TKANINA, "#C9A26B")
    return result + walec(0.75, 0.2, ALUMINIUM, STALOWY, 0.03).przesun(
        0, 4.4, 0)


@czesc("wiazka-husarz", "Rama pięciu Bielików", "Engine",
       "Pięć silników wodorowych pod ciężką rakietą.",
       length=4.6, radius=3.5, mass=9000, thrust=7400000, isp=445, exit=1.0,
       flame="Hydrogen",
       nozzles=kolo_dysz(2.2, 4, 45))
def wiazka_husarz():
    with uproszczone(0.6):
        one = silnik(1.0, 3.7, dzwon=0.66, kolor_dyszy="#8C8781", seed=8)
    result = one + one.przesun(0, 0, 2.2).wokol(4, 45)
    r = 3.5
    result += tocz([(r - 0.1, 2.35), (r, 2.5), (r, 4.55), (r - 0.05, 4.6),
                    (0, 4.6)], FARBA, "#DAD8D1", 128, panels=(1.83, 1.05))
    result += tocz([(0, 3.6), (r - 0.4, 3.4), (r - 0.1, 2.36)], SREBRNA_FOLIA,
                   "#B9BBBE", 96)
    result += pierscien(r, 2.5, 0.12, 0.04, ALUMINIUM, STALOWY, 128)
    # Kaptury nad bocznymi silnikami.
    pod = tocz([(0.02, 0), (1.05, 0.0), (1.05, 1.0), (0.5, 2.0), (0, 2.15)],
               FARBA, "#D2D0C8", 40, panels=(0.8, 0.7))
    result += pod.skaluj(0.72, 0.95, 0.5).przesun(0, 2.5, r - 0.12).wokol(
        4, 45)
    return result


@czesc("silnik-ladownika", "Silnik Kos", "Engine",
       "Zapala się sam po zetknięciu paliw i dławi do dziesiątej części.",
       length=1.1, radius=0.7, mass=180, thrust=45000, isp=311, exit=0.7,
       flame="Hypergolic")
def silnik_ladownika():
    return silnik(0.7, 1.1, gardlo_udzial=0.13, dzwon=0.66,
                  kolor_dyszy="#57514B", seed=9) \
        + tocz([(0, 1.02), (0.62, 1.02), (0.7, 1.06), (0.7, 1.1), (0, 1.1)],
               ALUMINIUM, STALOWY, 48)


@czesc("silnik-jonowy", "Silnik jonowy Świetlik", "Engine",
       "Ciąg jak ciężar kartki, za to przez lata. Pije ksenon i prąd.",
       length=0.5, radius=0.45, mass=33, thrust=236, isp=4100, exit=0.2,
       power=-6900, flame="Ion")
def silnik_jonowy():
    result = tocz([(0.2, 0.0), (0.24, 0.0), (0.28, 0.03), (0.3, 0.1),
                   (0.3, 0.3), (0.26, 0.36), (0, 0.36)], ALUMINIUM,
                  "#B8BABD", 72, panels=(0.24, 0.1))
    grid = tocz([(0.2, 0.0), (0.198, 0.015), (0, 0.03)][::-1], WEGIEL,
                "#2C2D33", 56)
    result += tocz([(0, 0.02), (0.2, 0.0)], SIATKA, "#30313A", 56)
    result += pierscien(0.29, 0.14, 0.05, 0.02, STAL)
    result += przewod([(0.33, 0.02, 0), (0.36, 0.1, 0), (0.33, 0.24, 0)],
                      0.03, STAL, "#8A8C90")
    for turn in (45, 135, 225, 315):
        result += pret((0, 0.3, 0.27), (0, 0.5, 0.38), 0.03, ALUMINIUM,
                       STALOWY).obroc("y", turn)
    return result + tocz([(0, 0.48), (0.44, 0.48), (0.45, 0.5), (0, 0.5)],
                         ALUMINIUM, STALOWY, 48)


@czesc("silniczki", "Silniczki sterujące", "Thruster",
       "Cztery dysze na hydrazynę: obracają statek w próżni.",
       mass=38, thrust=0)
def silniczki():
    return rcs(0.13) + skrzynka((0.34, 0.34, 0.03), ALUMINIUM, STALOWY, 0.008)


# ----------------------------------------------------------- na paliwo stałe

@czesc("rakieta-stala-duza", "Silnik na paliwo stałe Dzik", "Booster",
       "Pięć stalowych segmentów. Raz zapalony, gaśnie dopiero pusty.",
       length=38, radius=1.85, mass=68000, fuel=420000, thrust=11500000,
       isp=268, exit=1.85, flame="Solid")
def rakieta_stala_duza():
    r = 1.85
    result = tocz([(1.75, 2.6), (2.35, 2.62), (2.4, 2.7), (2.1, 5.0),
                   (r, 5.3), (r, 34.2), (1.3, 36.2), (0.42, 37.75),
                   (0.0, 38.0)], FARBA, "#E8E7E2", 112, panels=(1.94, 0))
    result += tocz([(0, 3.4), (1.76, 2.62)], ABLATOR, "#3A332D", 64)
    for y in np.arange(5.4, 34.5, 5.75):
        result += pierscien(r, y, 0.34, 0.05, FARBA, "#D3D1CA", 112)
        result += sruby(r + 0.05, y + 0.17, 90, 0.018)
    result += obwod(r, 28.6, 0.9, FARBA, CZARNY)
    result += drabina_przewodow(r, 5.4, 34.0, 0.36, 0.14).obroc("y", 180)
    result += dysza(0.72, 1.85, 3.4, color="#3F3A36", zebra=3).przesun(
        0, 0.0, 0)
    # Silniczki odsuwające i mocowania.
    for turn in (150, 210):
        for y in (3.4, 35.0):
            result += tocz([(0.09, 0), (0.14, 0.3), (0.12, 0.34), (0, 0.34)],
                           DYSZA, "#48423C", 20).obroc("x", 125).przesun(
                0, y + 0.4, r + (0.55 if y < 5 else -0.05)).obroc("y", turn)
    return result


@czesc("rakieta-stala-mala", "Silnik pomocniczy Szpak", "Booster",
       "Smukły silnik z włókna węglowego do przyczepienia z boku.",
       length=13, radius=0.55, mass=1700, fuel=12000, thrust=560000,
       isp=275, exit=0.43, flame="Solid")
def rakieta_stala_mala():
    r = 0.55
    result = tocz([(0.5, 0.9), (r, 1.0), (r, 11.2), (0.5, 11.8),
                   (0.36, 12.4), (0.18, 12.85), (0, 13)], FARBA, "#ECEBE6",
                  72, panels=(1.15, 0))
    result += obwod(r, 1.0, 0.7, FARBA, "#33363A")
    result += obwod(r, 10.4, 0.16, FARBA, "#2E7DD1")
    result += tocz([(0, 1.2), (0.5, 0.9)], ABLATOR, "#38312B", 40)
    result += dysza(0.17, 0.43, 1.0, color="#443F3A", zebra=2)
    for y in (2.2, 9.6):
        result += pierscien(r, y, 0.14, 0.025, ALUMINIUM)
        for x in (-0.18, 0.18):
            result += pret((x, y + 0.07, -r), (x * 0.6, y + 0.07, -r - 0.24),
                           0.07, STAL, STALOWY)
    return result


# ------------------------------------------------------ łączniki i osłony

@czesc("miedzyczlon-orlik", "Międzyczłon 3,7 m", "Coupler",
       "Z włókna węglowego. Popychacze rozdzielają człony.",
       length=4.2, radius=1.85, mass=1500)
def miedzyczlon_orlik():
    r = 1.85
    result = tocz([(r, 0), (r, 4.2)], WEGIEL, "#202225", 112,
                  panels=(2.9, 2.1))
    result += tocz([(r - 0.06, 4.2), (r - 0.06, 0)], WEGIEL, "#101113", 96)
    result += tocz([(r, 4.2), (r - 0.06, 4.2)], ALUMINIUM, STALOWY, 96)
    for y in (0.0, 4.1):
        result += pierscien(r, y, 0.1, 0.016, ALUMINIUM, "#8F9194", 112)
        result += sruby(r + 0.012, y + 0.05, 80, 0.011)
    for turn in (0, 90, 180, 270):
        result += silownik((0, 0.2, 1.6), (0, 3.6, 1.6), 0.07).obroc(
            "y", turn + 20)
        result += skrzynka((0.5, 0.34, 0.06), FARBA, "#2B2D30", 0.02
                           ).przesun(0, 3.3, r + 0.02).obroc("y", turn + 45)
    return result


@czesc("oslona-silnika", "Osłona silnika 3,7 m", "Coupler",
       "Cienki kołnierz wokół dyszy następnego członu.",
       length=0.95, radius=1.85, mass=180)
def oslona_silnika():
    r = 1.85
    result = tocz([(r, 0), (r, 0.95)], FARBA, "#DEDDD7", 96,
                  panels=(0.97, 0.95))
    result += tocz([(r - 0.04, 0.95), (r - 0.04, 0)], ALUMINIUM, "#8E9093",
                   96)
    result += tocz([(r, 0.95), (r - 0.04, 0.95)], ALUMINIUM, STALOWY, 96)
    for y in (0.0, 0.87):
        result += pierscien(r, y, 0.08, 0.016)
        result += sruby(r + 0.012, y + 0.04, 60, 0.01)
    return result


@czesc("rozdzielacz-20", "Rozdzielacz 2 m", "Coupler",
       "Pierścień z ładunkami, które przecinają go na pół.",
       length=0.35, radius=1.0, mass=90)
def rozdzielacz_20():
    result = tocz([(0, 0), (0.98, 0), (1.0, 0.03), (1.0, 0.32), (0.98, 0.35),
                   (0, 0.35)], ALUMINIUM, "#8E9093", 80, panels=(0.52, 0))
    result += obwod(1.0, 0.13, 0.09, FARBA, "#D7B023")
    for i in range(12):
        result += skrzynka((0.13, 0.09, 0.05), FARBA, "#2A2B2E", 0.01
                           ).przesun(0, 0.175, 1.02).obroc("y", 30 * i)
    return result + sruby(1.0, 0.06, 36, 0.01) + sruby(1.0, 0.29, 36, 0.01)


@czesc("rozdzielacz-11", "Rozdzielacz 1,1 m", "Coupler",
       "Mały pierścień z ładunkami.", length=0.25, radius=0.55, mass=28)
def rozdzielacz_11():
    result = tocz([(0, 0), (0.55, 0), (0.55, 0.25), (0, 0.25)], ALUMINIUM,
                  "#8E9093", 64, panels=(0.35, 0))
    result += obwod(0.55, 0.09, 0.07, FARBA, "#D7B023")
    return result + sruby(0.55, 0.04, 24, 0.009) + sruby(0.55, 0.21, 24,
                                                         0.009)


@czesc("adapter-37-20", "Adapter 3,7 na 2 m", "Coupler",
       "Stożek między szerokim a wąskim członem.",
       length=1.6, radius=1.85, mass=420)
def adapter_37_20():
    result = tocz([(0, 0), (1.85, 0), (1.85, 0.12), (1.0, 1.5), (1.0, 1.6),
                   (0, 1.6)], FARBA, "#DEDDD7", 96, panels=(0.97, 0.55))
    return result + pierscien(1.85, 0.02, 0.08, 0.014) \
        + pierscien(1.0, 1.51, 0.08, 0.014) + sruby(1.86, 0.06, 60, 0.011)


@czesc("adapter-70-37", "Adapter 7 na 3,7 m", "Coupler",
       "Przejście z ciężkiej rakiety na kapsułę.",
       length=3.6, radius=3.5, mass=2400)
def adapter_70_37():
    result = tocz([(0, 0), (3.5, 0), (3.5, 0.15), (1.95, 3.4), (1.95, 3.6),
                   (0, 3.6)], PIANKA, "#C06A2D", 128)
    for i in range(10):
        result += pret((0, 0.2, 3.52), (0, 3.36, 2.0), 0.07, PIANKA, "#B3602A"
                       ).obroc("y", 36 * i)
    return result + pierscien(3.5, 0.02, 0.12, 0.03, ALUMINIUM, STALOWY, 128)


def ostrolukowy(r, h, tepy=0.16):
    """Profil nosa: łuk ostrołuku zakończony kulą."""
    blunt = tepy * r
    base, height = r - blunt, h - blunt
    bend = (base ** 2 + height ** 2) / (2 * base)
    end = np.arcsin(min(height / bend, 1))
    turns = np.linspace(0, end, 24)
    profil = [(r - bend + bend * np.cos(t) , bend * np.sin(t))
              for t in turns]
    tip = np.pi / 2 - end
    center = (0, h - blunt)
    first = np.arctan2(profil[-1][1] - center[1], max(profil[-1][0], 1e-3))
    profil = [(max(x, 0), y) for x, y in profil if x > blunt * np.cos(end)]
    profil += [(center[0] + blunt * np.cos(t), center[1] + blunt * np.sin(t))
               for t in np.linspace(np.pi / 2 - (np.pi / 2 - (np.pi / 2 - end)
                                                 ) * 1.0, np.pi / 2, 8)]
    return profil


@czesc("nos-ostrolukowy", "Nos 2 m", "Nose",
       "Aluminiowy stożek z rurką do pomiaru prędkości.",
       length=3, radius=1.0, mass=260, heatLimit=1700)
def nos_ostrolukowy():
    result = tocz([(0, 0), (1.0, 0)] + ostrolukowy(1.0, 2.7)[1:], FARBA,
                  "#E4E2DB", 88, panels=(1.57, 0.8))
    result += pierscien(1.0, 0.0, 0.07, 0.012)
    result += rura([(0, 2.66, 0), (0, 3.0, 0)], [0.03, 0.012], STAL, STALOWY)
    return result + obwod(1.0, 0.12, 0.16, FARBA, "#E16F30", 0.006)


@czesc("nos-iskra", "Nos 1,1 m", "Nose",
       "Mała owiewka z przyrządami.", length=1.6, radius=0.55, mass=60,
       heatLimit=1700)
def nos_iskra():
    result = tocz([(0, 0), (0.55, 0)] + ostrolukowy(0.55, 1.45)[1:], FARBA,
                  "#2E7DD1", 72, panels=(0.86, 0.5))
    return result + rura([(0, 1.42, 0), (0, 1.6, 0)], [0.02, 0.008], STAL,
                         STALOWY) + pierscien(0.55, 0.0, 0.06, 0.01)


@czesc("oslona-ladunku", "Osłona ładunku 5,2 m", "Nose",
       "Dwie połówki z włókna węglowego chronią ładunek do 110 km.",
       length=13.1, radius=2.6, mass=1900, heatLimit=1200)
def oslona_ladunku():
    r = 2.6
    nose = [(x, y + 7.6) for x, y in ostrolukowy(r, 5.5, 0.3)]
    result = tocz([(0, 0.0), (1.85, 0), (1.85, 0.15), (r, 1.5)] + nose,
                  FARBA, "#EEEDE8", 112, panels=(4.08, 0))
    for turn in (0, 180):
        seam = [(0, 1.5, r + 0.012), (0, 7.6, r + 0.012)] + [
            (0, y, x + 0.012) for x, y in nose[1:-4:3]]
        result += rura(seam, 0.022, FARBA, "#C4C2BB", 6).obroc("y", turn + 90)
        for y in np.arange(2.2, 9.6, 0.95):
            rr = r if y < 7.6 else np.interp(
                y, [q[1] for q in nose], [q[0] for q in nose])
            result += skrzynka((0.16, 0.2, 0.05), ALUMINIUM, "#9FA1A4", 0.012
                               ).przesun(0, y, rr + 0.012).obroc("y", turn
                                                                 + 90)
    result += flaga(r, 5.4, 2.2)
    # Kratka wyrównująca ciśnienie.
    for turn in (40, 220):
        result += skrzynka((0.5, 0.3, 0.02), SIATKA, "#6E7073", 0.004
                           ).przesun(0, 2.0, r + 0.008).obroc("y", turn)
    return result


@czesc("nos-jaskolka", "Kabina samolotu 1,7 m", "Capsule",
       "Dwa miejsca, wiatrochron i dziób, który znosi żar wejścia.",
       length=3.2, radius=0.85, mass=780, charge=7200, power=-120,
       heatLimit=1800)
def nos_jaskolka():
    r = 0.85
    result = tocz([(0, 0), (r, 0)] + ostrolukowy(r, 3.2, 0.2)[1:], FARBA,
                  "#EBEAE4", 88, panels=(0.9, 0.7))
    result += tocz([(x + 0.006, y) for x, y in ostrolukowy(r, 3.2, 0.2)
                    if y > 2.35], FARBA, "#26282B", 64)
    # Wiatrochron z trzech szyb, od strony grzbietu.
    for turn, wide in ((0, 0.42), (38, 0.36), (-38, 0.36)):
        pane = okno(wide, 0.62).obroc("x", -17)
        result += pane.przesun(0, 1.42, 0.735).obroc("y", turn)
    for turn in (90, -90):
        result += okno(0.26, 0.26).obroc("x", -3).przesun(
            0, 0.55, r - 0.02).obroc("y", turn)
    result += pierscien(r, 0.0, 0.07, 0.012)
    return result + obwod(r, 0.12, 0.1, FARBA, "#B3202A", 0.006)


@czesc("ster-kierunku", "Ster kierunku", "Wing",
       "Pionowy płat na grzbiecie samolotu.", mass=85, finSpan=0.9)
def ster_kierunku():
    fin = plat(2.6, 1.1, 1.9, -0.55, 0.16, "#E9E8E2", "#26282B")
    return fin + flaga_plaska(0.62).przesun(0.085, 0.75, 0.85)


def flaga_plaska(szer):
    """Flaga na płacie; leży w płaszczyźnie x = 0."""
    h = szer * 0.625
    return skrzynka((0.012, h / 2, szer), FARBA, "#F4F3EE").przesun(
        0, h / 4, 0) + skrzynka((0.012, h / 2, szer), FARBA, "#C01F2E"
                                ).przesun(0, -h / 4, 0)


@czesc("nos-husarz", "Nos z osłoną cieplną", "Nose",
       "Ceramiczne płytki: czarne od brzucha, białe od góry.",
       length=8.4, radius=3.5, mass=3000, heatLimit=1750)
def nos_husarz():
    r = 3.5
    result = tocz([(0, 0), (r, 0)] + ostrolukowy(r, 8.4, 0.3)[1:], FARBA,
                  "#E8E6E0", 128, panels=(0.55, 0.55))
    result += pierscien(r, 0.0, 0.14, 0.03, ALUMINIUM, STALOWY, 128)
    for turn in (-16, 16):
        glass = okno(0.9, 0.6).obroc("x", -26)
        result += glass.przesun(0, 5.0, 2.38).obroc("y", turn)
    for turn in (-46, 46):
        result += okno(0.6, 0.5).obroc("x", -26).przesun(
            0, 4.9, 2.42).obroc("y", turn)
    return result + flaga(r, 1.6, 2.4).obroc("y", 90)


@czesc("wieza-ratunkowa", "Wieża ratunkowa", "Booster",
       "W razie wybuchu porywa kapsułę w pół sekundy.",
       length=7.4, radius=0.36, mass=4000)
def wieza_ratunkowa():
    result = 0
    # Kratownica stoi na kapsule.
    legs = [(np.sin(a) * 0.62, np.cos(a) * 0.62)
            for a in np.radians([45, 135, 225, 315])]
    def at(i, y):
        k = 1 - 0.55 * y / 2.4
        return (legs[i % 4][0] * k, y, legs[i % 4][1] * k)
    for i in range(4):
        result += rura([at(i, 0), at(i, 2.4)], 0.045, FARBA, "#C7C5BE", 10)
        for y in (0.0, 0.8, 1.6):
            result += rura([at(i, y), at(i + 1, y + 0.8)], 0.024, FARBA,
                           "#C7C5BE", 8)
            result += rura([at(i, y + 0.8), at(i + 1, y + 0.8)], 0.024,
                           FARBA, "#C7C5BE", 8)
    result += tocz([(0, 2.35), (0.36, 2.35), (0.36, 6.2), (0.3, 6.6),
                    (0.13, 7.15), (0, 7.4)], FARBA, "#ECEBE6", 56,
                   panels=(0.56, 0.95))
    result += obwod(0.36, 5.4, 0.3, FARBA, "#B3202A")
    nozzle = tocz([(0.17, 0), (0.18, 0.01), (0.08, 0.4), (0.05, 0.4),
                   (0.155, 0.0), (0.17, 0)], DYSZA, "#4B453F", 28)
    for turn in (0, 90, 180, 270):
        result += nozzle.obroc("x", -28).przesun(0, 2.3, 0.42).obroc(
            "y", turn)
    return result


# --------------------------------------------------------------- płaty

def plat(root, tip, span, sweep, thick, color, krawedz="#3A3C3F"):
    """Trapezowe skrzydło o profilu soczewki; wzdłuż +Z, natarcie w górę."""
    points, faces = [], []
    sections = 9
    shape = [(0.0, 0.0), (0.25, 0.42), (0.6, 0.5), (0.85, 0.3), (1.0, 0.0),
             (0.85, -0.3), (0.6, -0.5), (0.25, -0.42)]
    n = len(shape)
    for s in range(sections):
        u = s / (sections - 1)
        chord = root + (tip - root) * u
        low = sweep * u
        for c, t in shape:
            points.append((t * thick * chord / root, low + c * chord,
                           u * span))
    for s in range(sections - 1):
        for i in range(n):
            a, b = s * n + i, s * n + (i + 1) % n
            faces.append((a, a + n, b + n, b))
    faces += [tuple(range(n)), tuple(range((sections - 1) * n,
                                           sections * n))[::-1]]
    skin = wielokat(points, faces, FARBA, color, (0.9, 0.9))
    a, b, c = np.moveaxis(skin.points[skin.faces], 1, 0)
    if np.einsum("ij,ij->i", a, np.cross(b, c)).sum() < 0:
        skin.faces = skin.faces[:, ::-1]
        skin.normals = -skin.normals
    edge = rura([(0, root * 0.995, 0), (0, sweep + tip * 0.995, span)],
                [thick * 0.12, thick * 0.12 * tip / root], STAL, krawedz, 10)
    return skin + edge


@czesc("statecznik", "Statecznik", "Wing",
       "Ustawia rakietę nosem w stronę lotu.",
       mass=45, finSpan=1.1)
def statecznik():
    fin = plat(2.0, 0.9, 1.1, 0.0, 0.09, "#E16F30")
    return fin + skrzynka((0.16, 2.0, 0.1), ALUMINIUM, STALOWY, 0.02
                          ).przesun(0, 1.0, 0.0)


@czesc("statecznik-maly", "Statecznik mały", "Wing",
       "Do rakiet badawczych.", mass=12, finSpan=0.8)
def statecznik_maly():
    return plat(1.35, 0.55, 0.8, 0.0, 0.055, "#2E7DD1") + skrzynka(
        (0.09, 1.35, 0.06), ALUMINIUM, STALOWY, 0.012).przesun(0, 0.675, 0)


@czesc("skrzydlo-delta", "Skrzydło delta", "Wing",
       "Skrzydło z klapą na krawędzi spływu.",
       mass=310, wingArea=14)
def skrzydlo_delta():
    span, root, tip = 3.65, 3.4, 1.5
    wing = plat(root, tip, span, 0.0, 0.24, "#E9E8E2", "#26282B")
    flap = skrzynka((0.05, 0.5, span * 0.72), FARBA, "#D3D2CB", 0.015)
    wing += flap.przesun(0, -0.22, span * 0.5)
    for z in (0.7, 1.8, 2.9):
        wing += skrzynka((0.12, 0.4, 0.08), FARBA, "#C5C4BD", 0.02).przesun(
            0, 0.05, z)
    lamp = kula(0.045, LAMPA, "#FF3B30", 16).przesun(0, tip * 0.9, span)
    return wing + lamp


@czesc("lotka-kratowa", "Lotka kratowa", "Wing",
       "Tytanowa krata steruje spadającym członem.",
       mass=180, finSpan=0.3)
def lotka_kratowa():
    w, h, d = 1.2, 1.4, 0.22
    result = 0
    for x in (-w / 2, w / 2):
        result += skrzynka((0.05, h, d), STAL, TYTAN, 0.01).przesun(x, 0, 0)
    for y in (-h / 2, h / 2):
        result += skrzynka((w, 0.05, d), STAL, TYTAN, 0.01).przesun(0, y, 0)
    for k in np.arange(-w - h, w + h, 0.2):
        for sign in (-1, 1):
            # Skośne listwy przycięte do ramy.
            t = np.array([max(-w / 2, sign * (-h / 2 - k) if sign > 0
                              else sign * (h / 2 - k)),
                          min(w / 2, sign * (h / 2 - k) if sign > 0
                              else sign * (-h / 2 - k))])
            if t[1] - t[0] < 0.06:
                continue
            a, b = (t[0], sign * t[0] + k), (t[1], sign * t[1] + k)
            size = np.hypot(b[0] - a[0], b[1] - a[1])
            slat = skrzynka((size, 0.014, d * 0.9), STAL, TYTAN)
            result += slat.obroc("z", np.degrees(np.arctan2(
                b[1] - a[1], b[0] - a[0]))).przesun(
                (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, 0)
    # Krata rozłożona: leży płasko, odchylona od kadłuba.
    result = result.obroc("x", 90).przesun(0, 0, h / 2 + 0.28)
    result += tocz([(0.16, 0), (0.16, 0.24), (0.1, 0.3), (0, 0.3)], STAL,
                   "#6D6A66", 28).obroc("x", 90)
    return result


# --------------------------------------------------------------- nogi

@czesc("noga-ladownika", "Noga lądownika", "Leg",
       "Zgniatany plaster miodu w goleni łagodzi lądowanie.",
       mass=110)
def noga_ladownika():
    foot = np.array((0, -2.3, 2.1))
    result = rura([(0, 0.0, 0.1), foot * 0.55 + (0, 0, 0.1)], 0.09,
                  ZLOTA_FOLIA, ZLOTY, 16)
    result += rura([foot * 0.5 + (0, 0, 0.1), foot], 0.062, STAL, STALOWY, 16)
    for x in (-0.62, 0.62):
        result += rura([(x, -1.05, 0.0), foot * 0.62 + (0, 0, 0.08)], 0.045,
                       ZLOTA_FOLIA, "#CDA04A", 12)
        result += kula(0.06, STAL, STALOWY, 16).przesun(x, -1.05, 0.02)
    pad = tocz([(0, -0.1), (0.3, -0.08), (0.42, 0.02), (0.44, 0.08),
                (0.4, 0.08), (0.28, 0.0), (0, -0.02)], ALUMINIUM, "#B4B6B8",
               40)
    result += pad.przesun(*foot) + kula(0.09, STAL, STALOWY, 20).przesun(
        *foot)
    result += skrzynka((0.36, 0.3, 0.12), ALUMINIUM, STALOWY, 0.03)
    return result + rura([foot + (0, -0.1, 0.1), foot + (0, -0.85, 0.12)],
                         0.012, STAL, STALOWY, 6)


@czesc("noga-czlonu", "Noga członu", "Leg",
       "Z włókna węglowego, rozkłada się tuż przed lądowaniem.",
       mass=520, openModel="noga-czlonu-otwarta")
def noga_czlonu():
    outline = [(-0.72, 0), (0.72, 0), (0.5, 3.6), (0.24, 6.4), (-0.24, 6.4),
               (-0.5, 3.6)]
    leg = wytlocz(outline, 0.2, WEGIEL, "#1D1F22", 0.05)
    leg += wytlocz([(x * 0.6, y * 0.9 + 0.3) for x, y in outline], 0.24,
                   FARBA, "#DFDED8", 0.03)
    return leg.przesun(0, 0, 0.12)


@czesc("antena-skladana", "Antena składana", "Antenna",
       "Parasol z pozłacanej siatki, 3 metry po rozłożeniu.",
       mass=36, power=-60, openModel="antena-skladana-otwarta")
def antena_skladana():
    result = walec(0.09, 0.3, ALUMINIUM, STALOWY, 0.01, 24)
    for i in range(12):
        result += rura([(0, 0.3, 0.07), (0, 1.5, 0.1), (0, 1.95, 0.04)],
                       0.014, WEGIEL, GRAFIT, 6).obroc("y", 30 * i)
    result += tocz([(0.075, 0.35), (0.12, 0.9), (0.115, 1.5), (0.05, 1.95)],
                   TKANINA, "#C6A35B", 24)
    return result.obroc("x", 0).przesun(0, 0, 0.16) + skrzynka(
        (0.24, 0.24, 0.16), ALUMINIUM, STALOWY, 0.02).przesun(0, 0.1, 0.05)


def talerz(r, glebokosc, material, color, zeber=0):
    """Czasza anteny; patrzy w +Y."""
    x = np.linspace(0, r, 14)
    y = glebokosc * (x / r) ** 2
    front = tocz(list(zip(x, y))[::-1], material, color, 64)
    back = tocz(list(zip(x, y - 0.025)), material, color, 64)
    rim = tocz([(r, glebokosc - 0.025), (r + 0.015, glebokosc - 0.012),
                (r, glebokosc)], ALUMINIUM, STALOWY, 64)
    result = front + back + rim
    for i in range(zeber):
        result += rura([(0, b - 0.045, a) for a, b in zip(x[2:], y[2:])],
                       0.014, ALUMINIUM, STALOWY, 6).obroc("y", 360 * i
                                                           / zeber)
    return result


@czesc("antena-paraboliczna", "Antena paraboliczna", "Antenna",
       "Łączność z drugiego końca układu.", mass=75, power=-110)
def antena_paraboliczna():
    dish = talerz(0.95, 0.3, FARBA, "#EDECE6", 12)
    for a in (0, 120, 240):
        dish += rura([(0, 0.2, 0.75), (0, 0.72, 0.06)], 0.013, WEGIEL, GRAFIT,
                     8).obroc("y", a)
    dish += tocz([(0.05, 0.66), (0.13, 0.7), (0.13, 0.73), (0, 0.76)], FARBA,
                 "#D5D3CB", 28)
    dish += tocz([(0.06, 0.0), (0.05, 0.16), (0.07, 0.2), (0, 0.2)],
                 ALUMINIUM, "#77797C", 24)
    mount = walec(0.13, 0.2, ALUMINIUM, STALOWY, 0.02, 32).obroc("x", 90)
    mount += pret((0, 0, 0.1), (0, 0.05, 0.5), 0.08, ALUMINIUM, "#A6A8AA")
    return mount + dish.obroc("x", 62).przesun(0, 0.1, 0.62)


@czesc("antena-pretowa", "Antena prętowa", "Antenna",
       "Lekka i dookólna, na krótkie odległości.", mass=4, power=-8)
def antena_pretowa():
    base = tocz([(0.05, 0), (0.05, 0.05), (0.02, 0.09), (0, 0.09)], FARBA,
                "#E2E1DB", 20).obroc("x", 90)
    return base + rura([(0, 0, 0.08), (0, 0.06, 0.13), (0, 1.5, 0.3)],
                       [0.012, 0.012, 0.004], STAL, STALOWY, 8)


# --------------------------------------------------------------- energia

def panel(szer, wys, rama="#C9CBCD"):
    """Skrzydło z ogniwami; patrzy w +Z."""
    cells = skrzynka((szer, wys, 0.022), OGNIWA, "#8E8A80")
    back = skrzynka((szer - 0.01, wys - 0.01, 0.018), FARBA, "#C8B48A"
                    ).przesun(0, 0, -0.012)
    frame = 0
    for x in (-szer / 2, szer / 2):
        frame += skrzynka((0.03, wys + 0.03, 0.04), ALUMINIUM, rama, 0.006
                          ).przesun(x, 0, 0)
    for y in (-wys / 2, wys / 2):
        frame += skrzynka((szer + 0.03, 0.03, 0.04), ALUMINIUM, rama, 0.006
                          ).przesun(0, y, 0)
    return cells + back + frame


@czesc("panel-kadlubowy", "Panel na kadłubie", "Solar",
       "Niczego nie rozkłada, więc nic się nie zatnie.", mass=9, power=190)
def panel_kadlubowy():
    return panel(0.75, 1.0).przesun(0, 0, 0.05) + skrzynka(
        (0.5, 0.7, 0.04), ALUMINIUM, STALOWY, 0.01).przesun(0, 0, 0.01)


@czesc("panel-skladany", "Panel składany Ważka", "Solar",
       "Harmonijka z pięciu płyt. Rozłóż dopiero w próżni.",
       mass=58, power=2400, openModel="panel-skladany-otwarty")
def panel_skladany():
    result = skrzynka((0.3, 0.3, 0.1), ALUMINIUM, STALOWY, 0.02)
    for i in range(5):
        result += panel(1.0, 1.75).przesun(0, 0, 0.1 + 0.05 * i)
    for y in (-0.7, 0.7):
        result += skrzynka((0.08, 0.1, 0.34), STAL, STALOWY, 0.01).przesun(
            0, y, 0.18)
    return result


@czesc("panel-duzy", "Skrzydło słoneczne Żuraw", "Solar",
       "Dwa koce ogniw na wysuwanym maszcie, 12 metrów.",
       mass=310, power=11500, openModel="panel-duzy-otwarty")
def panel_duzy():
    result = skrzynka((0.5, 0.5, 0.3), ALUMINIUM, STALOWY, 0.03).przesun(
        0, 0, 0.15)
    for x in (-0.95, 0.95):
        result += skrzynka((1.7, 0.36, 0.36), FARBA, "#E3E1DA", 0.03
                           ).przesun(x, 0, 0.5)
    return result + walec(0.16, 0.7, SIATKA, "#A7A9AB", 0.01, 24).obroc(
        "x", 90).przesun(0, 0, 0.1)


@czesc("bateria", "Bateria litowa", "Battery",
       "Osiem ogniw w grzanej skrzynce.", mass=52, charge=36000)
def bateria():
    result = skrzynka((0.62, 0.44, 0.26), FARBA, "#33363B", 0.025).przesun(
        0, 0, 0.14)
    for x in np.linspace(-0.24, 0.24, 7):
        result += skrzynka((0.018, 0.4, 0.05), ALUMINIUM, "#7E8185", 0.004
                           ).przesun(x, 0, 0.28)
    result += skrzynka((0.2, 0.09, 0.012), FARBA, "#E5B92A", 0.003).przesun(
        0.16, -0.12, 0.306)
    for x in (-0.18, 0.0):
        result += walec(0.03, 0.05, STAL, STALOWY, 0.006, 16).przesun(
            x, 0.22, 0.14)
        result += przewod([(x, 0.26, 0.14), (x, 0.36, 0.12), (x, 0.4, 0.0)],
                          0.013, GUMA, "#B4501E", False)
    return result + skrzynka((0.7, 0.5, 0.02), ALUMINIUM, STALOWY, 0.004)


@czesc("bateria-pierscien", "Bateria pierścieniowa 2 m", "Battery",
       "Cienki człon wypełniony ogniwami.",
       length=0.3, radius=1.0, mass=240, charge=190000)
def bateria_pierscien():
    result = tocz([(0, 0), (0.97, 0), (0.97, 0.3), (0, 0.3)], FARBA,
                  "#2C2F33", 80)
    box = skrzynka((0.42, 0.22, 0.07), FARBA, "#3B3F45", 0.015)
    box += skrzynka((0.1, 0.05, 0.01), LAMPA, "#58D26A", 0.002).przesun(
        0.12, 0.05, 0.036)
    result += box.przesun(0, 0.15, 0.97).wokol(12)
    return result + pierscien(0.97, 0, 0.035, 0.035) + pierscien(
        0.97, 0.265, 0.035, 0.035)


@czesc("generator-rtg", "Generator izotopowy", "Battery",
       "Pluton grzeje, termopary dają prąd. Działa w ciemności 14 lat.",
       mass=57, power=300, charge=600)
def generator_rtg():
    body = walec(0.17, 1.05, FARBA, "#26282B", 0.03, 40)
    fin = wytlocz([(0.16, 0.05), (0.36, 0.09), (0.36, 0.96), (0.16, 1.0)],
                  0.012, FARBA, "#303338", 0.002)
    result = body + sum(fin.obroc("y", 45 * i) for i in range(8))
    result += walec(0.12, 0.08, STAL, STALOWY, 0.01, 32).przesun(0, 1.04, 0)
    result = result.obroc("x", 90).przesun(0, 0, 0.35)
    for a in (0, 120, 240):
        result += pret((0, 0.14, 0.38), (0, 0.2, 0.0), 0.03, ALUMINIUM,
                       STALOWY).obroc("z", a)
    return result


@czesc("ogniwo-paliwowe", "Ogniwo paliwowe", "Battery",
       "Z wodoru i tlenu robi prąd i wodę do picia.",
       mass=95, power=1500, charge=1800)
def ogniwo_paliwowe():
    result = walec(0.24, 0.8, STAL, "#9FA2A5", 0.03, 40).przesun(0, -0.4, 0.3)
    for y in (-0.36, -0.1, 0.16, 0.32):
        result += pierscien(0.24, y, 0.04, 0.02, ALUMINIUM).przesun(0, 0, 0.3)
    result += kula(0.15, ZLOTA_FOLIA, ZLOTY, 28).przesun(0.34, 0.12, 0.2)
    result += kula(0.15, SREBRNA_FOLIA, SREBRNY, 28).przesun(-0.34, 0.12, 0.2)
    for x in (-0.34, 0.34):
        result += przewod([(x, -0.03, 0.2), (x, -0.2, 0.22),
                           (x * 0.7, -0.26, 0.3)], 0.018)
    return result + skrzynka((0.8, 0.5, 0.04), ALUMINIUM, STALOWY, 0.01)


# --------------------------------------------------------------- reszta

@czesc("oslona-cieplna", "Osłona cieplna 3,9 m", "Shield",
       "Żywica w plastrze miodu. Zwęgla się i unosi ciepło.",
       length=0.35, radius=1.95, mass=1100, heatLimit=3000)
def oslona_cieplna():
    r = 1.95
    result = tocz([(0, 0), (0.7, 0.03), (1.3, 0.1), (1.75, 0.2), (r, 0.28),
                   (r + 0.02, 0.32), (r, 0.35), (0, 0.35)], ABLATOR,
                  "#6B4A31", 112)
    for i in range(6):
        result += walec(0.06, 0.012, STAL, "#4A4643", 0.003, 20).obroc(
            "x", 180).przesun(0, 0.045, 1.0).obroc("y", 60 * i)
    return result


@czesc("spadochron", "Spadochron", "Parachute",
       "Trzy czasze z nylonu. Otwórz poniżej 250 m/s.",
       length=0.6, radius=0.5, mass=290, openDrag=1600,
       canopies=3,
       openModel="spadochron-otwarty")
def spadochron():
    result = tocz([(0, 0), (0.5, 0), (0.5, 0.36), (0.42, 0.52), (0.2, 0.6),
                   (0, 0.6)], FARBA, "#E0762B", 56, panels=(0.52, 0.2))
    result += pierscien(0.5, 0.0, 0.05, 0.015)
    for a in range(0, 360, 60):
        result += skrzynka((0.06, 0.12, 0.03), STAL, STALOWY, 0.006).przesun(
            0, 0.16, 0.505).obroc("y", a)
    return result


@czesc("kratownica", "Kratownica", "Structure",
       "Aluminiowe rury. Odsuwa jedno od drugiego.",
       length=3.0, radius=0.6, mass=190)
def kratownica():
    corners = [(np.sin(a) * 0.6, np.cos(a) * 0.6)
               for a in np.radians([45, 135, 225, 315])]
    def at(i, y):
        return (corners[i % 4][0], y, corners[i % 4][1])
    result = 0
    for i in range(4):
        result += rura([at(i, 0), at(i, 3)], 0.04, ALUMINIUM, "#C4C6C8", 12)
        for k in range(4):
            y = 0.75 * k
            a, b = (i, i + 1) if k % 2 else (i + 1, i)
            result += rura([at(a, y), at(b, y + 0.75)], 0.022, ALUMINIUM,
                           "#B2B4B6", 8)
        for k in range(5):
            result += rura([at(i, 0.75 * k), at(i + 1, 0.75 * k)], 0.022,
                           ALUMINIUM, "#B2B4B6", 8)
            result += kula(0.055, STAL, "#8D8F92", 16).przesun(
                *at(i, 0.75 * k))
    return result


@czesc("kola-reakcyjne", "Koła reakcyjne", "Thruster",
       "Trzy koła zamachowe obracają statek samym prądem.",
       length=0.4, radius=0.62, mass=85, power=-45)
def kola_reakcyjne():
    result = walec(0.6, 0.06, ALUMINIUM, STALOWY, 0.01)
    result += walec(0.6, 0.06, ALUMINIUM, STALOWY, 0.01).przesun(0, 0.34, 0)
    wheel = tocz([(0, -0.08), (0.12, -0.08), (0.16, -0.05), (0.16, 0.05),
                  (0.12, 0.08), (0, 0.08)], STAL, "#A2A5A8", 40)
    wheel += sruby(0.16, 0, 12, 0.01)
    for a, axis in ((0, 0), (120, 1), (240, 2)):
        one = wheel.obroc("x", 90 if axis else 0).obroc("z", 60 * axis)
        result += one.przesun(0, 0.2, 0.33).obroc("y", a)
    for i in range(6):
        result += pret((0, 0.05, 0.56), (0, 0.35, 0.56), 0.04, ALUMINIUM,
                       STALOWY).obroc("y", 60 * i + 30)
    return result + walec(0.14, 0.24, ZLOTA_FOLIA, ZLOTY, 0.02, 32).przesun(
        0, 0.08, 0)


@czesc("teleskop", "Teleskop Sokole Oko", "Science",
       "Lustro 60 cm i kamera, która liczy pojedyncze fotony.",
       length=2.0, radius=0.42, mass=210, power=-90)
def teleskop():
    result = tocz([(0, 0), (0.36, 0), (0.4, 0.05), (0.4, 1.9), (0.38, 1.98),
                   (0.36, 1.98), (0.35, 0.5), (0, 0.42)], SREBRNA_FOLIA,
                  "#C9CBCE", 64)
    result += tocz([(0.355, 1.97), (0.345, 0.5)], FARBA, "#08090A", 56)
    result += tocz([(0.3, 0.52), (0, 0.45)], SZKLO, "#22262C", 48)
    for a in (0, 120, 240):
        result += skrzynka((0.01, 0.05, 0.36), FARBA, "#101113").przesun(
            0, 1.6, 0.18).obroc("y", a)
    result += walec(0.08, 0.1, FARBA, "#101113", 0.01, 24).przesun(0, 1.55, 0)
    lid = walec(0.41, 0.03, ZLOTA_FOLIA, ZLOTY, 0.008, 56)
    result += lid.przesun(0, 0, 0.41).obroc("x", -105).przesun(0, 1.99, -0.42)
    for y in (0.2, 1.1):
        result += pierscien(0.4, y, 0.06, 0.02, WEGIEL, GRAFIT)
    return result + skrzynka((0.3, 0.34, 0.14), FARBA, "#2B2D31", 0.02
                             ).przesun(0, 0.65, 0.45)


@czesc("magnetometr", "Magnetometr", "Science",
       "Czujnik na długim wysięgniku, z dala od stali statku.",
       mass=14, power=-5)
def magnetometr():
    result = skrzynka((0.16, 0.16, 0.14), ALUMINIUM, STALOWY, 0.02).przesun(
        0, 0, 0.05)
    corners = [(0.05, 0.05), (-0.05, 0.05), (-0.05, -0.05), (0.05, -0.05)]
    for i in range(4):
        x, y = corners[i]
        result += rura([(x, y, 0.1), (x * 0.5, y * 0.5, 3.1)], 0.006, WEGIEL,
                       GRAFIT, 6)
        for k in range(12):
            s, e = 1 - 0.5 * k / 12, 1 - 0.5 * (k + 1) / 12
            u, v = corners[(i + 1) % 4]
            result += rura([(x * s, y * s, 0.1 + 0.25 * k),
                            (u * e, v * e, 0.35 + 0.25 * k)], 0.003, WEGIEL,
                           GRAFIT, 5)
    return result + skrzynka((0.13, 0.13, 0.2), ZLOTA_FOLIA, ZLOTY, 0.015
                             ).przesun(0, 0, 3.2)


@czesc("spektrometr", "Spektrometr", "Science",
       "Rozkłada światło planety i mówi, z czego jest jej powietrze.",
       mass=22, power=-28)
def spektrometr():
    result = skrzynka((0.5, 0.36, 0.28), TKANINA, "#ECEAE0", 0.03).przesun(
        0, 0, 0.16)
    tube = tocz([(0.07, 0), (0.07, 0.2), (0.1, 0.3), (0.09, 0.3),
                 (0.055, 0.2), (0, 0.14)], FARBA, "#17181A", 28)
    result += tube.obroc("x", 90).przesun(-0.12, 0.02, 0.28)
    result += tube.skaluj(0.6).obroc("x", 90).przesun(0.12, 0.06, 0.28)
    fin = skrzynka((0.012, 0.3, 0.12), ALUMINIUM, "#D8DADC", 0.003)
    result += sum(fin.przesun(0.27, 0, 0.16).przesun(0.02 * i, 0, 0)
                  for i in range(5))
    return result


@czesc("reflektor", "Reflektor", "Structure",
       "Szperacz do lądowania po ciemku.", mass=6, power=-90)
def reflektor():
    lamp = tocz([(0.05, 0), (0.09, 0.02), (0.13, 0.14), (0.14, 0.17),
                 (0.125, 0.17), (0.1, 0.14), (0, 0.14)], FARBA, "#33363A", 36)
    lamp += tocz([(0.12, 0.145), (0, 0.15)], LAMPA, "#FFF1D6", 36)
    fork = skrzynka((0.34, 0.03, 0.04), ALUMINIUM, STALOWY, 0.006)
    return lamp.obroc("x", 105).przesun(0, -0.02, 0.12) + fork.przesun(
        0, 0, 0.06) + skrzynka((0.12, 0.12, 0.05), ALUMINIUM, STALOWY, 0.01)


# ------------------------------------------------- modele po włączeniu

def panel_skladany_otwarty():
    result = skrzynka((0.3, 0.3, 0.1), ALUMINIUM, STALOWY, 0.02)
    result += rura([(0, 0, 0.05), (0, 0, 0.7)], 0.04, ALUMINIUM, STALOWY)
    leaf = panel(1.75, 1.0).obroc("z", 0).obroc("x", 90)
    for i in range(5):
        result += leaf.przesun(0, 0, 1.25 + 1.04 * i)
        for x in (-0.6, 0.6):
            result += walec(0.025, 0.1, STAL, STALOWY, 0.004, 12).obroc(
                "z", 90).przesun(x + 0.05, 0, 0.73 + 1.04 * i)
    return result


def panel_duzy_otwarty():
    result = panel_duzy()
    span = 12.0
    for x in (-0.95, 0.95):
        blanket = 0
        for i in range(12):
            blanket += panel(1.62, 0.92).przesun(0, 0.5 + 0.96 * i, 0)
        result += blanket.obroc("x", 90).przesun(x, 0, 0.7)
    # Maszt z trzech prętów, skręcany jak sprężyna.
    for a in range(3):
        path = [(np.cos(a * 2.094 + z * 1.6) * 0.12,
                 np.sin(a * 2.094 + z * 1.6) * 0.12, z)
                for z in np.linspace(0.7, span + 0.3, 90)]
        result += rura(path, 0.012, STAL, STALOWY, 6)
    return result + skrzynka((3.7, 0.08, 0.1), ALUMINIUM, STALOWY, 0.02
                             ).przesun(0, 0, span + 0.35)


def antena_skladana_otwarta():
    dish = talerz(1.5, 0.42, TKANINA, "#C9A75F", 18)
    for a in (0, 120, 240):
        dish += rura([(0, 0.18, 0.9), (0, 1.15, 0.05)], 0.012, WEGIEL, GRAFIT,
                     8).obroc("y", a)
    dish += tocz([(0.05, 1.08), (0.15, 1.13), (0.15, 1.16), (0, 1.2)], FARBA,
                 "#E1DFD6", 28)
    dish += walec(0.09, 0.3, ALUMINIUM, STALOWY, 0.01, 24).przesun(0, -0.32,
                                                                   0)
    arm = rura([(0, 0.1, 0.05), (0, 0.35, 0.45), (0, 0.62, 0.85)], 0.045,
               ALUMINIUM, STALOWY)
    return arm + dish.obroc("x", 40).przesun(0, 0.85, 1.05) + skrzynka(
        (0.24, 0.24, 0.16), ALUMINIUM, STALOWY, 0.02).przesun(0, 0.1, 0.05)


def noga_czlonu_otwarta():
    leg = noga_czlonu().przesun(0, 0, -0.12).obroc("x", 112).przesun(
        0, 0.15, 0.15)
    tip = np.array((0, 0.15 + 6.4 * np.cos(np.radians(112)),
                    0.15 + 6.4 * np.sin(np.radians(112))))
    leg += silownik((0, 5.2, 0.05), tip * 0.86 + (0, 0.1, 0), 0.12)
    foot = tocz([(0, -0.08), (0.34, -0.06), (0.4, 0.04), (0.2, 0.12),
                 (0, 0.14)], ALUMINIUM, "#4B4E52", 32)
    return leg + foot.przesun(*tip)


def spadochron_otwarty():
    result = spadochron()
    for a in (0, 120, 240):
        r, high = 7.6, 46.0
        n, gores = 13, 24
        points, faces, normals = [], [], []
        x = np.linspace(0.12, 1.02, n)
        for k in range(gores * 3 + 1):
            t = 2 * np.pi * k / (gores * 3)
            # Kliny wydymają się między linkami.
            puff = 1 + 0.045 * abs(np.sin(t * gores / 2))
            for q in x:
                ang = q * np.pi / 2
                points.append((np.cos(t) * r * np.sin(ang) * puff,
                               4.6 * np.cos(ang) + high,
                               np.sin(t) * r * np.sin(ang) * puff))
        points = np.array(points)
        rows = gores * 3
        for k in range(rows):
            for j in range(n - 1):
                p, q = k * n + j, (k + 1) * n + j
                faces += [(p, q + 1, q), (p, p + 1, q + 1)]
        center = np.array((0, high - 2.5, 0))
        normals = points - center
        normals /= np.linalg.norm(normals, axis=1, keepdims=True)
        places = points[:, [0, 1]]
        chute = Bryla(points, normals, places, faces, TKANINA, "#F1EFE8")
        band = np.repeat(np.arange(rows + 1), n) // 3 % 2 == 0
        chute.colors[band] = barwa("#D9541E")
        inner = chute.kopia()
        inner.faces = inner.faces[:, ::-1]
        inner.normals = -inner.normals
        inner.colors = inner.colors * 0.7
        inner.points = (inner.points - center) * 0.997 + center
        chute += inner
        for k in range(gores):
            t = 2 * np.pi * k / gores
            chute += rura([(np.cos(t) * r, high - 0.1, np.sin(t) * r),
                           (0, 14, 0)], 0.02, TKANINA, "#D8D5CB", 4, False)
        chute = chute.przesun(0, -14, 0).obroc("x", 13).przesun(0, 14, 0)
        result += chute.obroc("y", a)
    return result + rura([(0, 0.5, 0), (0, 14, 0)], 0.05, TKANINA, "#D8D5CB",
                         8)


OTWARTE = {
    "panel-skladany-otwarty": panel_skladany_otwarty,
    "panel-duzy-otwarty": panel_duzy_otwarty,
    "antena-skladana-otwarta": antena_skladana_otwarta,
    "noga-czlonu-otwarta": noga_czlonu_otwarta,
    "spadochron-otwarty": spadochron_otwarty,
}


def main(names):
    PARTS.mkdir(exist_ok=True)
    for nazwa, (function, data) in CZESCI.items():
        if names and nazwa not in names:
            continue
        zapisz(nazwa, function())
        (PARTS / f"{nazwa}.json").write_text(
            json.dumps(data, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8", newline="\n")
    for nazwa, function in OTWARTE.items():
        if not names or nazwa in names:
            zapisz(nazwa, function(), ao="spadochron" not in nazwa)


if __name__ == "__main__":
    main(sys.argv[1:])
