"""Drobne elementy, z których składają się części: dysze, śruby, przewody."""
from functools import lru_cache
from pathlib import Path

import mapbox_earcut
import numpy as np
from matplotlib.font_manager import FontProperties
from matplotlib.textpath import TextPath
from shapely import segmentize
from shapely.geometry import Polygon

from bryla import *

PISMO = Path(__file__).parents[2] / "shaders" / "jetbrains-mono.ttf"

STALOWY, TYTAN, MIEDZ = "#B9BBBD", "#8F8B86", "#B8734A"
ZLOTY, SREBRNY, GRAFIT = "#D9A441", "#D5D7DA", "#26282B"


@lru_cache(None)
def _litery(tekst):
    """Napis wysokości 1 rozcięty na trójkąty: punkty i ściany."""
    path = TextPath((0, 0), tekst, size=100, prop=FontProperties(
        fname=str(PISMO), weight="bold"))
    shape = Polygon()
    for ring in path.to_polygons(closed_only=True):
        if len(ring) > 3:
            shape = shape.symmetric_difference(Polygon(ring).buffer(0))
    shape = segmentize(shape.simplify(0.25), 14)
    points, faces, count = [], [], 0
    for one in getattr(shape, "geoms", [shape]):
        rings = [np.array(r.coords)[:-1]
                 for r in (one.exterior, *one.interiors)]
        flat = np.concatenate(rings)
        cut = mapbox_earcut.triangulate_float64(
            flat, np.cumsum([len(r) for r in rings]).astype(np.uint32))
        points.append(flat)
        faces.append(cut.reshape(-1, 3).astype(int) + count)
        count += len(flat)
    points = np.concatenate(points) / 73        # wysokość wersalika
    points -= (points.min(0) + points.max(0)) / 2
    return points, np.concatenate(faces)


def napis(tekst, r, y, wys, turn=0, color="#2B2D30", pion=False, out=0.0045):
    """Napis z szablonu na walcu o promieniu r, ze środkiem na wysokości y.

    pion = czytany z góry na dół.
    """
    flat, faces = _litery(tekst)
    flat = flat * wys
    if pion:
        flat = np.stack([flat[:, 1], -flat[:, 0]], 1)
    angle = flat[:, 0] / r
    normals = np.stack(
        [np.sin(angle), np.zeros(len(flat)), np.cos(angle)], 1)
    points = normals * (r + out)
    points[:, 1] = y + flat[:, 1]
    a, b, c = np.moveaxis(flat[faces], 1, 0)
    turned = np.cross(np.pad(b - a, ((0, 0), (0, 1))),
                      np.pad(c - a, ((0, 0), (0, 1))))[:, 2] < 0
    faces = np.where(turned[:, None], faces[:, ::-1], faces)
    return Bryla(points, normals, flat, faces, FARBA, color).obroc("y", turn)


def miech(points, promien, material=STAL, color="#C9CBCE"):
    """Elastyczny, karbowany przewód."""
    path = gladka(points, 14)
    waves = promien * (1 + 0.13 * np.sin(np.arange(len(path)) * np.pi))
    waves[1::2] *= 1.12
    return rura(path, waves, material, color, boki=18)


def pierscien(r, y, wysokosc=0.06, wystaje=0.02, material=ALUMINIUM,
              color=STALOWY, boki=64):
    """Obręcz wokół kadłuba o promieniu r, ze ściętymi brzegami."""
    f = min(wystaje, wysokosc / 3)
    return tocz(
        [(r - 0.01, y), (r + wystaje - f * 0.5, y), (r + wystaje, y + f),
         (r + wystaje, y + wysokosc - f), (r + wystaje - f * 0.5,
         y + wysokosc), (r - 0.01, y + wysokosc)], material, color, boki)


def sruby(r, y, ile, promien=0.012, material=STAL, color=STALOWY):
    """Łby śrub na obwodzie, wystające na zewnątrz."""
    leb = tocz([(promien, 0), (promien, promien * 0.6),
                (promien * 0.6, promien), (0, promien)],
               material, color, boki=6)
    return leb.obroc("x", 90).przesun(0, y, r).wokol(ile)


def kula(r, material, color, boki=32, panels=(0, 0)):
    return tocz(luk((0, 0), r, -90, 90, 16), material, color, boki,
                panels=panels)


def elipsoida(r, h, material, color, boki=64, dol=False):
    """Kopuła dna zbiornika; dol = wypukła w dół."""
    if dol:
        profil = [(np.cos(t) * r, np.sin(t) * h)
                  for t in np.linspace(-np.pi / 2, 0, 12)]
    else:
        profil = [(np.cos(t) * r, np.sin(t) * h)
                  for t in np.linspace(0, np.pi / 2, 12)]
    return tocz(profil, material, color, boki)


def dysza(gardlo, wylot, dlugosc, material=DYSZA, color="#7A756E",
          zebra=5, boki=72, grubosc=None):
    """Dzwon dyszy: wylot na y = 0, gardziel na y = dlugosc."""
    g = grubosc or 0.03 * wylot
    t = np.linspace(0, 1, 22)
    # Parabola jak u Rao: stromo od gardzieli, prosto przy wylocie.
    r = gardlo + (wylot - gardlo) * (1 - (t ** 1.75) * 0.72 - 0.28 * t)
    y = t * dlugosc
    out = list(zip(r + g, y))
    inner = list(zip(r, y))[::-1]
    bell = tocz(out, material, color, boki)
    lip = tocz([(wylot, 0), (wylot + g, 0)], material, color, boki)
    inside = tocz(inner, material, "#4A4541", boki)
    result = bell + lip + inside
    result += tocz(
        [(wylot + g * 0.9, 0), (wylot + 2.4 * g, 0.0),
         (wylot + 2.4 * g, 2.2 * g), (wylot + g * 0.9, 2.6 * g)],
        material, color, boki)
    for k in range(1, zebra):
        i = int(k / zebra * 21)
        result += tocz(
            [(r[i] + g * 0.8, y[i] - g), (r[i] + 2 * g, y[i] - 0.6 * g),
             (r[i] + 2 * g, y[i] + 0.6 * g), (r[i] + g * 0.8, y[i] + g)],
            material, color, boki)
    # Zaślepka z płytą wtryskiwacza, żeby nie było widać na wylot.
    return result + tocz(
        [(gardlo * 1.02, dlugosc * 0.985), (0, dlugosc * 0.985)],
        material, "#15110E", boki)


def przewod(points, promien, material=STAL, color=STALOWY, kolnierze=True):
    """Gładko wygięta rura z kołnierzami na końcach."""
    path = gladka(points, 9)
    result = rura(path, promien, material, color, boki=20)
    if kolnierze:
        for end, near in ((path[0], path[1]), (path[-1], path[-2])):
            axis = np.array(near) - np.array(end)
            axis /= np.linalg.norm(axis)
            result += rura(
                [end - axis * 0.2 * promien, end + axis * 0.5 * promien],
                1.45 * promien, material, color, boki=20)
            # Śruby kołnierza.
            side = np.cross(axis, [0.3, 0.8, 0.52])
            side /= np.linalg.norm(side)
            other = np.cross(axis, side)
            for t in np.arange(8) * np.pi / 4:
                spot = end + 1.24 * promien * (
                    np.cos(t) * side + np.sin(t) * other)
                result += rura(
                    [spot - 0.34 * axis * promien,
                     spot + 0.68 * axis * promien],
                    0.13 * promien, STAL, "#8D9094", boki=6)
    return result


def turbopompa(r, h, material=STAL, color=STALOWY):
    """Obudowa turbiny: walec, ślimacznica i siłowniki."""
    body = tocz(
        [(0, 0), (r * 0.7, 0), (r * 0.75, h * 0.08), (r, h * 0.2),
         (r, h * 0.42), (r * 0.72, h * 0.5), (r * 0.72, h * 0.72),
         (r * 0.9, h * 0.78), (r * 0.9, h * 0.94), (r * 0.6, h), (0, h)],
        material, color, 32)
    turns = np.linspace(0, 1.75 * np.pi, 22)
    volute = rura(
        [(np.sin(t) * r * 1.05, h * 0.31, np.cos(t) * r * 1.05)
         for t in turns], np.linspace(0.18, 0.42, 22) * r,
        material, color)
    return body + volute + sruby(r * 0.9, h * 0.86, 12, r * 0.06)


def silownik(od, do, r):
    """Siłownik hydrauliczny od punktu do punktu."""
    od, do = np.array(od, float), np.array(do, float)
    half = od + (do - od) * 0.58
    return rura([od, half], r, STAL, "#5B5E62") \
        + rura([half, do], r * 0.55, STAL, "#E1E3E5") \
        + kula(r * 1.2, STAL, STALOWY, 16).przesun(*od) \
        + kula(r * 1.0, STAL, STALOWY, 16).przesun(*do)


def dno(r, y, material=ALUMINIUM, color="#A9ACAF"):
    """Zagłębiona kopuła zbiornika z włazem i króćcami; najwyższy punkt na
    wysokości y. Zastępuje płaski wierzch."""
    t = np.linspace(0, np.pi / 2, 12)
    low = y - 0.13 * r
    result = tocz([(0.985 * r, y), (0.93 * r, y), (0.92 * r, low)], material,
                  color, 88)
    result += tocz(list(zip(0.92 * r * np.cos(t), low + 0.11 * r * np.sin(t)
                            )), material, color, 80, panels=(0.9 * r, 0.3 * r))
    result += sruby(0, 0, 1, 0.008 * r + 0.004).obroc("x", -90).przesun(
        0, y, 0.957 * r).wokol(int(18 * r + 14))
    right = lambda u: low + 0.11 * r * np.sqrt(max(1 - (u / 0.92) ** 2, 0))
    lid = walec(0.13 * r, 0.018 * r, material, "#C3C6C9", 0.004 * r, 40)
    lid += sruby(0.1 * r, 0.018 * r, 1, 0.006 * r).obroc("x", 0)
    result += lid.przesun(0, right(0) - 0.004 * r, 0)
    for turn, u, k in ((35, 0.45, 0.05), (160, 0.5, 0.035), (250, 0.4, 0.06)):
        stub = walec(k * r, 0.05 * r, STAL, STALOWY, 0.006 * r, 24)
        stub += pierscien(k * r, 0.03 * r, 0.014 * r, 0.012 * r, STAL)
        result += stub.przesun(0, right(u) - 0.02 * r, u * r).obroc("y", turn)
    a, b = np.radians((35, 250))
    return result + przewod(
        [(np.sin(a) * 0.45 * r, right(0.45) + 0.02 * r, np.cos(a) * 0.45 * r),
         (np.sin(a) * 0.7 * r, right(0.7) + 0.03 * r, np.cos(a) * 0.7 * r),
         (np.sin(a) * 0.93 * r, y - 0.05 * r, np.cos(a) * 0.93 * r)],
        0.018 * r, STAL, STALOWY)


def plyta(r, y, h, material=ALUMINIUM, color="#A9ACAF"):
    """Płyta mocująca silnik: żebra, piasta i otwory; wierzch na y."""
    result = tocz([(0, y - 0.6 * h), (0.94 * r, y - 0.6 * h),
                   (0.94 * r, y), (r - 0.002, y)], material, color, 88,
                  panels=(0.5 * r, 0.3 * r))
    result += tocz([(0, y - h), (0.94 * r, y - h)], material,
                   "#8A8D90", 72, panels=(0.5 * r, 0.31 * r))
    for ring in (0.36, 0.66, 0.9):
        result += pierscien(ring * r, y - h - 0.02, 0.03, 0.012, material,
                            "#9A9DA0", 64)
    for k in range(8):
        result += pret((0, y - h, 0.3 * r), (0, y - h, 0.92 * r), 0.035,
                       material, "#9A9DA0").obroc("y", 45 * k + 22.5)
    rib = skrzynka((0.03 * r, 0.55 * h, 0.74 * r), material, color, 0.004)
    result += rib.przesun(0, y - 0.32 * h, 0.55 * r).wokol(12)
    result += walec(0.2 * r, 0.55 * h, STAL, "#8D9094", 0.1 * h, 48).przesun(
        0, y - 0.6 * h, 0)
    hole = walec(0.055 * r, 0.02 * h, FARBA, "#0C0D0E", 0, 20)
    return result + hole.przesun(0, y - 0.605 * h, 0.6 * r).wokol(12, 15)


SRUBKA = tocz([(0.005, 0), (0.004, 0.003), (0, 0.004)], STAL, "#8F9296",
              8).obroc("x", 90)
ZNAKI = ("NO STEP", "GSE VENT", "PULL TO OPEN", "LOX FILL", "GROUND PWR",
         "HANDS OFF", "RCS SERVICE", "N2 PURGE")


def klapa(r, y, h, szer, turn, material=FARBA, color="#D4D3CC",
          znak=None):
    """Drzwiczki serwisowe wpasowane w walec: rama, zatrzaski i znak."""
    zakres = np.degrees(szer / r)
    def pole(low, high, wide, out, color, material=material):
        angle = np.degrees(wide / r)
        return tocz([(r - 0.004, low), (r + out, low + 0.004),
                     (r + out, high - 0.004), (r - 0.004, high)], material,
                    color, max(int(angle / 4), 4), zakres=angle).obroc(
                        "y", -angle / 2)
    result = pole(y, y + h, szer, 0.004, "#5B5E61", ALUMINIUM)
    result += pole(y + 0.014, y + h - 0.014, szer - 0.028, 0.007, color)
    latch = skrzynka((0.026, 0.05, 0.008), STAL, "#8F9296", 0.003)
    for side in (-1, 1):
        for level in (0.25, 0.75):
            result += latch.przesun(0, y + level * h, r + 0.008).obroc(
                "y", side * (zakres / 2 - np.degrees(0.045 / r)))
    if znak:
        result += napis(znak, r, y + 0.5 * h, min(0.045, 0.16 * h), 0,
                        "#A3201F", out=0.009)
    # Śruby wzdłuż ramy.
    for level in np.linspace(0.06, 0.94, max(int(h / 0.09), 3)):
        for side in (-1, 1):
            result += SRUBKA.przesun(0, y + level * h, r + 0.004).obroc(
                "y", side * (zakres / 2 - np.degrees(0.007 / r)))
    return result.obroc("y", turn)


def zaluzja(r, y, h, szer, turn, color="#2A2C2F"):
    """Wywietrznik: skośne listwy w ciemnej wnęce."""
    result = skrzynka((szer, h, 0.012), FARBA, "#0E0F10", 0.003)
    for level in np.arange(-0.5 * h + 0.02, 0.5 * h - 0.01, 0.028):
        result += skrzynka((0.94 * szer, 0.02, 0.006), ALUMINIUM, color,
                           0.002).obroc("x", 32).przesun(0, level, 0.009)
    return result.przesun(0, y + h / 2, r).obroc("y", turn)


def pletwa_anteny(r, y, turn, h=0.12, color="#E6E5DF"):
    """Antena łączności w kształcie płetwy."""
    fin = wytlocz([(0, 0), (0.9 * h, 0), (0.45 * h, h), (0.1 * h, h)][::1],
                  0.012, FARBA, color, 0.004)
    fin = fin.przeksztalc([[0, 0, 1], [1, 0, 0], [0, 1, 0]])
    base = skrzynka((0.05, 1.1 * h, 0.01), ALUMINIUM, STALOWY, 0.003)
    return (fin.przesun(0, -0.45 * h, 0) + base).przesun(0, y, r).obroc(
        "y", turn)


def osprzet(r, od, do, seed, color="#D4D3CC", ile=5, omijaj=()):
    """Drobiazgi na gładkiej ścianie: drzwiczki, wywietrzniki, uchwyty
    i anteny w stałych, ale nierównych miejscach."""
    random = np.random.default_rng(seed)
    result, size = 0, min(0.35 * r + 0.12, 0.6)
    for i in range(ile):
        turn = 360 * (i + 0.35 + 0.3 * random.random()) / ile
        if any(abs((turn - at + 180) % 360 - 180) < 24 for at in omijaj):
            continue
        h = min(size * random.uniform(0.6, 1.2), 0.5 * (do - od))
        y = random.uniform(od, max(do - h, od + 1e-3))
        kind = i % 4
        if kind == 1 and h > 0.12:
            result += zaluzja(r, y, 0.7 * h, 0.7 * size, turn)
        else:
            result += klapa(r, y, h, size * random.uniform(0.7, 1.1), turn,
                            color=color,
                            znak=ZNAKI[int(random.integers(len(ZNAKI)))])
        if kind == 3:
            result += pletwa_anteny(
                r, min(y + h + 0.12, do), turn, 0.06 + 0.05 * r)
    return result


def zebrowanie(r, y, h, color, material=FARBA):
    """Usztywniony pas kadłuba: pionowe żebra między dwiema obręczami."""
    ile = max(int(2 * np.pi * r / 0.13), 24)
    rib = skrzynka((0.028, h - 0.05, 0.03), material, color, 0.006)
    result = rib.przesun(0, y + h / 2, r + 0.008).wokol(ile)
    for level in (y, y + h - 0.05):
        result += pierscien(r, level, 0.05, 0.026, material, color, 96)
        result += sruby(r + 0.024, level + 0.025, ile // 2, 0.007)
    return result


def zlacze(r, y, turn, opis):
    """Płyta naziemnych przyłączy: zawory, wtyki i opis."""
    result = klapa(r, y, 0.52, 0.42, 0, ALUMINIUM, "#8E9194")
    for x, level, size in ((-0.09, 0.34, 0.07), (0.09, 0.34, 0.05),
                           (-0.09, 0.14, 0.045), (0.07, 0.15, 0.055)):
        plug = tocz([(size, 0), (size, 0.03), (0.8 * size, 0.035),
                     (0.8 * size, 0.06), (0.62 * size, 0.06),
                     (0.6 * size, 0.02), (0, 0.02)], STAL, STALOWY, 28)
        plug += sruby(0, 0, 1, 0.006).przesun(0, 0, 0)
        result += plug.obroc("x", 90).przesun(0, y + level, r).obroc(
            "y", np.degrees(x / r))
    return (result + napis(opis, r, y + 0.6, 0.06)).obroc("y", turn)


def drabina_przewodow(r, od, do, szer=0.16, grub=0.07, color=BIALY):
    """Osłona przewodów wzdłuż zbiornika, z obejmami."""
    h = do - od
    duct = skrzynka((szer, h, grub), FARBA, color, 0.02).przesun(
        0, od + h / 2, r + grub / 2 - 0.01)
    for y in np.arange(od + 0.3, do - 0.1, 0.9):
        duct += skrzynka(
            (szer + 0.05, 0.045, grub + 0.02), ALUMINIUM, STALOWY, 0.008
        ).przesun(0, y, r + grub / 2 - 0.005)
    return duct


def porecze(r, y, wys=0.5):
    """Uchwyt dla astronauty."""
    return rura(gladka([
        (0, y, r), (0, y + 0.02, r + 0.06), (0, y + wys - 0.02, r + 0.06),
        (0, y + wys, r)], 4), 0.012, FARBA, "#C7A03A", 8)


def rcs(r=0.1):
    """Blok czterech dysz sterujących; przyczepiony tyłem do z = 0."""
    block = skrzynka(
        (2.0 * r, 2.0 * r, 1.1 * r), FARBA, "#D8D8D4", 0.18 * r
    ).przesun(0, 0, 0.55 * r)
    cone = tocz(
        [(0.62 * r, 0), (0.66 * r, 0.02 * r), (0.3 * r, 0.95 * r),
         (0.24 * r, 1.15 * r), (0.2 * r, 1.15 * r), (0.26 * r, 0.9 * r),
         (0.58 * r, 0.03 * r), (0.62 * r, 0)], DYSZA, "#5F5A54", 24)
    # Wylot na zewnątrz: odwrócony, wierzchołek przy bloku.
    cone = cone.obroc("x", 180).przesun(0, 1.95 * r, 0.6 * r)
    return block + sum(cone.obroc("z", 90 * i)
                       for i in range(4))

