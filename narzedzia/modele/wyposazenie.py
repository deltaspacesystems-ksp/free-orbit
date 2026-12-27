"""Wyposażenie statków: kapsuły, sondy, prąd, anteny, silniczki, spadochrony,
nogi, kratownice, moduły stacji i przyrządy.

  python narzedzia/modele/wyposazenie.py       (albo nazwy wybranych)
"""
import sys

from bryla import *
from czesci import *
from detale import *

CZESCI.clear()
OTWARTE.clear()

BIEL, CIEMNY, SZARY = "#E6E5DF", "#26282B", "#9EA1A5"


def zaokr(value):
    """Trzy cyfry znaczące, jak w katalogu."""
    return float(f"{value:.3g}") if value < 100 else round(
        float(f"{value:.3g}"))


def krazek(r, h, material, color, panels=(0.6, 0)):
    """Płaski człon ze ściętymi brzegami, obręczami i żebrami na wierzchu.
    """
    top = plyta(r - 0.012, h, 0.4 * h, material, color) if h > 0.1 else tocz(
        [(r - 0.012, h), (0, h)], material, color, 88)
    return tocz([(0, 0), (r - 0.012, 0), (r, 0.012), (r, h - 0.012),
                 (r - 0.012, h)], material, color, 88, panels=panels
                ) + top + pierscien(
        r, 0, 0.04, 0.012, boki=88) + pierscien(r, h - 0.04, 0.04, 0.012,
                                                boki=88)


# --------------------------------------------------------------- kapsuły

def stozek_kapsuly(r, gora, h, dno, kolor, okna):
    """Tępa kapsuła: osłona cieplna, ściana i okna co tyle stopni."""
    result = tocz([(0, -0.12 * r), (0.5 * r, -0.09 * r), (0.85 * r, -0.03 * r
                                                          ), (r, 0.06 * r)],
                  ABLATOR, "#4A3A2C", 96)
    result += tocz([(r, 0.06 * r), (r, dno), (0.96 * r, dno + 0.05 * r),
                    (gora, h - 0.12 * h), (gora, h), (0, h)], FARBA, kolor,
                   96, panels=(0.9, 0.7))
    slope = np.degrees(np.arctan2(0.96 * r - gora, 0.88 * h - dno))
    def wall(mesh, share, turn):
        y = dno + (0.88 * h - dno) * share
        at = 0.96 * r + (gora - 0.96 * r) * share
        return mesh.obroc("x", -slope).przesun(0, y, at).obroc("y", turn)
    for turn in okna:
        result += wall(okno(0.17 * r + 0.08, 0.2 * r + 0.08), 0.5, turn)
    port = tocz([(0.07, -0.02), (0.07, 0.02), (0.05, 0.02), (0.02, -0.03),
                 (0, -0.03)], DYSZA, "#3B3631", 20).obroc("x", 90)
    for turn in (45, 135, 225, 315):
        result += wall(port.przesun(-0.09) + port.przesun(0.09), 0.12, turn)
        result += wall(porecze(0, -0.25, 0.5), 0.45, turn + 12)
    result += pierscien(gora, h - 0.07, 0.07, 0.02, STAL)
    return result + sruby(gora + 0.02, h - 0.035, 24, 0.012)


@czesc("kapsula-dudek", "Hoopoe Capsule", "Capsule",
       "For two, heat shield included.",
       length=2.5, radius=1.3, mass=2900, jet=200, monopropellant=70,
       charge=20000, power=-220, heatLimit=2400)
def kapsula_dudek():
    return stozek_kapsuly(1.3, 0.5, 2.5, 0.25, "#D9D8D3", (0, 60, -60, 180))


@czesc("kapsula-pelikan", "Pelican Capsule", "Capsule",
       "Seven seats in two rows. A bus to orbit.",
       length=4.6, radius=2.6, mass=9800, jet=890, jetIsp=290,
       monopropellant=350, charge=90000, power=-900, heatLimit=2500)
def kapsula_pelikan():
    return stozek_kapsuly(2.6, 1.0, 4.6, 0.5, BIEL,
                          (0, 36, -36, 72, -72, 180)) \
        + flaga(2.6, 0.16, 0.5).obroc("y", 150)


@czesc("fotel", "Open Command Seat", "Capsule",
       "A spacesuit, straps and courage. The lightest cabin there is.",
       length=0.9, radius=0.5, mass=130, charge=900, power=-10)
def fotel():
    result = walec(0.5, 0.06, ALUMINIUM, STALOWY, 0.015, 48)
    result += skrzynka((0.5, 0.08, 0.5), TKANINA, "#3B4650", 0.03).przesun(
        0, 0.35, -0.02)
    result += skrzynka((0.5, 0.75, 0.1), TKANINA, "#3B4650", 0.03).obroc(
        "x", 8).przesun(0, 0.72, 0.27)
    for x in (-0.3, 0.3):
        result += rura(gladka([(x, 0.04, -0.3), (x, 0.4, -0.36),
                               (x, 0.45, 0.2), (x, 1.12, 0.38)], 6), 0.022,
                       ALUMINIUM, STALOWY, 10)
        result += pret((x, 0.04, 0.25), (x, 0.45, 0.2), 0.035, ALUMINIUM,
                       STALOWY)
        result += skrzynka((0.06, 0.03, 0.34), GUMA, "#1B1C1E", 0.01
                           ).przesun(x, 0.58, 0.0)
    result += rura([(0.3, 0.6, -0.14), (0.3, 0.76, -0.17)], 0.018, GUMA,
                   "#1B1C1E", 10)
    return result + skrzynka((0.3, 0.2, 0.04), FARBA, CIEMNY, 0.012).obroc(
        "x", -20).przesun(0, 0.72, -0.36)


# ------------------------------------------------------------------ sondy

def komputery():
    for nazwa, name, r, h, mass in (
            ("komputer-11", "Flight Computer 1.1 m", 0.55, 0.22, 24),
            ("komputer-20", "Flight Computer 2 m", 1.0, 0.28, 60),
            ("komputer-37", "Flight Computer 3.7 m", 1.85, 0.4, 210),
            ("komputer-52", "Flight Computer 5.2 m", 2.6, 0.5, 380)):
        def model(r=r, h=h):
            result = krazek(r, h, FARBA, "#2E3238")
            box = skrzynka((0.34, 0.6 * h, 0.05), ALUMINIUM, SZARY, 0.012)
            box += skrzynka((0.04, 0.03, 0.012), LAMPA, "#58D26A", 0.002
                            ).przesun(0.11, 0.12 * h, 0.028)
            for x in np.linspace(-0.11, 0.05, 4):
                box += skrzynka((0.02, 0.4 * h, 0.012), FARBA, CIEMNY
                                ).przesun(x, 0, 0.028)
            return result + box.przesun(0, h / 2, r).wokol(int(8 * r))
        czesc(nazwa, name, "Probe",
              "Gyroscopes and an autopilot in a ring. Flies without a crew.",
              length=h, radius=r, mass=mass, charge=zaokr(mass * 90),
              power=-round(20 + 40 * r))(model)


@czesc("sonda-kostka", "CubeSat Core", "Probe",
       "Small enough to carry in a backpack.",
       length=0.3, radius=0.18, mass=9, charge=280, power=-4)
def sonda_kostka():
    result = skrzynka((0.24, 0.29, 0.24), OGNIWA, "#8E8A80", 0.004).przesun(
        0, 0.15, 0)
    for x in (-0.12, 0.12):
        for z in (-0.12, 0.12):
            result += skrzynka((0.018, 0.3, 0.018), ALUMINIUM, STALOWY, 0.003
                               ).przesun(x, 0.15, z)
    for x in (-0.12, 0.12):
        result += rura([(x, 0.3, 0), (x * 2.6, 0.42, 0)], 0.004, STAL,
                       STALOWY, 6)
    return result


# ------------------------------------------------------------------ prąd

def baterie():
    for nazwa, name, r, h, mass in (
            ("bateria-11", "Battery Ring 1.1 m", 0.55, 0.2, 55),
            ("bateria-37", "Battery Ring 3.7 m", 1.85, 0.4, 900),
            ("bateria-52", "Battery Ring 5.2 m", 2.6, 0.5, 2100)):
        def model(r=r, h=h):
            result = krazek(r - 0.03, h, FARBA, "#2C2F33")
            cell = skrzynka((0.38, 0.7 * h, 0.07), FARBA, "#3B3F45", 0.015)
            cell += skrzynka((0.24, 0.05, 0.012), FARBA, "#E5B92A", 0.003
                             ).przesun(0, 0.18 * h, 0.036)
            return result + cell.przesun(0, h / 2, r - 0.04).wokol(
                int(12 * r))
        czesc(nazwa, name, "Battery",
              "A thin section packed with lithium cells.",
              length=h, radius=r, mass=mass, charge=zaokr(mass * 790))(model)


@czesc("bateria-mala", "Pocket Battery", "Battery",
       "Four cells in a box.", mass=9, charge=5400)
def bateria_mala():
    return skrzynka((0.26, 0.2, 0.12), FARBA, "#33363B", 0.015).przesun(
        0, 0, 0.07) + skrzynka((0.16, 0.05, 0.01), FARBA, "#E5B92A", 0.003
                               ).przesun(0, 0.03, 0.132) + skrzynka(
        (0.3, 0.24, 0.015), ALUMINIUM, STALOWY, 0.004)


@czesc("generator-rtg-maly", "Small Radioisotope Generator", "Battery",
       "A little plutonium. Not much power, but for decades.",
       mass=24, power=110, charge=200, halfLife=87.7)
def generator_rtg_maly():
    body = walec(0.11, 0.5, FARBA, CIEMNY, 0.02, 32)
    fin = wytlocz([(0.1, 0.03), (0.25, 0.06), (0.25, 0.44), (0.1, 0.47)],
                  0.01, FARBA, "#303338", 0.002)
    body += sum(fin.obroc("y", 60 * i) for i in range(6))
    return body.przesun(0, -0.25, 0.3) + skrzynka(
        (0.16, 0.3, 0.1), ALUMINIUM, STALOWY, 0.02).przesun(0, 0, 0.05) \
        + pret((0, 0, 0.08), (0, 0, 0.24), 0.07, ALUMINIUM, STALOWY)


@czesc("reaktor", "Nightingale Reactor", "Battery",
       "Splits uranium and glows through its radiators. Power for years.",
       length=2.4, radius=1.0, mass=2900, power=40000, charge=20000,
       heatLimit=1900)
def reaktor():
    result = walec(0.34, 0.8, STAL, "#7C7A76", 0.05, 48)
    result += tocz([(0.4, 0.82), (0.72, 0.9), (0.72, 1.15), (0.4, 1.2),
                    (0, 1.2), (0, 0.8)], WEGIEL, "#2B2D30", 64)
    result += walec(1.0, 0.12, ALUMINIUM, STALOWY, 0.03, 72).przesun(
        0, 2.28, 0)
    for turn in range(0, 360, 45):
        fin = wytlocz([(0.44, 1.2), (0.98, 1.3), (0.98, 2.28), (0.44, 2.28)],
                      0.035, WEGIEL, "#33302D", 0.008)
        result += fin.obroc("y", turn)
        result += rura([(0.3 * np.sin(np.radians(turn + 22)), 0.7,
                         0.3 * np.cos(np.radians(turn + 22))),
                        (0.5 * np.sin(np.radians(turn + 22)), 2.3,
                         0.5 * np.cos(np.radians(turn + 22)))], 0.03, STAL,
                       MIEDZ, 10)
    return result


@czesc("ogniwo-paliwowe-duze", "Fuel Cell Section 2 m", "Battery",
       "Three shuttle-class cells. Power, heat and water.",
       length=0.8, radius=1.0, mass=360, power=21000, charge=7200,
       fuelRate=0.36)
def ogniwo_paliwowe_duze():
    result = krazek(1.0, 0.08, ALUMINIUM, STALOWY) + krazek(
        1.0, 0.08, ALUMINIUM, STALOWY).przesun(0, 0.72, 0)
    for turn in (0, 120, 240):
        cell = skrzynka((0.5, 0.56, 0.62), FARBA, BIEL, 0.03)
        for y in np.linspace(-0.2, 0.2, 6):
            cell += skrzynka((0.52, 0.03, 0.64), STAL, STALOWY, 0.006
                             ).przesun(0, y, 0)
        result += cell.przesun(0, 0.4, 0.55).obroc("y", turn)
        result += kula(0.24, ZLOTA_FOLIA, ZLOTY, 28).przesun(
            0, 0.4, 0.66).obroc("y", turn + 60)
        result += pret((0, 0.06, 0.93), (0, 0.74, 0.93), 0.05, ALUMINIUM,
                       STALOWY).obroc("y", turn + 30)
    return result


@czesc("panel-okragly", "Peacock Solar Array", "Solar",
       "Opens into a circle like a fan.", mass=48, power=3300,
       openModel="panel-okragly-otwarty")
def panel_okragly():
    result = skrzynka((0.26, 0.3, 0.12), ALUMINIUM, STALOWY, 0.02).przesun(
        0, 0, 0.05)
    for i in range(10):
        result += skrzynka((0.36, 1.5, 0.016), OGNIWA, "#8E8A80", 0.004
                           ).przesun(0, 0.7, 0.12 + 0.022 * i)
    return result + skrzynka((0.4, 0.06, 0.28), STAL, STALOWY, 0.01).przesun(
        0, 1.4, 0.2)


def panel_okragly_otwarty():
    r = 1.5
    result = skrzynka((0.26, 0.3, 0.12), ALUMINIUM, STALOWY, 0.02).przesun(
        0, 0, 0.05)
    result += rura([(0, 0, 0.08), (0, 0, 0.5)], 0.035, ALUMINIUM, STALOWY)
    disc = 0
    for i in range(10):
        a, b = np.radians((36 * i, 36 * i + 35))
        leaf = wytlocz(
            [(0.12 * np.cos(a), 0.12 * np.sin(a)),
             (r * np.cos(a), r * np.sin(a)), (r * np.cos(b), r * np.sin(b)),
             (0.12 * np.cos(b), 0.12 * np.sin(b))], 0.02, OGNIWA, "#8E8A80")
        leaf += pret((0.1 * np.cos(a), 0.1 * np.sin(a), -0.02),
                     (r * np.cos(a), r * np.sin(a), -0.02), 0.022, ALUMINIUM,
                     STALOWY)
        disc += leaf
    disc += walec(0.14, 0.08, ALUMINIUM, STALOWY, 0.01, 32).obroc("x", 90
                                                                  ).przesun(
        0, 0, -0.05)
    return result + disc.obroc("x", 90).przesun(0, 0, 0.5 + r)


OTWARTE["panel-okragly-otwarty"] = panel_okragly_otwarty


@czesc("panel-kadlubowy-duzy", "Large Body-Mounted Solar Panel", "Solar",
       "Bolts flat onto wide hulls.", mass=42, power=950)
def panel_kadlubowy_duzy():
    result = 0
    for y in (-0.8, 0.8):
        result += panel(1.2, 1.5).przesun(0, y, 0.09)
    return result + skrzynka((0.7, 2.8, 0.08), ALUMINIUM, STALOWY, 0.02
                             ).przesun(0, 0, 0.03)


@czesc("panel-skrzydlo", "Seagull Solar Array", "Solar",
       "Three rigid panels on one arm, for probes.", mass=24,
       power=1050, openModel="panel-skrzydlo-otwarte")
def panel_skrzydlo():
    result = skrzynka((0.2, 0.22, 0.08), ALUMINIUM, STALOWY, 0.015)
    for i in range(3):
        result += panel(0.95, 1.05).przesun(0, 0, 0.09 + 0.045 * i)
    return result


def panel_skrzydlo_otwarte():
    result = skrzynka((0.2, 0.22, 0.08), ALUMINIUM, STALOWY, 0.015)
    result += rura([(0, 0, 0.04), (0, 0, 0.45)], 0.03, ALUMINIUM, STALOWY)
    leaf = panel(0.95, 1.05).obroc("x", 90)
    return result + leaf.przesun(0, 0, 0.98).szereg(3, z=1.1)


OTWARTE["panel-skrzydlo-otwarte"] = panel_skrzydlo_otwarte


# --------------------------------------------------------------- łączność

@czesc("antena-duza", "Long Ear Antenna", "Antenna",
       "A three-metre dish. You can hear it from Neptune.", length=1.6,
       radius=1.0, mass=165, power=-320)
def antena_duza():
    dish = talerz(1.55, 0.5, FARBA, "#EFEEE9", 16)
    for a in (0, 90, 180, 270):
        dish += rura([(0, 0.36, 1.3), (0, 1.3, 0.12)], 0.016, WEGIEL, GRAFIT,
                     8).obroc("y", a)
    dish += tocz([(0.1, 1.24), (0.22, 1.3), (0.22, 1.34), (0, 1.4)], FARBA,
                 "#D5D3CB", 32)
    dish += tocz([(0.12, 0.0), (0.09, 0.3), (0.12, 0.36), (0, 0.36)],
                 ZLOTA_FOLIA, ZLOTY, 28)
    result = krazek(1.0, 0.12, ALUMINIUM, STALOWY)
    for a in range(0, 360, 60):
        result += rura([(0, 0.1, 0.85), (0.3, 0.34, 0.5)], 0.03, ALUMINIUM,
                       STALOWY).obroc("y", a)
    return result + dish.przesun(0, 0.3, 0)


@czesc("antena-plaska", "Phased Array Antenna", "Antenna",
       "Many small antennas in one plate. Aims without moving.",
       mass=28, power=-140)
def antena_plaska():
    result = skrzynka((0.9, 0.9, 0.06), FARBA, BIEL, 0.015).przesun(0, 0, 0.1)
    tile = skrzynka((0.1, 0.1, 0.012), ALUMINIUM, "#C9A75F", 0.003)
    for x in np.linspace(-0.36, 0.36, 7):
        for y in np.linspace(-0.36, 0.36, 7):
            result += tile.przesun(x, y, 0.134)
    return result + skrzynka((0.4, 0.4, 0.08), ALUMINIUM, STALOWY, 0.015
                             ).przesun(0, 0, 0.04)


@czesc("antena-srubowa", "Helical Antenna", "Antenna",
       "A coil that focuses radio waves one way.", mass=11, power=-35)
def antena_srubowa():
    t = np.linspace(0, 14 * np.pi, 150)
    coil = rura([(np.cos(a) * 0.11, np.sin(a) * 0.11, 0.12 + a * 0.026)
                 for a in t], 0.008, STAL, MIEDZ, 6)
    mesh = walec(0.24, 0.02, SIATKA, SZARY, 0.004, 40).obroc("x", 90)
    return coil + mesh.przesun(0, 0, 0.08) + rura(
        [(0, 0, 0), (0, 0, 1.3)], 0.014, WEGIEL, GRAFIT, 8) + skrzynka(
        (0.16, 0.16, 0.08), ALUMINIUM, STALOWY, 0.015).przesun(0, 0, 0.03)


# ------------------------------------------------------ obracanie statku

def silniczki_boczne():
    for nazwa, name, skala, mass, jet, zapas, about in (
            ("silniczki-male", "Small RCS Block", 0.06, 6, 22, 3,
             "For probes and satellites."),
            ("silniczki-duze", "Large RCS Block", 0.24, 190, 3100,
             110, "Turns even a heavy rocket.")):
        czesc(nazwa, name, "Thruster", about, mass=mass, jet=jet,
              monopropellant=zapas, jetIsp=280 if jet > 1000 else 220)(
                  lambda s=skala: rcs(s) + skrzynka(
                      (2.6 * s, 2.6 * s, 0.25 * s), ALUMINIUM, STALOWY,
                      0.06 * s))


def kola_zamachowe():
    for nazwa, name, r, h, mass, torque, momentum in (
            ("kola-reakcyjne-20", "Reaction Wheels 2 m", 1.0, 0.45, 310, 190,
             900),
            ("zyroskopy-37", "Control Gyroscopes 3.7 m", 1.85, 0.9, 1250, 1040,
             19000)
            ):
        def model(r=r, h=h):
            result = krazek(r, 0.07, ALUMINIUM, STALOWY) + krazek(
                r, 0.07, ALUMINIUM, STALOWY).przesun(0, h - 0.07, 0)
            size = 0.36 * h
            wheel = walec(size, 0.4 * size, STAL, "#A2A5A8", 0.05 * size, 40)
            wheel = wheel.przesun(0, -0.2 * size, 0) + kula(
                0.35 * size, ZLOTA_FOLIA, ZLOTY, 24)
            for i in range(4):
                one = wheel.obroc("z", (0, 90, 45, -45)[i])
                result += one.przesun(0, h / 2, 0.62 * r).obroc("y", 90 * i)
            return result + pret((0, 0.05, 0.92 * r), (0, h - 0.05, 0.92 * r),
                                 0.05, ALUMINIUM, STALOWY).wokol(8, 22.5)
        czesc(nazwa, name, "Thruster",
              "Turn the ship on electricity alone, slowly, until they "
              "saturate.",
              length=h, radius=r, mass=mass, power=-round(torque ** 0.8 * 3),
              wheelTorque=torque, wheelMomentum=momentum)(model)


# ----------------------------------------------- spadochrony i osłony

def pojemnik(r, h, kolor):
    result = tocz([(0, 0), (r, 0), (r, 0.6 * h), (0.84 * r, 0.87 * h),
                   (0.4 * r, h), (0, h)], FARBA, kolor, 56,
                  panels=(0.52, 0.2))
    clip = skrzynka((0.06, 0.2 * h, 0.03), STAL, STALOWY, 0.006)
    return result + pierscien(r, 0.0, 0.05, 0.015) + clip.przesun(
        0, 0.27 * h, r + 0.005).wokol(6)


def spadochrony():
    for nazwa, name, r, h, mass, opor, czasze, kolor, about in (
            ("spadochron-maly", "Small Parachute", 0.3, 0.4, 38, 95, 1,
             "#E0762B", "One canopy for a probe or a small capsule."),
            ("spadochron-hamujacy", "Drogue Parachute", 0.35, 0.45, 60,
             22, 1, "#B3202A", "Small and strong. Slows you down before the "
                               "main chute."),
            ("spadochron-duzy", "Large Parachute", 0.9, 0.9, 820, 5200, 4,
             "#E6E5DF", "Four huge canopies for heavy capsules and boosters.")):
        # Tkaninę rysuje gra, więc po otwarciu pojemnik jest ten sam.
        czesc(nazwa, name, "Parachute", about, length=h, radius=r, mass=mass,
              openDrag=opor, canopies=czasze)(
                  lambda a=(r, h, kolor): pojemnik(*a))


def oslony_cieplne():
    for nazwa, jak, r, h, mass in (
            ("oslona-cieplna-11", "1.1 m", 0.6, 0.14, 48),
            ("oslona-cieplna-20", "2 m", 1.05, 0.2, 190),
            ("oslona-cieplna-52", "5.2 m", 2.7, 0.5, 2300),
            ("oslona-cieplna-70", "7 m", 3.6, 0.65, 4300)):
        def model(r=r, h=h):
            t = np.linspace(0, 1, 12)
            profil = [(0.97 * r * x, 0.8 * h * x ** 2.2) for x in t]
            result = tocz(profil + [(r, 0.9 * h), (0.98 * r, h), (0, h)],
                          ABLATOR, "#6B4A31", 104, panels=(0.3, 0.3))
            return result + pierscien(0.96 * r, h - 0.05, 0.05, 0.04 * r,
                                      ALUMINIUM, "#7C7F82", 96)
        czesc(nazwa, f"Heat Shield {jak}", "Shield",
              "Resin in honeycomb. It chars and carries the heat away.",
              length=h, radius=r, mass=mass, heatLimit=3000)(model)


# -------------------------------------------------------------------- nogi

@czesc("noga-mala", "Probe Leg", "Leg",
       "Springy, and as light as a bicycle.", mass=16)
def noga_mala():
    foot = np.array((0, -0.85, 0.8))
    result = rura([(0, 0, 0.05), foot], 0.028, ALUMINIUM, STALOWY, 12)
    for x in (-0.24, 0.24):
        result += rura([(x, -0.42, 0.0), foot * 0.65 + (0, 0, 0.02)], 0.016,
                       ALUMINIUM, STALOWY, 10)
    pad = walec(0.13, 0.05, ALUMINIUM, "#B4B6B8", 0.015, 28)
    return result + pad.przesun(*(foot - (0, 0.05, 0))) + skrzynka(
        (0.16, 0.14, 0.07), ALUMINIUM, STALOWY, 0.015)


@czesc("noga-ciezka", "Heavy Lander Leg", "Leg",
       "For a lander the size of a house.", mass=640)
def noga_ciezka():
    foot = np.array((0, -3.4, 2.9))
    result = rura([(0, 0.2, 0.15), foot * 0.6 + (0, 0.1, 0.1)], 0.2, FARBA,
                  "#D9D8D2", 20)
    result += rura([foot * 0.55 + (0, 0.1, 0.1), foot], 0.13, STAL, "#E1E3E5",
                   18)
    for x in (-0.9, 0.9):
        result += silownik((x, -1.7, 0.0), foot * 0.72 + (0, 0, 0.05), 0.09)
        result += skrzynka((0.3, 0.3, 0.16), ALUMINIUM, STALOWY, 0.03
                           ).przesun(x, -1.7, 0.04)
    pad = tocz([(0, -0.16), (0.5, -0.12), (0.68, 0.03), (0.7, 0.12),
                (0.3, 0.14), (0.2, 0.3), (0, 0.32)], ALUMINIUM, "#8F9296", 48)
    return result + pad.przesun(*foot) + skrzynka(
        (0.7, 0.6, 0.3), ALUMINIUM, STALOWY, 0.05).przesun(0, 0.1, 0.1)


# ------------------------------------------------------------ konstrukcje

def kratka(r, h, pola, grubosc, boki=4):
    """Kratownica z rur: pionowe pasy, poprzeczki i skosy."""
    turns = np.radians(45 + 360 * np.arange(boki) / boki)
    at = lambda i, y: (np.sin(turns[i % boki]) * r, y,
                       np.cos(turns[i % boki]) * r)
    step = h / pola
    result = 0
    for i in range(boki):
        result += rura([at(i, 0), at(i, h)], grubosc, ALUMINIUM, "#C4C6C8",
                       12)
        for k in range(pola + 1):
            result += rura([at(i, step * k), at(i + 1, step * k)],
                           0.55 * grubosc, ALUMINIUM, "#B2B4B6", 8)
            result += kula(1.4 * grubosc, STAL, "#8D8F92", 12).przesun(
                *at(i, step * k))
        for k in range(pola):
            a, b = (i, i + 1) if k % 2 else (i + 1, i)
            result += rura([at(a, step * k), at(b, step * (k + 1))],
                           0.55 * grubosc, ALUMINIUM, "#B2B4B6", 8)
    return result


def kratownice():
    for nazwa, name, r, h, pola, grubosc, boki, mass in (
            ("kratownica-mala", "Small Truss", 0.35, 1.2, 3, 0.022, 3,
             22),
            ("kratownica-dluga", "Long Truss", 0.6, 9.0, 12, 0.04, 4,
             540),
            ("kratownica-20", "Truss 2 m", 1.0, 3.0, 2, 0.055, 6, 330),
            ("kratownica-37", "Truss 3.7 m", 1.85, 4.0, 2, 0.09, 8,
             980)):
        czesc(nazwa, name, "Structure",
              "Aluminium tubes. Keeps things apart and weighs almost nothing.",
              length=h, radius=r, mass=mass)(
                  lambda a=(r, h, pola, grubosc, boki): kratka(*a))


@czesc("wysiegnik", "Side Boom", "Structure",
       "An arm that keeps an engine or a sensor away from the hull.", mass=85)
def wysiegnik():
    return kratka(0.18, 2.0, 5, 0.02).obroc("x", 90) + skrzynka(
        (0.36, 0.36, 0.05), ALUMINIUM, STALOWY, 0.015).przesun(0, 0, 0.02) \
        + skrzynka((0.36, 0.36, 0.05), ALUMINIUM, STALOWY, 0.015).przesun(
            0, 0, 2.0)


@czesc("pylon", "Wing Pylon", "Structure",
       "Holds an engine, a tank or cargo under a wing.", mass=70)
def pylon():
    return wytlocz([(-0.55, 0), (0.35, 0), (0.2, 0.42), (-0.62, 0.42)], 0.1,
                   FARBA, "#C9CBCB", 0.03).przeksztalc(
        [[0, 0, 1], [1, 0, 0], [0, 1, 0]]) + skrzynka(
        (0.16, 0.7, 0.05), ALUMINIUM, STALOWY, 0.012).przesun(0, -0.2, 0.42)


@czesc("balast", "Ballast", "Structure",
       "A tonne of tungsten. Moves the centre of mass where you want it.",
       length=0.2, radius=0.55, mass=1000)
def balast():
    return krazek(0.55, 0.2, STAL, "#6E7074") + obwod(
        0.55, 0.07, 0.06, FARBA, "#D7B023")


@czesc("drabinka", "Ladder", "Structure",
       "Rungs with grip tape.", mass=8)
def drabinka():
    result = 0
    for x in (-0.18, 0.18):
        result += rura([(x, -1.0, 0.1), (x, 1.0, 0.1)], 0.014, ALUMINIUM,
                       "#C7A03A", 10)
        for y in (-0.9, 0.9):
            result += rura([(x, y, 0.0), (x, y, 0.1)], 0.014, ALUMINIUM,
                           STALOWY, 8)
    rung = rura([(-0.18, 0, 0.1), (0.18, 0, 0.1)], 0.012, GUMA, "#3A3C3F", 8)
    return result + rung.przesun(0, -0.9).szereg(7, y=0.3)


@czesc("lampa-stroboskop", "Position Light", "Structure",
       "So that others can see you.", mass=1, power=-12)
def lampa_stroboskop():
    return walec(0.06, 0.03, ALUMINIUM, STALOWY, 0.006, 24).obroc(
        "x", 90) + kula(0.045, LAMPA, "#FFF6E4", 20).skaluj(1, 1, 0.8
                                                            ).przesun(
        0, 0, 0.03)


# ---------------------------------------------------------- moduły stacji

def modul(r, h, kolor=BIEL, koniec=0.85):
    """Ciśnieniowy walec ze stożkowymi końcami."""
    a = 0.45 * (r - koniec) + 0.18
    return tocz([(0, 0), (koniec, 0), (koniec, 0.16), (r - 0.06, a + 0.16),
                 (r, a + 0.3), (r, h - a - 0.3), (r - 0.06, h - a - 0.16),
                 (koniec, h - 0.16), (koniec, h), (0, h)], FARBA, kolor, 96,
                panels=(1.1, 0.7))


@czesc("laboratorium", "Laboratory", "Structure",
       "Research racks from floor to ceiling.",
       length=8.4, radius=2.1, mass=14500, charge=30000, power=-2400)
def laboratorium():
    r, h = 2.1, 8.4
    result = modul(r, h, "#D9DADB")
    for y in np.linspace(1.4, 7.0, 6):
        result += pierscien(r, y, 0.09, 0.03, ALUMINIUM, "#C7C9CB", 96)
    result += okno(0.6, 0.6).przesun(0, 4.2, r + 0.01)
    # Zewnętrzna platforma na doświadczenia.
    result += skrzynka((1.6, 1.8, 0.12), ALUMINIUM, STALOWY, 0.03).przesun(
        0, 5.0, r + 0.5).obroc("y", 180)
    for x, y, kolor in ((-0.4, 4.6, ZLOTY), (0.4, 5.3, SREBRNY),
                        (-0.35, 5.5, "#EFEDE4")):
        result += skrzynka((0.5, 0.5, 0.4), ZLOTA_FOLIA if kolor == ZLOTY
                           else FARBA, kolor, 0.03).przesun(
            x, y, r + 0.74).obroc("y", 180)
    for y in (4.3, 5.7):
        result += pret((0, y, r), (0, y, r + 0.5), 0.1, ALUMINIUM, STALOWY
                       ).obroc("y", 180)
    for turn in range(30, 360, 60):
        result += porecze(r, 2.2, 0.7).obroc("y", turn) + porecze(
            r, 5.8, 0.7).obroc("y", turn)
    return result


@czesc("kopula", "Cupola", "Structure",
       "Seven windows and a whole planet below.",
       length=1.5, radius=1.45, mass=1900, power=-60)
def kopula():
    r = 1.45
    result = tocz([(0, 0), (r, 0), (r, 0.45), (1.38, 0.55), (0.62, 1.38),
                   (0.62, 1.5), (0, 1.5)], FARBA, "#D9DADB", 6, 10)
    slope = np.degrees(np.arctan2(1.38 - 0.62, 1.38 - 0.55))
    wide = wytlocz([(-0.56, -0.44), (0.56, -0.44), (0.3, 0.42),
                    (-0.3, 0.42)], 0.05, SZKLO, "#0A0D12", 0.01)
    side = (1.38 + 0.62) / 2 * np.cos(np.radians(30))
    result += wide.obroc("x", -slope * np.cos(np.radians(30))).przesun(
        0, 0.965, side + 0.01).wokol(6, 30)
    result += walec(0.46, 0.05, SZKLO, "#0A0D12", 0.01, 48).przesun(
        0, 1.48, 0)
    return result + pierscien(1.27, 0.0, 0.1, 0.2, ALUMINIUM, STALOWY, 72)


@czesc("sluza", "Airlock", "Structure",
       "This way to the spacewalk.",
       length=3.6, radius=1.2, mass=3600, charge=9000, power=-150)
def sluza():
    r, h = 1.2, 3.6
    result = modul(r, h, BIEL, 0.75)
    hatch = tocz([(0.62, 0), (0.62, 0.16), (0.54, 0.2), (0.5, 0.12),
                  (0, 0.12)], ALUMINIUM, "#B7B9BB", 48)
    hatch += pret((-0.3, 0.16, 0), (0.3, 0.16, 0), 0.05, STAL, "#C7A03A")
    result += hatch.obroc("x", 90).przesun(0, 1.8, r - 0.03)
    tank = tocz(luk((0, 0.25), 0.25, -90, 0, 6) + luk((0, 1.1), 0.25, 0, 90,
                6), SREBRNA_FOLIA, SREBRNY, 28)
    for turn in (90, 145, 215, 270):
        result += tank.przesun(0, 1.1, r + 0.18).obroc("y", turn)
    for turn in (40, -40):
        result += porecze(r, 1.3, 1.0).obroc("y", turn)
    return result


@czesc("habitat", "Inflatable Habitat", "Structure",
       "Kevlar and foam. Three floors from a single launch.",
       length=9.0, radius=3.3, mass=13200, charge=40000, power=-900)
def habitat():
    r, h = 3.3, 9.0
    t = np.linspace(-1, 1, 40)
    bulge = 1.05 + (r - 1.05) * (1 - np.abs(t) ** 5) ** 0.5
    ripple = 0.045 * np.abs(np.sin(t * 9 * np.pi / 2 * 2))
    profil = list(zip(bulge - 0.05 + ripple, 0.7 + (h - 1.4) * (t + 1) / 2))
    result = tocz([(0, 0), (1.05, 0), (1.05, 0.7)] + profil
                  + [(1.05, h - 0.7), (1.05, h), (0, h)], TKANINA, "#E9E7DE",
                  96, panels=(1.7, 0.7))
    strap = rura([(0, y, x + 0.02) for x, y in profil[1:-1:3]], 0.03, TKANINA,
                 "#C9C6BA", 6)
    result += strap.wokol(12)
    for y in (0.05, h - 0.2):
        result += pierscien(1.05, y, 0.15, 0.06, ALUMINIUM, STALOWY, 72)
    return result


@czesc("szklarnia-orbitalna", "Greenhouse", "Structure",
       "Lettuce, oxygen and something green to look at.",
       length=4.2, radius=1.85, mass=5200, charge=9000, power=-1600)
def szklarnia_orbitalna():
    r, h = 1.85, 4.2
    result = tocz([(0, 0), (r, 0), (r, 0.5), (r - 0.1, 0.56), (0, 0.56)],
                  FARBA, BIEL, 80, panels=(1.0, 0.5))
    result += tocz([(0, h - 0.56), (r - 0.1, h - 0.56), (r, h - 0.5), (r, h),
                    (0, h)], FARBA, BIEL, 80, panels=(1.0, 0.5))
    result += tocz([(r - 0.12, 0.5), (r - 0.12, h - 0.5)], SZKLO, "#16301A",
                   64)
    # Zieleń widać tuż za szybą.
    leaf = kula(0.16, TRAWA, "#3F7A32", 10)
    random = np.random.default_rng(3)
    for i in range(48):
        turn, y = random.uniform(0, 360), 0.8 + 0.52 * (i % 6)
        result += leaf.skaluj(1, random.uniform(0.6, 1.2), 0.4).przesun(
            0, y, r - 0.13).obroc("y", turn)
    for turn in range(0, 360, 30):
        result += skrzynka((0.09, h - 1.0, 0.12), ALUMINIUM, STALOWY, 0.02
                           ).przesun(0, h / 2, r - 0.08).obroc("y", turn)
    return result


# --------------------------------------------------------------- przyrządy

@czesc("termometr", "Thermometer", "Science",
       "A platinum wire in a tube.", mass=2, power=-1)
def termometr():
    return skrzynka((0.1, 0.14, 0.05), FARBA, BIEL, 0.012).przesun(
        0, 0, 0.025) + rura([(0, 0, 0.05), (0, 0.05, 0.12), (0, 0.32, 0.14)],
                            0.012, STAL, STALOWY, 10) + kula(
        0.02, STAL, MIEDZ, 12).przesun(0, 0.33, 0.14)


@czesc("sejsmometr", "Seismometer", "Science",
       "Feels footsteps a kilometre away and quakes from the far side.",
       mass=18, power=-6)
def sejsmometr():
    dome = tocz([(0.3, 0), (0.3, 0.05), (0.24, 0.16), (0.1, 0.24), (0, 0.25)
                 ], ZLOTA_FOLIA, ZLOTY, 40).obroc("x", 90)
    result = dome.przesun(0, 0, 0.06) + skrzynka(
        (0.62, 0.62, 0.05), ALUMINIUM, STALOWY, 0.015).przesun(0, 0, 0.03)
    for a in (45, 135, 225, 315):
        result += walec(0.05, 0.06, STAL, STALOWY, 0.01, 16).obroc(
            "x", 90).przesun(0, 0.36, 0.0).obroc("z", a)
    return result


@czesc("kamera", "Mapping Camera", "Science",
       "A lens that can spot a car from orbit.", mass=65, power=-60)
def kamera():
    tube = tocz([(0.2, 0), (0.2, 0.6), (0.24, 0.72), (0.22, 0.72),
                 (0.17, 0.6), (0.17, 0.15), (0, 0.13)], SREBRNA_FOLIA,
                SREBRNY, 40)
    tube += tocz([(0.17, 0.4), (0, 0.44)], SZKLO, "#22262C", 36)
    return tube.obroc("x", 180).przesun(0, 0.3, 0.32) + skrzynka(
        (0.44, 0.4, 0.32), FARBA, "#2B2D31", 0.03).przesun(0, 0.45, 0.2) \
        + skrzynka((0.3, 0.7, 0.05), ALUMINIUM, STALOWY, 0.012).przesun(
            0, 0.25, 0.02)


@czesc("radar", "Mapping Radar", "Science",
       "Sees the ground through clouds and at night.", mass=140, power=-1200)
def radar():
    result = skrzynka((0.7, 3.6, 0.1), FARBA, BIEL, 0.02).przesun(0, 0, 0.22)
    slot = skrzynka((0.6, 0.08, 0.02), ALUMINIUM, "#C9A75F", 0.004)
    result += slot.przesun(0, -1.62, 0.28).szereg(25, y=0.135)
    for y in (-1.1, 1.1):
        result += skrzynka((0.3, 0.3, 0.2), ALUMINIUM, STALOWY, 0.02
                           ).przesun(0, y, 0.09)
    return result


komputery()
baterie()
silniczki_boczne()
kola_zamachowe()
spadochrony()
oslony_cieplne()
kratownice()

if __name__ == "__main__":
    main(sys.argv[1:])
