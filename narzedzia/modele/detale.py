"""Drobne elementy, z których składają się części: dysze, śruby, przewody."""
import numpy as np

from bryla import *

STALOWY, TYTAN, MIEDZ = "#B9BBBD", "#8F8B86", "#B8734A"
ZLOTY, SREBRNY, GRAFIT = "#D9A441", "#D5D7DA", "#26282B"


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
    path = gladka(points, 7)
    result = rura(path, promien, material, color, boki=14)
    if kolnierze:
        for end, near in ((path[0], path[1]), (path[-1], path[-2])):
            axis = np.array(near) - np.array(end)
            axis /= np.linalg.norm(axis)
            result += rura(
                [end - axis * 0.2 * promien, end + axis * 0.5 * promien],
                1.45 * promien, material, color, boki=14)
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


def silnik(wylot, wysokosc, gardlo_udzial=0.17, dzwon=0.62,
           kolor_dyszy="#7A756E", seed=1):
    """Silnik ciekły: dzwon, komora, turbopompa, przewody i rama."""
    gardlo = wylot * gardlo_udzial
    bell = wysokosc * dzwon
    w = wylot
    engine = dysza(gardlo, w, bell, color=kolor_dyszy)
    top = bell
    chamber = tocz(
        [(gardlo * 1.05, top), (gardlo * 1.12, top + 0.05 * w),
         (gardlo * 1.9, top + 0.28 * w), (gardlo * 2.0, top + 0.36 * w),
         (gardlo * 2.0, top + 0.72 * w), (gardlo * 2.35, top + 0.74 * w),
         (gardlo * 2.35, top + 0.86 * w), (gardlo * 1.7, top + 0.98 * w),
         (0, top + 1.0 * w)], STAL, "#A7A39C", 40)
    engine += chamber
    engine += sruby(gardlo * 2.35, top + 0.8 * w, 20, 0.018 * w)
    # Rozdzielacz paliwa wokół gardzieli.
    engine += rura(
        [(np.sin(t) * gardlo * 1.75, top + 0.02 * w,
          np.cos(t) * gardlo * 1.75)
         for t in np.linspace(0, 2 * np.pi, 33)],
        0.055 * w, STAL, STALOWY, zamknij=False)
    pump = turbopompa(0.2 * w, 0.95 * w).przesun(
        0.62 * w, top - 0.1 * w, 0.05 * w)
    engine += pump
    engine += przewod(
        [(0.62 * w, top + 0.85 * w, 0.05 * w),
         (0.55 * w, top + 1.15 * w, 0.1 * w),
         (0.25 * w, top + 1.12 * w, 0.15 * w),
         (0.12 * w, top + 0.92 * w, 0.1 * w)], 0.07 * w)
    engine += przewod(
        [(0.62 * w, top - 0.1 * w, 0.05 * w),
         (0.6 * w, top - 0.34 * w, 0.0),
         (0.45 * w, top - 0.3 * w, -0.05 * w),
         (gardlo * 1.75, top + 0.02 * w, -0.03 * w)], 0.055 * w)
    # Wydech turbiny opada wzdłuż dzwonu.
    engine += przewod(
        [(0.72 * w, top + 0.18 * w, 0.18 * w),
         (0.92 * w, top - 0.1 * w, 0.3 * w),
         (0.95 * w, top - 0.42 * w, 0.32 * w),
         (0.98 * w, top - 0.62 * w, 0.34 * w)], 0.06 * w, DYSZA, "#5C554E")
    engine += przewod(
        [(-gardlo * 1.8, top + 0.5 * w, 0.1 * w),
         (-0.5 * w, top + 0.62 * w, 0.16 * w),
         (-0.52 * w, top + 0.95 * w, 0.1 * w),
         (-0.2 * w, top + 1.1 * w, 0.02 * w)], 0.045 * w, STAL, MIEDZ)
    # Siłowniki przechylające i rama do kadłuba.
    ceiling = wysokosc
    for x, z in ((-0.62, 0.55), (-0.62, -0.55)):
        engine += silownik(
            (x * w, ceiling, z * w), (x * 0.42 * w, top + 0.05 * w,
                                      z * 0.42 * w), 0.045 * w)
    for turn in (45, 135, 225, 315):
        engine += pret(
            (0, top + 0.95 * w, 0), (0.5 * w, ceiling, 0.5 * w),
            0.05 * w, ALUMINIUM, STALOWY).obroc("y", turn - 45)
    # Cienkie przewody i skrzynka sterownika.
    engine += skrzynka(
        (0.3 * w, 0.26 * w, 0.16 * w), FARBA,
        "#33363A", 0.012 * w).przesun(-0.38 * w, top + 0.4 * w, -0.34 * w)
    random = np.random.default_rng(seed)
    for i in range(5):
        a, b = random.uniform(0, 6.28, 2)
        engine += rura(gladka([
            (np.cos(a) * gardlo * 2.1, top + 0.78 * w,
             np.sin(a) * gardlo * 2.1),
            (np.cos(a) * 0.5 * w, top + random.uniform(0.5, 0.9) * w,
             np.sin(a) * 0.5 * w),
            (np.cos(b) * 0.45 * w, top + random.uniform(0.0, 0.3) * w,
             np.sin(b) * 0.45 * w),
            (np.cos(b) * gardlo * 1.8, top, np.sin(b) * gardlo * 1.8)], 6),
            0.014 * w, STAL, "#C9CBCD", 8)
    return engine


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

