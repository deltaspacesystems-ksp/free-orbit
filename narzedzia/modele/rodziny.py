"""Rodziny części rakiet: ten sam pomysł w kilku średnicach.

  python narzedzia/modele/rodziny.py           (albo nazwy wybranych)

Masy zbiorników, silników i osłon wychodzą z objętości i pól, tak jak
u prawdziwych: tona paliwa i tlenu zajmuje tyle samo w każdej średnicy.
"""
import sys

from bryla import *
from czesci import *
from detale import *

CZESCI.clear()
OTWARTE.clear()

# Promień kadłuba i to, jak się o nim mówi.
SREDNICE = {"11": (0.55, "1.1 m"), "20": (1.0, "2 m"), "37": (1.85, "3.7 m"),
            "52": (2.6, "5.2 m"), "70": (3.5, "7 m")}

# Gęstość pary paliwa i tlenu, z miejscem na dna i gaz, kg/m³.
NAFTA, WODOR, METAN = 960, 330, 760

CIEMNY, JASNY = "#202225", "#E6E5DF"


def zaokr(value):
    """Trzy cyfry znaczące, jak w katalogu."""
    return float(f"{value:.3g}") if value < 100 else round(
        float(f"{value:.3g}"))


def objetosc(r, h):
    return np.pi * r * r * h


def kolnierz(r, y, w=0.09):
    """Pierścień ze śrubami na styku części."""
    return pierscien(r, y, w, 0.015, ALUMINIUM, "#8F9194", 96) + sruby(
        r + 0.012, y + w / 2, int(24 * r + 12), 0.006 + 0.003 * r)


# --------------------------------------------------------------- zbiorniki

def dodaj_zbiornik(nazwa, name, about, r, h, gestosc, sucha, model):
    fuel = zaokr(objetosc(r, h) * gestosc)
    czesc(nazwa, name, "Tank", about, length=h, radius=r,
          mass=zaokr(fuel * sucha + 30 * r * r), fuel=fuel)(model)


def zbiornik_nafty(r, h, pasek):
    pas = max(0.05 * h, 0.08) if h < 6 else 0.4
    result = zbiornik(r, h, "#E4E3DC", spoiny=min(1 + r / 2, h / 2),
                      pasy=[(h - pas - 0.12, pas, pasek)])
    if h > 2.2 * r:
        result += szachownica(r, 0.12 * h, 0.7 * r, 2)
    if h > 3 * r:
        result += flaga(r, 0.68 * h, 0.9 * r)
    for turn in (90, 270) if h > 2 else ():
        valve = walec(0.05 + 0.04 * r, 0.05, STAL, STALOWY, 0.01, 20)
        result += valve.obroc("x", 90).przesun(0, 0.2 * h, r - 0.01).obroc(
            "y", turn)
    return result


def zbiornik_wodoru(r, h):
    """Wodór jest lekki, wielki i zimny, więc pod pianką."""
    result = tocz([(0, 0), (r - 0.04, 0), (r, 0.04), (r, h - 0.04),
                   (r - 0.04, h)], PIANKA, "#C4702F", 112)
    result += dno(r - 0.02, h, PIANKA, "#B86A30")
    for y in np.arange(1.4 * r, h - 0.5 * r, 1.1 * r):
        result += pierscien(r, y, 0.07, 0.015, PIANKA, "#B3602A", 112)
    result += tocz([(r + 0.01, 0.62 * h), (r + 0.03, 0.62 * h + 0.04),
                    (r + 0.03, 0.68 * h), (r + 0.01, 0.68 * h + 0.04)],
                   FARBA, JASNY, 112)
    result += kolnierz(r, 0.0) + kolnierz(r, h - 0.09)
    result += drabina_przewodow(r, 0.2, h - 0.2, 0.14 * r + 0.06,
                                0.05 * r + 0.03).obroc("y", 180)
    k = 0.06 * r
    return result + przewod(
        [(0, 0.64 * h, r + 0.02), (0, 0.6 * h, r + 1.8 * k),
         (0, 0.3 * h, r + 1.8 * k), (0, 0.08 * h, r + 1.8 * k),
         (0, 0.03 * h, r + 0.02)], k, FARBA, "#D9D7CF").obroc("y", 90)


def zbiornik_stalowy(r, h):
    """Nierdzewna stal bez farby, z żebrami u dołu."""
    result = tocz([(0, 0), (r, 0), (r, h)], STAL, "#C6C8CA", 112,
                  panels=(2 * np.pi * r / 6, 1.8))
    result += dno(r, h, STAL, "#B9BBBE") + osprzet(
        r, 1.7, 0.45 * h, int(10 * h), "#A9ACB0", 6, (180,))
    for y in np.arange(1.8, h - 0.4, 1.8):
        result += pierscien(r, y, 0.03, 0.006, STAL, "#A9ABAE", 112)
    result += skrzynka((0.05, 1.5, 0.05), STAL, "#B7B9BB", 0.01).przesun(
        0, 0.85, r).wokol(30)
    result += drabina_przewodow(r, 0.3, h - 0.3, 0.3, 0.1, "#B9BBBD").obroc(
        "y", 180)
    return result + kolnierz(r, 0.0) + kolnierz(r, h - 0.09)


def zbiornik_hydrazyny(r, h):
    result = tocz([(0, 0), (r, 0), (r, h), (0, h)], ALUMINIUM, "#8E9194", 80,
                  panels=(0.6, h))
    tank = kula(h * 0.4, SREBRNA_FOLIA, SREBRNY, 24).skaluj(1, 1, 0.5)
    result += tank.przesun(0, h / 2, r).wokol(int(2 * np.pi * r / h))
    return result + kolnierz(r, 0, 0.06) + kolnierz(r, h - 0.06, 0.06)


def zbiorniki():
    slowa = {"plaski": ", flat", "maly": ", small", "krotki": ", short",
             "sredni": ", medium", "dlugi": ", long"}
    for srednica, pasek, dlugosci in (
            ("11", "#2E7DD1", dict(krotki=1.2, sredni=2.4, dlugi=7.0)),
            ("20", "#E16F30", dict(plaski=1.2, sredni=5.0, dlugi=11.0)),
            ("37", CIEMNY, dict(plaski=2.0, maly=4.5, sredni=14.0)),
            ("52", "#1D3F7A", dict(plaski=2.5, krotki=6.0, sredni=12.0,
                                   dlugi=24.0)),
            ("70", "#8C1F1B", dict(plaski=3.0, krotki=8.0, sredni=16.0,
                                   dlugi=30.0))):
        r, jak = SREDNICE[srednica]
        for rozmiar, h in dlugosci.items():
            dodaj_zbiornik(
                f"zbiornik-{srednica}-{rozmiar}",
                f"Tank {jak}{slowa[rozmiar]}",
                "Kerosene and liquid oxygen with a common bulkhead.", r, h,
                NAFTA,
                0.062 if r < 1.5 else 0.048,
                lambda r=r, h=h, pasek=pasek: zbiornik_nafty(r, h, pasek))
    for srednica, h, dalej in (
            ("20", 5.0, ""), ("37", 8.0, ""), ("37", 16.0, "-dlugi"),
            ("52", 13.0, ""), ("52", 26.0, "-dlugi"), ("70", 14.0, "")):
        r, jak = SREDNICE[srednica]
        dodaj_zbiornik(
            f"zbiornik-wodor-{srednica}{dalej}",
            f"Hydrogen Tank {jak}{', long' if dalej else ''}",
            "Hydrogen weighs little and takes up a lot of room. Foam keeps it "
            "cold.", r, h, WODOR, 0.075,
            lambda r=r, h=h: zbiornik_wodoru(r, h))
    for srednica, h, dalej in (
            ("37", 7.0, ""), ("52", 9.0, ""), ("52", 20.0, "-dlugi"),
            ("70", 12.0, ""), ("70", 28.0, "-dlugi")):
        r, jak = SREDNICE[srednica]
        dodaj_zbiornik(
            f"zbiornik-stalowy-{srednica}{dalej}",
            f"Steel Tank {jak}{', long' if dalej else ''}",
            "Liquid methane and oxygen in bare stainless steel.", r, h,
            METAN, 0.055, lambda r=r, h=h: zbiornik_stalowy(r, h))
    for srednica, h, zapas in (("20", 0.5, 700), ("37", 0.8, 3400)):
        r, jak = SREDNICE[srednica]
        czesc(f"hydrazyna-{srednica}", f"Hydrazine Tank {jak}", "Tank",
              "A supply for the thrusters, under silver foil.",
              length=h, radius=r, mass=round(zapas * 1.16),
              monopropellant=zapas)(
                  lambda r=r, h=h: zbiornik_hydrazyny(r, h))


@czesc("hydrazyna-butla", "Hydrazine Bottle", "Tank",
       "A small supply for the thrusters. Mounts on the side.",
       mass=70, monopropellant=60)
def hydrazyna_butla():
    r = 0.22
    body = tocz(luk((0, r), r, -90, 0, 8) + luk((0, 0.75), r, 0, 90, 8),
                ZLOTA_FOLIA, ZLOTY, 32).przesun(0, -0.48, 0.27)
    for y in (-0.25, 0.25):
        body += pierscien(r, y, 0.04, 0.012).przesun(0, 0, 0.27)
        body += skrzynka((0.12, 0.05, 0.12), ALUMINIUM, STALOWY, 0.01
                         ).przesun(0, y + 0.02, 0.03)
    return body


# --------------------------------------------------------------- nosy

def ostry_nos(r, kolor):
    result = tocz([(0, 0), (r, 0)] + ostrolukowy(r, 2.4 * r, 0.2)[1:], FARBA,
                  kolor, 96, panels=(2 * np.pi * r / 6, 1.2))
    result += osprzet(r - 0.02 * r, 0.3 * r, 0.62 * r, 5, "#C9C8C1", 5)
    return result + kolnierz(r, 0) + obwod(
        r - 0.01, 0.2, 0.12 * r, FARBA, "#B3202A", 0.012)


def tepy_stozek(r):
    tip = 0.28 * r
    result = tocz([(0, 0), (r, 0), (r, 0.12 * r)] + luk(
        (0, 1.35 * r - tip), tip, 24, 90, 10), FARBA, "#D6D5CE", 88,
        panels=(2 * np.pi * r / 8, 0.5 * r))
    turns = np.radians(np.linspace(24, 90, 8))
    result += tocz([(np.cos(t) * tip + 0.004,
                     1.35 * r - tip + np.sin(t) * tip) for t in turns],
                   ABLATOR, "#3A332D", 48)
    return result + kolnierz(r, 0, 0.05 + 0.02 * r)


def oslona(dol, r, walcowa, start):
    nose = [(x, y + start + walcowa) for x, y in ostrolukowy(r, 2 * r, 0.3)]
    result = tocz([(0, 0), (dol, 0), (dol, 0.06 * r), (r, start)] + nose,
                  FARBA, "#EEEDE8", 104, panels=(np.pi * r / 2, 0))
    clamp = skrzynka((0.07 * r, 0.08 * r, 0.05), ALUMINIUM, "#9FA1A4", 0.008)
    for turn in (90, 270):
        seam = [(0, start, r + 0.01)] + [
            (0, y, x + 0.01) for x, y in nose[:-3:3]]
        result += rura(seam, 0.008 * r + 0.006, FARBA, "#BFBDB5", 6).obroc(
            "y", turn)
        for y in np.linspace(start + 0.1 * r, start + walcowa, 9):
            result += clamp.przesun(0, y, r).obroc("y", turn)
    return result + flaga(r, start + 0.35 * walcowa, 0.8 * r)


def nosy():
    for srednica, kolor in (("37", JASNY), ("52", JASNY), ("70", "#DAD8D1")):
        r, jak = SREDNICE[srednica]
        czesc(f"nos-{srednica}", f"Nose Cone {jak}", "Nose",
              "An ogive: the least drag below the speed of sound.",
              length=round(2.4 * r, 2), radius=r, mass=zaokr(150 * r * r),
              heatLimit=1700)(lambda r=r, kolor=kolor: ostry_nos(r, kolor))
    for srednica, (r, jak) in SREDNICE.items():
        czesc(f"stozek-{srednica}", f"Blunt Cone {jak}", "Nose",
              "Short and blunt. Takes heat better than a sharp nose.",
              length=round(1.35 * r, 2), radius=r, mass=zaokr(120 * r * r),
              heatLimit=2100)(lambda r=r: tepy_stozek(r))
    # Osłony szersze od rakiety, na duży ładunek.
    for nazwa, jak, dol, r, walcowa in (
            ("oslona-13", "1.3 m", 0.55, 0.65, 1.4),
            ("oslona-26", "2.6 m", 1.0, 1.3, 3.0),
            ("oslona-70", "7 m", 2.6, 3.5, 8.0),
            ("oslona-84", "8.4 m", 3.5, 4.2, 10.0)):
        start = 1.4 * (r - dol) + 0.1 * r
        czesc(nazwa, f"Payload Fairing {jak}", "Nose",
              "Two halves that part above the atmosphere.",
              length=round(start + walcowa + 2 * r, 2), radius=r,
              mass=zaokr(2 * np.pi * r * (walcowa + 1.3 * r) * 9.5),
              heatLimit=1200)(
                  lambda *_, dol=dol, r=r, walcowa=walcowa, start=start:
                  oslona(dol, r, walcowa, start))


# ---------------------------------------------------- łączniki i adaptery

def rozdzielacz(r, h):
    result = tocz([(0, 0), (r - 0.03, 0), (r, 0.03), (r, h - 0.03),
                   (r - 0.03, h)], ALUMINIUM, "#8E9093", 96,
                  panels=(0.6, 0))
    result += plyta(r - 0.03, h, 0.15)
    result += obwod(r, h * 0.4, h * 0.2, FARBA, "#D7B023")
    result += skrzynka((0.2, 0.16, 0.07), FARBA, "#2A2B2E", 0.012).przesun(
        0, h / 2, r).wokol(int(10 * r))
    result += silownik((0, 0.05, r + 0.04), (0, h - 0.05, r + 0.04), 0.03
                       ).wokol(8, 10)
    return result + kolnierz(r, 0) + kolnierz(r, h - 0.09)


def miedzyczlon(r, h, kolor):
    material = WEGIEL if kolor == CIEMNY else FARBA
    result = tocz([(r, 0), (r, h)], material, kolor, 104,
                  panels=(2 * np.pi * r / 4, h / 2))
    result += tocz([(r - 0.05, h), (r - 0.05, 0)], material, "#121315", 88)
    result += tocz([(r, h), (r - 0.05, h)], ALUMINIUM, STALOWY, 88)
    result += tocz([(r - 0.05, 0), (r, 0)], ALUMINIUM, STALOWY, 88)
    result += skrzynka((0.05, h - 0.3, 0.05), material, kolor, 0.012
                       ).przesun(0, h / 2, r).wokol(int(14 * r))
    result += silownik((0, 0.15, r - 0.14), (0, h - 0.2, r - 0.14),
                       0.03 + 0.02 * r).wokol(3)
    return result + kolnierz(r, 0) + kolnierz(r, h - 0.09)


def adapter(dol, gora, h):
    result = tocz([(0, 0), (dol, 0), (dol, 0.1), (gora, h - 0.1), (gora, h)
                   ], FARBA, "#DEDDD7", 96, panels=(0.97, 0.55))
    result += plyta(gora, h, 0.12)
    result += pret((0, 0.1, dol), (0, h - 0.1, gora), 0.05, FARBA, "#CFCEC7"
                   ).wokol(int(9 * max(dol, gora)))
    return result + kolnierz(dol, 0) + kolnierz(gora, h - 0.09)


def zbiornik_stozkowy(dol, gora, h):
    result = tocz([(0, 0), (dol, 0), (dol, 0.4), (gora, h - 0.4), (gora, h)
                   ], FARBA, "#E4E3DC", 96, panels=(1.2, 0.8))
    result += dno(gora, h)
    result += obwod(dol, 0.14, 0.16, FARBA, CIEMNY)
    return result + kolnierz(dol, 0) + kolnierz(gora, h - 0.09)


def laczniki():
    for srednica, h in (("37", 0.5), ("52", 0.6), ("70", 0.7)):
        r, jak = SREDNICE[srednica]
        czesc(f"rozdzielacz-{srednica}", f"Decoupler {jak}", "Coupler",
              "Charges cut the ring and pushers move the stage away.",
              length=h, radius=r, mass=zaokr(95 * r ** 1.6), decouples=True
              )(lambda r=r, h=h: rozdzielacz(r, h))
    for srednica, h, kolor in (("11", 1.6, CIEMNY), ("20", 2.7, JASNY),
                               ("52", 5.0, CIEMNY), ("70", 5.6, JASNY)):
        r, jak = SREDNICE[srednica]
        czesc(f"miedzyczlon-{srednica}", f"Interstage {jak}", "Coupler",
              "A hollow cylinder that makes room for the next stage's nozzle.",
              length=h, radius=r, mass=zaokr(2 * np.pi * r * h * 27),
              decouples=True)(
                  lambda r=r, h=h, kolor=kolor: miedzyczlon(r, h, kolor))
    for maly, duzy in (("11", "20"), ("20", "37"), ("37", "52"),
                       ("52", "70")):
        (a, jak_a), (b, jak_b) = SREDNICE[maly], SREDNICE[duzy]
        h = round(1.7 * (b - a) + 0.2, 2)
        for dol, gora, z, na in ((b, a, duzy, maly), (a, b, maly, duzy)):
            if (z, na) == ("37", "20"):
                continue
            czesc(f"adapter-{z}-{na}",
                  f"Adapter {SREDNICE[z][1]} to {SREDNICE[na][1]}",
                  "Coupler", "A cone between two diameters.", length=h,
                  radius=b, mass=zaokr(110 * b * b))(
                      lambda dol=dol, gora=gora, h=h: adapter(dol, gora, h))
        h = round(2.6 * (b - a) + 0.8, 2)
        fuel = zaokr(np.pi * h * (a * a + a * b + b * b) / 3 * NAFTA * 0.92)
        czesc(f"zbiornik-stozek-{duzy}-{maly}",
              f"Conical Tank {jak_b} to {jak_a}", "Tank",
              "Narrows the rocket without wasting space.", length=h, radius=b,
              mass=zaokr(fuel * 0.06 + 40), fuel=fuel)(
                  lambda b=b, a=a, h=h: zbiornik_stozkowy(b, a, h))


@czesc("rozdzielacz-boczny", "Radial Decoupler", "Coupler",
       "Holds a side booster and pushes it away.", mass=55,
       decouples=True)
def rozdzielacz_boczny():
    result = skrzynka((0.34, 1.1, 0.1), ALUMINIUM, "#8E9093", 0.02).przesun(
        0, 0, 0.05)
    result += skrzynka((0.3, 1.0, 0.05), FARBA, "#D7B023", 0.01).przesun(
        0, 0, 0.12)
    result += skrzynka((0.34, 1.1, 0.06), ALUMINIUM, STALOWY, 0.02).przesun(
        0, 0, 0.17)
    bolt = walec(0.03, 0.22, STAL, STALOWY, 0.006, 16).obroc("x", 90)
    for y in (-0.4, 0.4):
        for x in (-0.12, 0.12):
            result += bolt.przesun(x, y, 0)
    return result


@czesc("rozdzielacz-boczny-duzy", "Large Radial Decoupler", "Coupler",
       "For heavy side boosters, with diagonal struts.", mass=310,
       decouples=True)
def rozdzielacz_boczny_duzy():
    result = 0
    for y in (-1.2, 1.2):
        result += skrzynka((0.8, 0.34, 0.12), ALUMINIUM, "#8E9093", 0.03
                           ).przesun(0, y, 0.06)
        for x in (-0.3, 0.3):
            result += rura([(x, y, 0.1), (x * 0.5, y * 0.9, 0.5)], 0.07,
                           STAL, STALOWY)
    result += skrzynka((0.5, 2.6, 0.12), FARBA, "#D7B023", 0.03).przesun(
        0, 0, 0.5)
    return result + skrzynka((0.6, 2.7, 0.06), ALUMINIUM, STALOWY, 0.02
                             ).przesun(0, 0, 0.58)


@czesc("port-duzy", "Large Docking Port", "Coupler",
       "A wide hatch for joining station modules.",
       length=0.6, radius=1.0, mass=460)
def port_duzy():
    result = tocz([(0.95, 0), (1.0, 0.04), (1.0, 0.16), (0.92, 0.22),
                   (0.92, 0.4), (0.97, 0.44), (0.97, 0.54), (0.84, 0.58),
                   (0.8, 0.54), (0.8, 0.26), (0, 0.26)], ALUMINIUM,
                  "#A5A7AA", 80)
    result += tocz([(0.7, 0.27), (0.6, 0.34), (0, 0.36)], FARBA, "#D9D7CE",
                   56) + sruby(1.0, 0.1, 40, 0.014)
    petal = wytlocz([(-0.24, 0), (0.24, 0), (0.15, 0.2), (-0.15, 0.2)], 0.04,
                    STAL, "#C2C4C7", 0.01).obroc("x", -20)
    latch = skrzynka((0.06, 0.1, 0.07), STAL, "#6E7175", 0.01)
    result += petal.przesun(0, 0.5, 0.82).wokol(4)
    return result + latch.przesun(0, 0.54, 0.9).wokol(16, 11)


# --------------------------------------------------------------- silniki

def blok_silnikow(w, h, r, miejsca, kolor="#2A2C2F", prosto=1.0,
                  plaszcz=0.35, **ksztalt):
    """Silniki pod wspólną płytą o promieniu kadłuba; plaszcz to udział
    wysokości, który zakrywa osłona."""
    with uproszczone(prosto):
        one = silnik(w, h - 0.12, **ksztalt)
    result = sum(one.przesun(x, 0, z) for x, z in miejsca)
    result += plyta(r, h, 0.12)
    if not plaszcz:
        return result + tocz([(0.94 * r, h - 0.12), (r, h - 0.05), (r, h)],
                             ALUMINIUM, "#AEB0B3", 88) + sruby(
            r, h - 0.03, 40, 0.008)
    low = h - plaszcz * h
    result += osprzet(r, low + 0.12, h - 0.2, int(97 * r), kolor, 6)
    result += tocz([(r - 0.05, low), (r, low + 0.05), (r, h)],
                   FARBA, kolor, 96, panels=(2 * np.pi * r / 8, 0.6))
    result += tocz([(0, h - 0.125), (r - 0.06, h - 0.125), (r - 0.05, low)],
                   STAL, "#4A4C4F", 88)
    return result + kolnierz(r, h - 0.09)


def krag(promien, ile, obrot=0, srodek=False):
    """Miejsca silników: krąg i ewentualnie jeden w osi."""
    katy = np.radians(obrot + 360 * np.arange(ile) / ile)
    return ([(0, 0)] if srodek else []) + [
        (round(promien * float(np.sin(k)), 3),
         round(promien * float(np.cos(k)), 3)) for k in katy]


def dodaj_silnik(nazwa, name, about, wymiary, dane, ksztalt,
                 miejsca=((0, 0),)):
    """Wymiary to promień wylotu, wysokość i promień kadłuba, m."""
    w, h, r = wymiary
    extra = {} if len(miejsca) == 1 else dict(
        nozzles=[[x, 0, z] for x, z in miejsca])
    czesc(nazwa, name, "Engine", about, length=h, radius=r, exit=w,
          **dane, **extra)(
              lambda: blok_silnikow(w, h, r, miejsca, **ksztalt))


def silniki():
    waski = dict(plaszcz=0, gardlo_udzial=0.11, dzwon=0.6)
    dodaj_silnik(
        "silnik-sikorka", "Chickadee Engine",
        "A vacuum engine for small rockets, with battery-driven pumps.",
        (0.42, 1.35, 0.55),
        dict(mass=45, thrust=26000, isp=343, gimbal=6, power=-9000),
        waski | dict(seed=21))
    dodaj_silnik(
        "silnik-kolibri", "Hummingbird Engine",
        "Lights by itself, as many times as you need.", (0.2, 0.7, 0.55),
        dict(mass=28, thrust=4000, isp=318, gimbal=6, flame="Hypergolic"),
        waski | dict(seed=22, dzwon=0.6, cykl="cisnieniowy"))
    dodaj_silnik(
        "wiazka-roj", "Swarm Cluster",
        "Nine small engines. It can afford to lose one.", (0.14, 1.0, 0.55),
        dict(mass=330, thrust=230000, isp=311, gimbal=5, power=-30000),
        dict(seed=23, prosto=0.45, plaszcz=0.42),
        krag(0.38, 8, srodek=True))
    dodaj_silnik(
        "silnik-myszolow", "Buzzard Engine",
        "The best thrust-to-weight ratio in the catalogue.", (0.46, 2.0, 1.0),
        dict(mass=480, thrust=890000, isp=298, gimbal=5),
        dict(seed=24, plaszcz=0.3))
    dodaj_silnik(
        "silnik-kania", "Kite Engine",
        "Hydrogen, a big bell and a little thrust. For upper stages.",
        (0.92, 2.7, 1.0),
        dict(mass=195, thrust=110000, isp=460, gimbal=4, flame="Hydrogen"),
        waski | dict(seed=25, gardlo_udzial=0.09, kolor_dyszy="#77726C"))
    dodaj_silnik(
        "silnik-sokol", "Peregrine Engine",
        "Methane and oxygen in a closed cycle that wastes nothing.",
        (0.65, 3.1, 1.0), dict(mass=1600, thrust=2300000, isp=338,
                               gimbal=12),
        dict(seed=26, plaszcz=0, cykl="zamkniety", kolor_dyszy="#6C6864"))
    dodaj_silnik(
        "silnik-sokol-prozniowy", "Peregrine Vacuum Engine",
        "A Peregrine with a vacuum nozzle, bolted in place.",
        (1.15, 4.4, 1.85), dict(mass=2100, thrust=2500000, isp=378,
                                gimbal=0),
        waski | dict(seed=27, cykl="zamkniety", kolor_dyszy="#6C6864"))
    dodaj_silnik(
        "silnik-bocian", "Stork Engine",
        "A hydrogen engine that knows how to restart.",
        (1.0, 3.4, 1.85),
        dict(mass=1790, thrust=1030000, isp=421, gimbal=7,
             flame="Hydrogen"),
        dict(seed=28, plaszcz=0.12, kolor="#DAD8D1"))
    dodaj_silnik(
        "silnik-rybolow", "Osprey Engine", "One pump, two chambers.",
        (0.73, 3.6, 1.85), dict(mass=5480, thrust=3830000, isp=311,
                                gimbal=8),
        dict(seed=29, prosto=0.7, plaszcz=0.3, kolor="#DAD8D1"),
        krag(0.88, 2, 90))
    dodaj_silnik(
        "silnik-tur", "Aurochs Engine",
        "Four chambers and the strongest pump ever built.",
        (0.72, 3.8, 1.85), dict(mass=9750, thrust=7260000, isp=309,
                                gimbal=8),
        dict(seed=30, cykl="zamkniety", prosto=0.55, plaszcz=0.28, kolor="#4F5B4A"),
        krag(0.98, 4, 45))
    dodaj_silnik(
        "silnik-zubr", "Bison Engine",
        "The biggest single chamber. Nearly three tonnes of propellant a "
        "second.",
        (1.8, 5.7, 2.6), dict(mass=8400, thrust=6770000, isp=263, gimbal=6),
        dict(seed=31, plaszcz=0.12, dzwon=0.66, kolor="#DAD8D1"))
    dodaj_silnik(
        "wiazka-sokol-3", "Triple Peregrine",
        "Three methane engines made for landing on fire.", (0.65, 3.4, 2.6),
        dict(mass=5600, thrust=6900000, isp=338, gimbal=12),
        dict(seed=32, cykl="zamkniety", prosto=0.6, plaszcz=0.35, kolor="#B9BBBD"),
        krag(1.05, 3))
    dodaj_silnik(
        "wiazka-sokol-7", "Sevenfold Peregrine",
        "The first stage of a heavy methane rocket.", (0.65, 3.4, 3.5),
        dict(mass=12600, thrust=16100000, isp=338, gimbal=10),
        dict(seed=33, cykl="zamkniety", prosto=0.42, plaszcz=0.35, kolor="#B9BBBD"),
        krag(2.2, 6, srodek=True))
    dodaj_silnik(
        "wiazka-kania-4", "Quad Kite",
        "An upper stage with four hydrogen engines.", (0.7, 2.8, 1.85),
        dict(mass=980, thrust=440000, isp=460, gimbal=4, flame="Hydrogen"),
        waski | dict(seed=34, prosto=0.5), krag(0.95, 4, 45))


@czesc("silnik-rarog", "Saker Aerospike", "Engine",
       "A spike instead of a bell: the air itself shapes the exhaust.",
       length=1.7, radius=1.0, mass=900, thrust=520000, isp=330, exit=0.8,
       gimbal=3, nozzles=[[0, 0.45, 0]])
def silnik_rarog():
    r = 1.0
    t = np.linspace(0, 1, 18)
    spike = list(zip(0.16 + 0.62 * t ** 1.9, 0.1 + 0.75 * t))
    result = tocz([(0, 0.1)] + spike, DYSZA, "#6B6660", 72)
    result += tocz([(0.86, 0.72), (0.98, 0.8), (1.0, 0.95), (1.0, 1.7),
                    ], FARBA, "#33363A", 88, panels=(0.78, 0.5))
    result += plyta(r, 1.7, 0.15)
    result += tocz([(0.78, 0.85), (0.8, 0.95), (0.84, 0.95), (0.86, 0.72)],
                   DYSZA, "#2A2622", 72)
    chamber = tocz([(0.05, 0), (0.09, 0.06), (0.09, 0.2), (0, 0.22)], STAL,
                   "#8B8782", 20).obroc("x", 168)
    result += chamber.przesun(0, 0.98, 0.9).wokol(18)
    result += przewod([(0, 1.3, 1.0), (0.1, 1.15, 1.08), (0.2, 1.0, 1.04)],
                      0.035).wokol(6)
    return result + kolnierz(r, 1.61)


@czesc("silnik-puchacz", "Eagle Owl Nuclear Engine", "Engine",
       "A reactor heats pure hydrogen. Twice as efficient as burning it.",
       length=6.2, radius=1.0, mass=3600, thrust=111000, isp=900, exit=0.85,
       gimbal=3, flame="Hydrogen", power=5000)
def silnik_puchacz():
    result = dysza(0.12, 0.85, 2.5, color="#5F5B57", zebra=8)
    result += tocz([(0.13, 2.45), (0.3, 2.6), (0.62, 2.9), (0.66, 3.0),
                    (0.66, 4.6), (0.5, 4.85), (0, 4.9)], STAL, "#8E8A84", 64,
                   panels=(0.7, 0.8))
    # Bębny sterujące reaktorem i tarcza z wolframu.
    result += walec(0.07, 1.6, STAL, "#6F6C68", 0.015, 16).przesun(
        0, 3.0, 0.68).wokol(12)
    result += walec(0.95, 0.4, WEGIEL, "#26282B", 0.05, 64).przesun(
        0, 4.95, 0)
    result += turbopompa(0.22, 0.75).przesun(0.42, 5.32, 0.2)
    result += przewod([(0.42, 5.5, 0.2), (0.95, 5.5, 0.45),
                       (1.0, 5.1, 0.47), (0.86, 3.4, 0.36),
                       (0.62, 2.7, 0.25), (0.2, 2.5, 0.1)], 0.06)
    result += rura([(0, 5.3, 0.6), (0, 6.12, 0.92)], 0.04, ALUMINIUM,
                   STALOWY).wokol(6)
    return result + walec(1.0, 0.1, ALUMINIUM, "#AEB0B3", 0.03, 72).przesun(
        0, 6.1, 0)


@czesc("silnik-cma", "Moth Ion Engine", "Engine",
       "Three big xenon thrusters. Useless without a serious power source.",
       length=0.8, radius=1.0, mass=130, thrust=900, isp=2900, exit=0.3,
       power=-26000, flame="Ion",
       nozzles=[[x, 0, z] for x, z in krag(0.5, 3)])
def silnik_cma():
    one = tocz([(0.3, 0.0), (0.36, 0.0), (0.4, 0.05), (0.4, 0.34),
                (0.34, 0.42), (0, 0.42)], ALUMINIUM, "#B8BABD", 56,
               panels=(0.3, 0.15))
    one += tocz([(0.12, 0.06), (0.3, 0.0)], SIATKA, "#30313A", 48)
    one += tocz([(0, 0.02), (0.12, 0.03), (0.12, 0.08)], STAL, "#55585C", 32)
    one += walec(0.1, 0.2, ALUMINIUM, STALOWY, 0.01, 24).przesun(0, 0.38, 0)
    result = sum(one.przesun(x, 0, z) for x, z in krag(0.5, 3))
    return result + walec(1.0, 0.3, ZLOTA_FOLIA, ZLOTY, 0.04, 72).przesun(
        0, 0.5, 0)


@czesc("silnik-czyzyk", "Siskin Radial Engine", "Engine",
       "Mounts on the wall. Good for landers with no room underneath.",
       mass=48, thrust=16000, isp=312, exit=0.2, gimbal=8,
       flame="Hypergolic", nozzles=[[0, -0.62, 0.34]])
def silnik_czyzyk():
    engine = dysza(0.035, 0.2, 0.42, zebra=3).przesun(0, -0.62, 0.34)
    engine += tocz([(0.04, -0.2), (0.09, -0.12), (0.09, 0.06), (0.05, 0.12),
                    (0, 0.12)], STAL, "#A7A39C", 28).przesun(0, 0, 0.34)
    engine += skrzynka((0.34, 0.5, 0.12), FARBA, "#D6D5CE", 0.03).przesun(
        0, 0.08, 0.05)
    for y in (-0.02, 0.2):
        engine += pret((0, y, 0.08), (0, 0.04, 0.34), 0.05, ALUMINIUM,
                       STALOWY)
    return engine + przewod([(0.1, 0.2, 0.1), (0.14, 0.2, 0.3),
                             (0.06, 0.1, 0.34)], 0.018)


@czesc("silnik-dzieciol", "Woodpecker Vernier Engine", "Engine",
       "A small side chamber that swings 35 degrees and turns the rocket.",
       mass=95, thrust=75000, isp=290, exit=0.16, gimbal=35,
       nozzles=[[0, -0.55, 0.3]])
def silnik_dzieciol():
    engine = dysza(0.045, 0.16, 0.34, zebra=3).przesun(0, -0.55, 0.3)
    engine += tocz([(0.05, -0.21), (0.1, -0.15), (0.1, 0.02), (0, 0.06)],
                   STAL, "#A7A39C", 28).przesun(0, 0, 0.3)
    hood = tocz([(0.24, -0.18), (0.27, -0.1), (0.27, 0.35), (0.16, 0.75),
                 (0, 0.9)], FARBA, "#E4E3DC", 32)
    return engine + hood.przesun(0, 0, 0.12) + skrzynka(
        (0.5, 1.0, 0.1), ALUMINIUM, STALOWY, 0.02).przesun(0, 0.2, 0.05)


# ----------------------------------------------------------- paliwo stałe

def rakieta_stala(r, h, segmenty, pas, wylot):
    top = h - 1.5 * r
    result = tocz([(0.86 * r, 0.9 * r), (r, 1.05 * r), (r, top)]
                  + [(x, y + top) for x, y in
                     ostrolukowy(r, 1.5 * r, 0.25)[1:]], FARBA, "#E8E7E2",
                  96, panels=(np.pi * r / 2, 0))
    result += tocz([(0, 1.3 * r), (0.86 * r, 0.9 * r)], ABLATOR, "#3A332D",
                   56)
    for y in np.linspace(1.1 * r, top - 0.1 * r, segmenty + 1):
        result += pierscien(r, y, 0.12 * r, 0.03 * r, FARBA, "#D3D1CA", 96)
        result += sruby(1.03 * r, y + 0.06 * r, int(30 * r + 16),
                        0.006 + 0.006 * r)
    result += obwod(r, top - 0.9 * r, 0.35 * r, FARBA, pas)
    result += drabina_przewodow(r, 1.3 * r, top - 0.2 * r, 0.14 * r + 0.03,
                                0.06 * r + 0.02).obroc("y", 180)
    return result + dysza(0.4 * wylot, wylot, 1.25 * r, color="#3F3A36",
                          zebra=2)


def rakiety_stale():
    # Nazwa, promień, długość, czas palenia, segmenty, barwa pasa.
    for nazwa, name, r, h, czas, segmenty, pas, about in (
            ("stala-zieba", "Finch", 0.25, 2.6, 12, 1, "#E16F30",
             "A small one-piece sounding rocket."),
            ("stala-gil", "Bullfinch", 0.55, 5.5, 40, 1, "#2E7DD1",
             "A short strap-on booster."),
            ("stala-borsuk", "Badger", 1.0, 9.0, 65, 1, "#E16F30",
             "First stage of a small rocket, or a helper for a medium one."),
            ("stala-rys", "Lynx", 1.0, 17.0, 90, 2, CIEMNY,
             "Two carbon-fibre segments."),
            ("stala-wilk", "Wolf", 1.85, 21.0, 105, 3, "#B3202A",
             "Three segments. The Boar's calmer sibling."),
            ("stala-niedzwiedz", "Bear", 2.6, 30.0, 120, 3, "#1D3F7A",
             "The heaviest booster in the catalogue.")):
        wylot = round(0.62 * r, 3)
        fuel = zaokr(objetosc(r * 0.97, h * 0.8) * 1500)
        isp = round(238 + 30 * min(r / 1.5, 1))
        czesc(nazwa, f"{name} Solid Booster", "Booster", about,
              length=h, radius=r, mass=zaokr(fuel * (0.15 if r > 0.9
                                                     else 0.17)),
              fuel=fuel, thrust=zaokr(fuel * isp * 9.80665 / czas), isp=isp,
              exit=wylot, gimbal=4 if r >= 1 else 0, flame="Solid")(
                  lambda *_, a=(r, h, segmenty, pas, wylot):
                  rakieta_stala(*a))


@czesc("stala-odrzut", "Separation Motor", "Booster",
       "Burns for under a second and pushes a spent stage away.",
       mass=22, fuel=30, thrust=95000, isp=230, exit=0.09, flame="Solid",
       nozzles=[[0, -0.5, 0.14]])
def stala_odrzut():
    result = tocz([(0.1, 0), (0.1, 0.75), (0.06, 0.88), (0, 0.92)], FARBA,
                  "#D3D1CA", 32).przesun(0, -0.3, 0.14)
    result += dysza(0.035, 0.09, 0.2, color="#3F3A36", zebra=2).przesun(
        0, -0.5, 0.14)
    for y in (-0.18, 0.3):
        result += pierscien(0.1, y, 0.05, 0.012).przesun(0, 0, 0.14)
        result += skrzynka((0.1, 0.06, 0.08), ALUMINIUM, STALOWY, 0.01
                           ).przesun(0, y + 0.02, 0.03)
    return result


# ---------------------------------------------------------- stateczniki

def lotki_kratowe():
    for nazwa, name, skala, mass in (
            ("krata-mala", "Small Grid Fin", 0.55, 48),
            ("krata-wielka", "Large Grid Fin", 1.75, 900)):
        czesc(nazwa, name, "Wing",
              "A grid that steers a falling stage. Deploy it first.",
              mass=mass, openModel=f"{nazwa}-otwarta",
              wingArea=round(3 * skala ** 2, 2), finSpan=round(1.4 * skala, 2),
              liftAt=[0, round(0.98 * skala, 2)], flap=1, grid=True)(
                  lambda skala=skala: lotka_kratowa().skaluj(skala))
        OTWARTE[f"{nazwa}-otwarta"] = (
            lambda skala=skala: lotka_kratowa(True).skaluj(skala))


@czesc("statecznik-skosny", "Swept Tail Fin", "Wing",
       "Thin and swept, for supersonic flight.",
       mass=60, **dane_platu(2.2, 0.8, 1.3, -0.9, flap=0.25))
def statecznik_skosny():
    return plat(2.2, 0.8, 1.3, -0.9, 0.07, "#E4E3DC") + skrzynka(
        (0.14, 2.2, 0.08), ALUMINIUM, STALOWY, 0.02).przesun(0, 1.1, 0)


@czesc("statecznik-wielki", "Huge Tail Fin", "Wing",
       "For the heaviest rockets. As tall as a two-storey house.",
       mass=780, **dane_platu(5.6, 2.4, 3.2, -0.8, flap=0.2))
def statecznik_wielki():
    return plat(5.6, 2.4, 3.2, -0.8, 0.3, "#E4E3DC", CIEMNY) + skrzynka(
        (0.42, 5.6, 0.2), ALUMINIUM, STALOWY, 0.04).przesun(0, 2.8, 0)


@czesc("statecznik-obrotowy", "All-Moving Fin", "Wing",
       "The whole fin turns on its axle. Strong control for a rocket.",
       mass=70, wingArea=1.05, finSpan=1.2, liftAt=[0.12, 0.62], flap=1)
def statecznik_obrotowy():
    fin = plat(1.3, 0.6, 1.1, -0.1, 0.09, "#E16F30").przesun(0, -0.8, 0.1)
    return fin + tocz([(0.13, 0), (0.13, 0.06), (0.08, 0.12), (0, 0.12)],
                      STAL, STALOWY, 28).obroc("x", 90)


zbiorniki()
nosy()
laczniki()
silniki()
rakiety_stale()
lotki_kratowe()

if __name__ == "__main__":
    main(sys.argv[1:])
