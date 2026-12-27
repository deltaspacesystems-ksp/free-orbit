"""Części samolotów: kabiny, kadłuby, skrzydła, stery, podwozia i silniki
odrzutowe.

  python narzedzia/modele/samoloty.py          (albo nazwy wybranych)

Samolot leci w stronę +Y, a brzuch ma od strony +Z, więc kabiny patrzą
w stronę -Z.
"""
import sys

from bryla import *
from czesci import *
from detale import *

CZESCI.clear()
OTWARTE.clear()

BIEL, GRANAT, STALOWA = "#E9E8E2", "#1D3F7A", "#7E868D"
CIEMNY, OPONA = "#26282B", "#17181A"

# Nafta lotnicza w kadłubie, który mieści też ludzi i przewody, kg/m³.
NAFTA = 560


def zaokr(value):
    """Trzy cyfry znaczące, jak w katalogu."""
    return float(f"{value:.3g}") if value < 100 else round(
        float(f"{value:.3g}"))


def pochyl(bryla, ile, od):
    """Przesuwa w stronę grzbietu to, co niżej niż od, o tyle na metr."""
    return bryla.przeksztalc(
        np.array([[1, 0, 0], [0, 1, 0], [0, ile, 1]], float),
        (0, 0, -ile * od))


# ---------------------------------------------------------------- kabiny

def kabina(r, h, owiewka, tepy=0.14, kolor=BIEL, pas=GRANAT):
    """Dziób z kroplową owiewką: (dół, góra, szerokość) w metrach."""
    result = tocz([(0, 0), (r, 0)] + ostrolukowy(r, h, tepy)[1:], FARBA,
                  kolor, 88, panels=(0.9, 0.7))
    low, high, wide = owiewka
    middle, half = (low + high) / 2, (high - low) / 2
    profil = ostrolukowy(r, h, tepy)
    at = float(np.interp(middle, [q[1] for q in profil],
                         [q[0] for q in profil]))
    bubble = kula(1, SZKLO, "#10161C", 48).skaluj(wide, half, 0.62 * wide + 0.1
                                                  )
    result += bubble.przesun(0, middle, -at + 0.1)
    for share in (-0.35, 0.3):
        w = np.sqrt(1 - share * share)
        arch = [(np.sin(t) * wide * w * 1.01, middle + share * half,
                 -at + 0.1 - np.cos(t) * (0.62 * wide + 0.1) * w * 1.01)
                for t in np.linspace(-1.5, 1.5, 17)]
        result += rura(arch, 0.022, FARBA, kolor, 8)
    result += rura([(0, h - 0.03, 0), (0, h + 0.5 * r, 0)], [0.02, 0.008],
                   STAL, STALOWY, 10)
    result += osprzet(r - 0.012 * r, 0.24 * r, 0.24 * h, int(100 * r),
                      kolor, 6, (180,))
    # Czujniki kąta natarcia i ciśnienia po obu stronach nosa.
    at = float(np.interp(0.78 * h, [q[1] for q in profil],
                         [q[0] for q in profil]))
    for turn in (100, -100):
        result += rura([(0, 0.78 * h, at - 0.02), (0, 0.78 * h, at + 0.07),
                        (0, 0.78 * h + 0.09, at + 0.075)], 0.007, STAL,
                       STALOWY, 8).obroc("y", turn)
    result += obwod(r, 0.1, 0.12 * r, FARBA, pas, 0.006)
    return result + pierscien(r, 0, 0.06, 0.01)


@czesc("kabina-11", "Trainer Cockpit 1.1 m", "Capsule",
       "One seat and a good view. For your first plane.",
       length=2.9, radius=0.55, mass=340, charge=3600, power=-60)
def kabina_11():
    return kabina(0.55, 2.9, (0.35, 1.95, 0.36), pas="#E16F30")


@czesc("kabina-17", "Fighter Cockpit 1.7 m", "Capsule",
       "A bubble canopy and a sharp nose for supersonic flight.",
       length=4.6, radius=0.85, mass=950, charge=7200, power=-150,
       heatLimit=1700)
def kabina_17():
    return kabina(0.85, 4.6, (0.7, 3.0, 0.46), kolor="#8E969C",
                  pas="#B3202A")


@czesc("kabina-37", "Airliner Cockpit 3.7 m", "Capsule",
       "The blunt nose of an airliner. Room for a crew of four.",
       length=4.6, radius=1.85, mass=3400, charge=36000, power=-600)
def kabina_37():
    r, h = 1.85, 4.6
    profil = [(r * np.cos(t) ** 0.72, h * np.sin(t) ** 1.0)
              for t in np.linspace(0, np.pi / 2 - 1e-3, 26)]
    result = tocz([(0, 0)] + profil + [(0, h)], FARBA, BIEL, 104,
                  panels=(1.1, 0.8))
    # Sześć szyb w pasie nad nosem.
    for turn in (180 - 50, 180 - 30, 180 - 10, 180 + 10, 180 + 30, 180 + 50):
        y = 3.05 - 0.35 * abs(turn - 180) / 50
        at = float(np.interp(y, [q[1] for q in profil],
                             [q[0] for q in profil]))
        result += okno(0.38, 0.5).obroc("x", -46).przesun(
            0, y, at - 0.0).obroc("y", turn)
    for turn in (90, -90):
        # Drzwi leżą w poprzek kadłuba, bo samolot stoi na brzuchu.
        result += klapa(1.845, 0.35, 0.86, 1.75, turn)
        result += okno(0.26, 0.2).przesun(0, 0.78, 1.85).obroc(
            "y", turn + (16 if turn < 0 else -16))
    result += osprzet(1.83, 0.3, 1.1, 37, BIEL, 7, (90, 270))
    return result + pierscien(r, 0, 0.08, 0.012, boki=96)


@czesc("kabina-prom", "Shuttle Cockpit 3.7 m", "Capsule",
       "Comes back from orbit on a belly of black tiles.",
       length=5.6, radius=1.85, mass=6200, jet=1500, jetIsp=280,
       monopropellant=420, charge=60000, power=-900, heatLimit=1950)
def kabina_prom():
    r, h = 1.85, 5.6
    profil = ostrolukowy(r, h, 0.42)
    result = tocz([(0, 0), (r, 0)] + profil[1:], FARBA, "#ECEBE6", 112,
                  panels=(0.6, 0.6))
    belly = tocz([(x + 0.012, y) for x, y in profil], ABLATOR, "#1C1D1F", 64,
                 zakres=190, panels=(0.3, 0.3)).obroc("y", -95)
    result += belly
    for turn in (180 - 42, 180 - 25, 180 - 8, 180 + 8, 180 + 25, 180 + 42):
        at = float(np.interp(3.1, [q[1] for q in profil],
                             [q[0] for q in profil]))
        result += okno(0.4, 0.42).obroc("x", -32).przesun(
            0, 3.1, at).obroc("y", turn)
    port = tocz([(0.09, -0.02), (0.09, 0.02), (0.06, 0.02), (0.03, -0.03),
                 (0, -0.03)], DYSZA, "#3B3631", 20).obroc("x", 90)
    for turn in (100, 112, 180, 260, 248):
        result += port.obroc("x", -36).przesun(0, 4.3, 1.02).obroc("y", turn)
    return result + pierscien(r, 0, 0.1, 0.015, boki=96) + flaga(
        r, 0.9, 1.1).obroc("y", 108)


# --------------------------------------------------------------- kadłuby

def rura_kadluba(r, h, okna=0, pas=GRANAT, kolor=BIEL):
    """Odcinek kadłuba; okna to ich odstęp w metrach, 0 = bez okien."""
    result = tocz([(0, 0), (r, 0), (r, h)], FARBA, kolor, 96,
                  panels=(2 * np.pi * r / 10, 0.8))
    for turn in (90, -90):
        result += pierscien(r, 0.5 * h, 0.012, 0.003, FARBA, kolor, 88
                            ) if turn > 0 else 0
        stripe = tocz([(r + 0.003, 0.05), (r + 0.003, h - 0.05)], FARBA, pas,
                      10, zakres=9).obroc("y", turn - 4.5 + (
                          14 if turn > 0 else -14))
        result += stripe
        if okna:
            with uproszczone(0.5):
                pane = wytlocz(
                    [(np.cos(t) * 0.15, np.sin(t) * 0.11) for t in
                     np.linspace(0, 2 * np.pi, 14, endpoint=False)], 0.03,
                    SZKLO, "#0E1218", 0.004)
            for y in np.arange(okna, h - 0.3, okna):
                result += pane.przesun(0, y, r).obroc("y", turn)
    result += osprzet(r, 0.15, h - 0.3, int(100 * r + h), kolor,
                      5 + int(h / 2), (90, 270))
    # Światło ostrzegawcze na grzbiecie i dreny pod brzuchem.
    result += kula(0.045, LAMPA, "#FF3B30", 16).przesun(0, 0.6 * h, -r)
    for y in np.arange(0.4, h - 0.2, 1.1):
        result += rura([(0, y, r - 0.01), (0, y - 0.03, r + 0.05)], 0.008,
                       STAL, STALOWY, 8)
    return result + pierscien(r, 0, 0.05, 0.006, boki=96) + pierscien(
        r, h - 0.05, 0.05, 0.006, boki=96) + plyta(r, h, 0.08)


def ogon(r, h, koniec, kolor=BIEL):
    """Zwężenie na końcu kadłuba, podniesione, żeby nie szorowało o pas."""
    t = np.linspace(0, 1, 16)
    profil = list(zip(koniec + (r - koniec) * np.sin(t * np.pi / 2) ** 0.9,
                      t * h))
    cone = tocz([(0, 0)] + profil + [(0, h)], FARBA, kolor, 88,
                panels=(0.9, 0.8))
    return pochyl(cone, (r - koniec) * 0.72 / h, h) + pierscien(
        r, h - 0.05, 0.05, 0.006, boki=88)


def kadluby():
    for nazwa, name, r, h, pas in (
            ("kadlub-11", "Fuel Fuselage 1.1 m", 0.55, 2.4, "#E16F30"),
            ("kadlub-17-krotki", "Fuel Fuselage 1.7 m, short", 0.85, 2.5,
             "#B3202A"),
            ("kadlub-17-dlugi", "Fuel Fuselage 1.7 m, long", 0.85, 5.0,
             "#B3202A"),
            ("kadlub-37-paliwo", "Fuel Fuselage 3.7 m", 1.85, 6.0,
             GRANAT)):
        fuel = zaokr(np.pi * r * r * h * NAFTA)
        kolor = "#8E969C" if r == 0.85 else BIEL
        czesc(nazwa, name, "Tank",
              "Kerosene in the fuselage. Wings go on the sides.",
              length=h, radius=r, mass=zaokr(32 * 2 * np.pi * r * h),
              fuel=fuel)(lambda r=r, h=h, pas=pas, kolor=kolor:
                         rura_kadluba(r, h, 0, pas, kolor))
    for nazwa, name, h, osoby in (
            ("kadlub-37-pasazerski", "Passenger Cabin 3.7 m", 6.0, 42),
            ("kadlub-37-pasazerski-dlugi", "Passenger Cabin 3.7 m, long",
             12.0, 90)):
        czesc(nazwa, name, "Structure",
              f"Windows, seats and room for {osoby} people.", length=h,
              radius=1.85, mass=round(36 * 2 * np.pi * 1.85 * h
                                      + 60 * osoby), power=-15 * osoby,
              charge=18000)(lambda h=h: rura_kadluba(1.85, h, 0.53))
    for nazwa, name, r, h, koniec in (
            ("ogon-11", "Tail Cone 1.1 m", 0.55, 2.4, 0.13),
            ("ogon-17", "Tail Cone 1.7 m", 0.85, 3.4, 0.2),
            ("ogon-37", "Tail Cone 3.7 m", 1.85, 7.5, 0.35)):
        kolor = "#8E969C" if r == 0.85 else BIEL
        czesc(nazwa, name, "Nose",
              "An upswept end. Holds the tail and leaves room to rotate on "
              "takeoff.", length=h, radius=r,
              mass=zaokr(24 * np.pi * r * h * 1.3))(
                  lambda r=r, h=h, koniec=koniec, kolor=kolor:
                  ogon(r, h, koniec, kolor))
    for nazwa, name, dol, gora, h in (
            ("adapter-20-17", "Adapter 2 to 1.7 m", 1.0, 0.85, 0.8),
            ("adapter-17-11", "Adapter 1.7 to 1.1 m", 0.85, 0.55, 1.2),
            ("adapter-37-17", "Adapter 3.7 to 1.7 m", 1.85, 0.85, 3.2)):
        t = np.linspace(0, 1, 12)
        profil = [(0, 0)] + list(zip(
            gora + (dol - gora) * (0.5 + 0.5 * np.cos(t * np.pi)), t * h)
            ) + [(0, h)]
        czesc(nazwa, name, "Coupler", "A smooth step between fuselages.",
              length=h, radius=dol, mass=zaokr(110 * dol * dol + 30))(
                  lambda profil=profil, dol=dol: tocz(
                      profil, FARBA, BIEL, 88, panels=(0.9, 0.6))
                  + pierscien(dol, 0, 0.05, 0.006))


@czesc("kadlub-37-ladownia", "Cargo Bay 3.7 m", "Structure",
       "Eight metres of empty space behind double doors.",
       length=8.0, radius=1.85, mass=3100)
def kadlub_37_ladownia():
    r, h = 1.85, 8.0
    result = rura_kadluba(r, h, 0, CIEMNY)
    # Drzwi na grzbiecie, z zawiasami po bokach.
    result += tocz([(r + 0.02, 0.4), (r + 0.035, 0.44), (r + 0.035, 7.56),
                    (r + 0.02, 7.6)], FARBA, "#D9D8D2", 48, zakres=130,
                   panels=(2.1, 1.8)).obroc("y", 115)
    result += rura([(0, 0.4, -r - 0.04), (0, 7.6, -r - 0.04)], 0.03, FARBA,
                   CIEMNY, 8)
    hinge = skrzynka((0.16, 0.3, 0.07), ALUMINIUM, STALOWY, 0.02)
    for turn in (115, 245):
        for y in np.linspace(0.8, 7.2, 7):
            result += hinge.przesun(0, y, r + 0.03).obroc("y", turn)
    return result


@czesc("wlot-boczny", "Air Intake", "Structure",
       "A slanted lip slows the air before the compressor.", mass=120)
def wlot_boczny():
    outline = [(-0.28, 0.0), (0.28, 0.0), (0.28, 0.42), (0.2, 0.52),
               (-0.2, 0.52), (-0.28, 0.42)]
    # Rura wzdłuż kadłuba, z tyłu wtopiona w niego.
    points, faces = [], []
    for y, scale in ((-1.6, 0.05), (-0.6, 0.75), (0.7, 1.0), (1.2, 1.0)):
        for x, z in outline:
            points.append((x * max(scale, 0.4), y + (0.35 * (0.52 - z) if
                           y > 1 else 0), z * scale))
    n = len(outline)
    for s in range(3):
        for i in range(n):
            a, b = s * n + i, s * n + (i + 1) % n
            faces.append((a, a + n, b + n, b))
    skin = wielokat(points, faces, FARBA, "#8E969C", (0.6, 0.6))
    inner = skin.kopia().skaluj(0.93, 1.0, 0.93)
    inner.faces = inner.faces[:, ::-1]
    inner.normals = -inner.normals
    inner.colors = inner.colors * 0.12
    lip = rura([points[3 * n + i] for i in list(range(n)) + [0]], 0.025,
               STAL, STALOWY, 8)
    return skin + inner.przesun(0, 0, 0.018) + lip


# --------------------------------------------------------------- skrzydła

def skrzydla():
    # Nazwa, cięciwa przy kadłubie i na końcu, wysięg, skos, grubość, masa.
    lista = (
        ("skrzydlo-male", "Small Straight Wing", 1.5, 1.0, 3.2, 0.2, 0.2,
         85, BIEL, "Slow and calm. For a first plane."),
        ("skrzydlo-szybowca", "Glider Wing", 1.3, 0.5, 8.5, 0.35, 0.17,
         190, BIEL, "Long and narrow: the most lift for the least drag."),
        ("skrzydlo-skosne", "Swept Wing", 3.2, 1.2, 5.2, -2.0, 0.26,
         420, "#8E969C", "The sweep delays the drag near the speed of sound."),
        ("skrzydlo-trapez", "Trapezoid Wing", 3.0, 0.7, 3.0, -0.9, 0.14,
         260, "#8E969C", "Thin and short, for Mach 2."),
        ("skrzydlo-delta-male", "Small Delta Wing", 2.6, 0.5, 1.9, 0.0,
         0.15, 110, "#8E969C", "A triangle for small, fast planes."),
        ("skrzydlo-delta-duze", "Large Delta Wing", 9.5, 1.4, 6.4, 0.0,
         0.6, 2900, "#ECEBE6", "Carries a shuttle home from orbit."),
        ("skrzydlo-liniowca", "Airliner Wing", 6.5, 1.9, 14.5, -5.2, 0.8,
         4600, BIEL, "Fourteen swept metres with flaps along the whole span."))
    for (nazwa, name, root, tip, span, sweep, thick, mass, kolor,
         about) in lista:
        def model(root=root, tip=tip, span=span, sweep=sweep, thick=thick,
                  kolor=kolor):
            wing = plat(root, tip, span, sweep, thick, kolor, "#5E6367")
            # Prowadnice klap i światło na końcu.
            for u in (0.25, 0.5, 0.75):
                chord = root + (tip - root) * u
                low = sweep * u + 0.25 * chord
                wing += kula(1, FARBA, kolor, 16).skaluj(
                    0.05 * chord + 0.02, 0.16 * chord, 0.03 * chord + 0.02
                ).przesun(0.12 * thick * chord / root, low, u * span)
            return wing + kula(0.02 * root + 0.02, LAMPA, "#FF3B30", 16
                               ).przesun(0, sweep + 0.8 * tip, span)
        czesc(nazwa, name, "Wing", about, mass=mass, **dane_platu(
            root, tip, span, sweep, flap=0.25))(model)


def obrotowy(root, tip, span, sweep, thick, kolor, os=0.62):
    """Płat na osi: obraca się cały, a oś jest na y = 0."""
    fin = plat(root, tip, span, sweep, thick, kolor, "#5E6367").przesun(
        0, -os * root, 0.06)
    return fin + tocz([(0.07 * root, 0), (0.07 * root, 0.05),
                       (0.04 * root, 0.09), (0, 0.09)], STAL, STALOWY, 24
                      ).obroc("x", 90)


def stery():
    for nazwa, name, root, tip, span, sweep, mass, kolor, about in (
            ("ster-wysokosci-maly", "Small Elevator", 0.9, 0.6, 1.3,
             0.0, 22, BIEL, "The whole surface turns. Put two on the tail."),
            ("ster-wysokosci", "Swept Stabilator", 1.8, 0.7, 2.1, -0.8,
             95, "#8E969C", "A fighter's all-moving tail: still works above "
                            "Mach 1."),
            ("kaczka", "Canard", 1.3, 0.35, 1.3, -0.5, 42, "#8E969C",
             "A small foreplane. Lifts the nose instead of pushing down the "
             "tail.")):
        area = (root + tip) / 2 * span
        u = (root + 2 * tip) / (root + tip) / 3
        chord = root + (tip - root) * u
        czesc(nazwa, name, "Wing", about, mass=mass,
              wingArea=round(area, 2), finSpan=span, flap=1,
              liftAt=[round(sweep * u + 0.75 * chord - 0.62 * root, 2),
                      round(u * span, 2)])(
                  lambda a=(root, tip, span, sweep, 0.09 * root, kolor):
                  obrotowy(*a))
    for nazwa, name, root, tip, span, sweep, thick, mass, kolor, about in (
            ("statecznik-pionowy-maly", "Small Vertical Tail", 1.2, 0.6,
             1.3, -0.3, 0.12, 24, BIEL, "With a rudder. Mounts on the back."),
            ("statecznik-pionowy-duzy", "Airliner Vertical Tail", 6.0,
             2.2, 6.2, -3.6, 0.6, 1400, BIEL, "A tall tail with a rudder."),
            ("statecznik-poziomy-duzy", "Airliner Horizontal Tail", 3.8,
             1.4, 6.0, -2.4, 0.4, 900, BIEL, "With an elevator on the trailing"
                                             " edge.")):
        def model(a=(root, tip, span, sweep, thick, kolor),
                  pion="pionowy" in nazwa):
            fin = plat(*a, "#5E6367")
            if not pion:
                return fin
            return fin + flaga_plaska(0.4 * a[2] ** 0.7).przesun(
                0.42 * a[4] * (1 - 0.3 * a[1] / a[0]), 0.62 * a[0]
                + 0.35 * a[3], 0.42 * a[2])
        czesc(nazwa, name, "Wing", about, mass=mass, **dane_platu(
            root, tip, span, sweep, flap=0.25))(model)


@czesc("lotka", "Elevon", "Wing",
       "Just the control surface, to mount behind a wing.", mass=26,
       wingArea=0.95,
       finSpan=1.9, liftAt=[-0.12, 0.95], flap=1, deflection=25)
def lotka():
    return plat(0.52, 0.46, 1.9, 0.0, 0.07, BIEL, "#5E6367").przesun(
        0, -0.46, 0) + rura([(0, 0, 0.05), (0, 0, 1.85)], 0.03, STAL,
                            STALOWY, 10)


# --------------------------------------------------------------- podwozie

def kolo(r, szer):
    """Opona z felgą; oś wzdłuż X, środek w zerze."""
    half = szer / 2
    tyre = tocz([(0.55 * r, -half), (0.86 * r, -half), (0.97 * r, -0.7 * half
                                                        ), (r, 0),
                 (0.97 * r, 0.7 * half), (0.86 * r, half), (0.55 * r, half)],
                GUMA, OPONA, 36)
    hub = tocz([(0, -0.6 * half), (0.5 * r, -0.6 * half), (0.56 * r, -half),
                (0.56 * r, half), (0.5 * r, 0.6 * half), (0, 0.6 * half)],
               ALUMINIUM, "#C3C6C9", 28)
    return (tyre + hub + sruby(0.5 * r, 0, 8, 0.03 * r)).obroc("z", 90)


def podwozie(h, r, rozstaw=0.0, wozek=0.0):
    """Goleń długości h z kołami; rozstaw to odstęp bliźniaczych kół."""
    leg = 0.16 * r + 0.02
    axle = np.array((0, 0, h))
    result = rura([(0, 0, 0), axle * 0.62], leg, STAL, "#E3E4E2", 18)
    result += rura([axle * 0.6, axle], leg * 0.68, STAL, "#D8DADC", 16)
    result += rura([(0, 0.55 * h, 0.02), axle * 0.55], leg * 0.55, STAL,
                   STALOWY, 12)
    # Nożyce, które nie dają kołu się obracać.
    for z, y in ((0.55, 0), (0.75, 0.13), (0.94, 0)):
        result += kula(leg * 0.5, STAL, STALOWY, 10).przesun(
            0, -leg - y * h * 0.5, z * h)
    result += pret((0, -leg, 0.55 * h), (0, -leg - 0.065 * h, 0.75 * h),
                   leg * 0.5, ALUMINIUM, STALOWY)
    result += pret((0, -leg - 0.065 * h, 0.75 * h), (0, -leg, 0.94 * h),
                   leg * 0.5, ALUMINIUM, STALOWY)
    one = kolo(r, 0.62 * r)
    pair = one if not rozstaw else (one.przesun(rozstaw / 2)
                                    + one.przesun(-rozstaw / 2))
    if not rozstaw:
        # Pojedyncze koło trzyma się widelca z jednej strony.
        pair += pret((0, 0, 0), (0.55 * r, 0, 0), leg, STAL, STALOWY)
        pair += pret((0.5 * r, 0, 0.0), (0.42 * r, 0, -1.25 * r), leg, STAL,
                     STALOWY)
        pair += pret((0.45 * r, 0, -1.2 * r), (0, 0, -1.35 * r), leg, STAL,
                     STALOWY)
    else:
        pair += rura([(-rozstaw / 2, 0, 0), (rozstaw / 2, 0, 0)], leg * 0.7,
                     STAL, STALOWY, 12)
    if wozek:
        result += rura([(0, -wozek / 2, h), (0, wozek / 2, h)], leg, STAL,
                       STALOWY, 14)
        return result + pair.przesun(0, -wozek / 2, h) + pair.przesun(
            0, wozek / 2, h)
    return result + pair.przesun(0, 0, h)


def pokrywa(dlugosc, szer):
    """Zamknięte drzwi komory podwozia."""
    door = skrzynka((szer / 2 - 0.01, dlugosc, 0.05), FARBA, "#C9CBCB", 0.015
                    ).przesun(szer / 4, 0, 0.02)
    return door.lustro("x")


def podwozia():
    for nazwa, name, h, r, rozstaw, wozek, mass, skret in (
            ("podwozie-lekkie-przednie", "Light Nose Gear", 0.75,
             0.19, 0, 0, 18, True),
            ("podwozie-lekkie", "Light Main Gear", 0.85, 0.24, 0, 0,
             30, False),
            ("podwozie-srednie-przednie", "Medium Nose Gear", 1.25,
             0.28, 0.3, 0, 95, True),
            ("podwozie-srednie", "Medium Main Gear", 1.35, 0.42, 0, 0,
             210, False),
            ("podwozie-ciezkie-przednie", "Heavy Nose Gear", 2.1,
             0.45, 0.55, 0, 480, True),
            ("podwozie-ciezkie", "Heavy Main Gear", 2.2, 0.58, 0.9,
             1.35, 1700, False)):
        czesc(nazwa, name, "Leg",
              ("Steers with the rudder." if skret else
               "Brakes when you cut the throttle.")
              + " Toggle to retract.", mass=mass,
              openModel=f"{nazwa}-schowane", wheel=[0, h, r], steers=skret)(
                  lambda a=(h, r, rozstaw, wozek): podwozie(*a))
        OTWARTE[f"{nazwa}-schowane"] = (
            lambda h=h, r=r, rozstaw=rozstaw, wozek=wozek: pokrywa(
                h + 1.2 * r + wozek, rozstaw + 1.6 * r))


@czesc("kolo-stale", "Fixed Wheel", "Leg",
       "Does not retract and does not break.", mass=24, wheel=[0, 0.72, 0.22])
def kolo_stale():
    result = rura([(0, 0.1, 0), (0, 0, 0.7)], 0.045, STAL, "#D8DADC", 14)
    spat = kula(1, FARBA, "#E16F30", 28).skaluj(0.13, 0.42, 0.21).przesun(
        0, -0.06, 0.64)
    return result + spat + kolo(0.22, 0.13).przesun(0, 0, 0.72)


# ------------------------------------------------------ silniki odrzutowe

def wentylator(r, lopaty):
    """Łopatki i kołpak; patrzy w +Y."""
    blade = skrzynka((0.16 * r, 0.03 * r, 0.74 * r), STAL, "#4A4E54",
                     0.008 * r).obroc("z", 32).przesun(0, 0, 0.6 * r)
    spinner = tocz(ostrolukowy(0.27 * r, 0.5 * r, 0.3), FARBA, "#33373C", 32)
    disc = tocz([(r, -0.08 * r), (0, -0.08 * r)][::-1], STAL, "#0C0D0F", 48)
    disc.faces = disc.faces[:, ::-1]
    disc.normals = -disc.normals
    return blade.wokol(lopaty) + spinner + disc


def gondola(r, h, kolor, rdzen=0.55):
    """Silnik dwuprzepływowy w osłonie, środek w połowie długości."""
    cowl = tocz([(0.78 * r, 0.02 * h), (0.93 * r, 0.25 * h), (r, 0.6 * h),
                 (r, 0.85 * h), (0.95 * r, 0.96 * h), (0.88 * r, h),
                 (0.83 * r, 0.96 * h), (0.82 * r, 0.8 * h)], FARBA, kolor,
                80, panels=(1.2 * r, 0.3 * h))
    cowl += tocz([(0.951 * r, 0.96 * h), (0.885 * r, 1.002 * h),
                  (0.83 * r, 0.96 * h)], STAL, "#D5D7DA", 80)
    result = cowl + wentylator(0.82 * r, 22).przesun(0, 0.8 * h, 0)
    result += tocz([(0.77 * r, 0.1 * h), (0.78 * r, 0.02 * h)], STAL,
                   "#3A3C40", 64)
    # Gorący środek i stożek wylotu.
    result += tocz([(rdzen * r, -0.12 * h), (0.68 * r, 0.12 * h),
                    (0.77 * r, 0.1 * h)], DYSZA, "#6E6964", 56)
    result += tocz([(0, -0.2 * h), (0.2 * r, -0.12 * h), (0.34 * r, 0),
                    (0, 0.02 * h)], DYSZA, "#57524C", 40)
    result += tocz([(0.33 * r, -0.02 * h), (rdzen * r, -0.11 * h)][::-1],
                   DYSZA, "#17130F", 48)
    return result


def dodaj_gondole(nazwa, name, about, r, h, kolor, **dane):
    odstep = 0.35 * r
    czesc(nazwa, name, "Engine", about, exit=round(0.5 * r, 3), gimbal=0,
          flame="Hydrogen", nozzles=[[0, round(-0.6 * h, 2),
                                      round(r + odstep, 2)]], **dane)(
        lambda: gondola(r, h, kolor).przesun(0, -h / 2, r + odstep)
        + skrzynka((0.14 * r, 0.62 * h, 1.6 * odstep), FARBA, kolor, 0.03 * r
                   ).przesun(0, 0.02 * h, 0.8 * odstep))


def silniki():
    dodaj_gondole(
        "gondola-trzmiel", "Bumblebee Turbofan",
        "Quiet and thrifty, in a nacelle. For small jets.", 0.55, 2.3,
        BIEL, mass=590, thrust=34000, isp=5300, topMach=0.95)
    dodaj_gondole(
        "gondola-bak", "Bittern Turbofan",
        "A big airliner fan. Hangs under the wing.", 1.25, 4.4, GRANAT,
        mass=3900, thrust=215000, isp=6100, topMach=0.95)


def odrzutowy(r, h, wylot, kolor):
    """Silnik w kadłubie, z ruchomą dyszą z klapek."""
    result = tocz([(0.9 * r, 0.24 * h), (r, 0.3 * h), (r, h)], FARBA,
                  kolor, 88, panels=(0.7, 0.6))
    result += plyta(r, h, 0.1) + osprzet(r, 0.36 * h, h - 0.12,
                                         int(90 * r), kolor, 7)
    petals = 18
    leaf = wytlocz([(-0.17 * r, 0), (0.17 * r, 0), (0.14 * r, -0.26 * h),
                    (-0.14 * r, -0.26 * h)][::-1], 0.03 * r, DYSZA,
                   "#6B665F", 0.006 * r)
    slant = np.degrees(np.arctan2(0.92 * r - wylot, 0.26 * h))
    result += leaf.obroc("x", slant).przesun(0, 0.27 * h, 0.92 * r).wokol(
        petals)
    result += tocz([(wylot * 0.99, 0.01 * h), (0.86 * r, 0.27 * h),
                    (0.7 * r, 0.6 * h)][::-1], DYSZA, "#2A2521", 64)
    result += tocz([(0, 0.6 * h), (0.7 * r, 0.6 * h)], DYSZA, "#0F0D0B", 48)
    result += tocz([(0, 0.4 * h), (0.16 * r, 0.52 * h), (0.2 * r, 0.6 * h)],
                   DYSZA, "#3C3732", 32)
    return result + pierscien(r, h - 0.06, 0.06, 0.008)


for _nazwa, _name, _about, _r, _h, _wylot, _kolor, _dane in (
        ("silnik-osa", "Wasp Turbojet",
         "Small and simple, for a trainer.", 0.55, 2.0, 0.26, BIEL,
         dict(mass=240, thrust=16000, isp=3100, topMach=1.1,
              flame="Hydrogen", gimbal=0)),
        ("silnik-szerszen", "Hornet Afterburning Turbofan",
         "Afterburner and a vectoring nozzle. Good for Mach 2.5.", 0.85, 4.2,
         0.46,
         "#8E969C", dict(mass=1700, thrust=135000, isp=2300, topMach=2.6,
                         flame="Kerosene", gimbal=12)),
        ("silnik-harpia", "Harpy Afterburning Turbojet",
         "An afterburner the size of a bus, for the heavy and the fast.", 1.85,
         6.5,
         0.95, BIEL, dict(mass=7200, thrust=560000, isp=2500, topMach=3.0,
                          flame="Kerosene", gimbal=6))):
    czesc(_nazwa, _name, "Engine", _about, length=_h, radius=_r, exit=_wylot,
          **_dane)(lambda a=(_r, _h, _wylot, _kolor): odrzutowy(*a))


kadluby()
skrzydla()
stery()
podwozia()
silniki()

if __name__ == "__main__":
    main(sys.argv[1:])
