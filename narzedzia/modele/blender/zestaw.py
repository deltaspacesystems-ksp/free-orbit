"""Osprzęt silników. Pozycje i promienie w metrach, oś pionowa +Z."""

from math import cos, sin, tau

from mathutils import Vector

from most import element, bryla

STAL = "#A5A6A3"
JASNY = "#CFCDC4"
CIEMNY = "#525862"
BRAZ = "#AC8058"
PION = (0, 0, 1)


def baza(os):
    kierunek = Vector(os).normalized()
    bok = Vector((1, 0, 0)) if abs(kierunek.x) < .9 else Vector((0, 1, 0))
    drugi = kierunek.cross(bok).normalized()
    return drugi.cross(kierunek), drugi, kierunek


def okrag(n):
    return [(cos(tau * i / n), sin(tau * i / n)) for i in range(n)]


def pasy(n, ile):
    return [(i + j, i + k, i + k + n, i + j + n)
            for i in range(0, n * (ile - 1), n)
            for j in range(n) for k in [(j + 1) % n]]


def tocz(nazwa, srodek, profil, kolor=STAL, n=40, os=PION, faza=0,
         zamknij=True, rodzaj=bryla.STAL, barwy=None):
    """Obraca profil (promień, wysokość) od dołu do góry."""
    u, v, w = baza(os)
    punkty = [Vector(srodek) + w * h + (u * x + v * y) * r
              for r, h in profil for x, y in okrag(n)]
    sciany = pasy(n, len(profil))
    if zamknij:
        sciany += [tuple(reversed(range(n))),
                   tuple(range(len(punkty) - n, len(punkty)))]
    kolory = [k for k in barwy for _ in range(n)] if barwy else None
    return element(nazwa, punkty, sciany, kolor, faza, rodzaj, kolory)


def walec(p, r, h, kolor=STAL, os=PION, n=32, faza=.002, nazwa="Tuleja"):
    """Tuleja o środku p, wysokości h i promieniu r."""
    return tocz(nazwa, p, [(r, -h / 2), (r, h / 2)], kolor, n, os, faza)


def pierscien(p, r, grubosc, kolor=JASNY, os=PION, n=48, boki=8):
    """Okrągła spoina lub kolektor o promieniu przekroju grubosc."""
    profil = [(r + grubosc * x, grubosc * y) for x, y in okrag(boki)]
    tocz("Pierścień", p, profil + profil[:1], kolor, n, os, zamknij=False)


def kolnierz(p, r, os=PION, ile=12, kolor=STAL):
    """Dwie tarcze, uszczelka i śruby sześciokątne."""
    u, v, w = baza(os)
    p = Vector(p)
    walec(p, .96*r, .08*r, CIEMNY, os, faza=0)
    for znak in (-1, 1):
        walec(p + znak*.085*r*w, r, .13*r, kolor, os, 48, .016*r)
    for x, y in okrag(ile):
        stopa = p + .87*r*(x*u + y*v)
        walec(stopa + .184*r*w, .055*r, .076*r, JASNY, os, 6, 0, "Śruba")


def luk(punkty, kroki):
    for a, b, c in zip(punkty, punkty[1:], punkty[2:]):
        start = b.lerp(a, .43)
        koniec = b.lerp(c, .43)
        for i in range(kroki + 1):
            t = i / kroki
            yield start.lerp(b, t).lerp(b.lerp(koniec, t), t)


def rura(trasa, r, kolor=STAL, n=20, spawy=True, kroki=6):
    """Prowadzi przekrój bez skręcania wzdłuż zaokrąglonej łamanej."""
    p = list(map(Vector, trasa))
    tor = [p[0], *luk(p, kroki), p[-1]]
    u = baza(tor[1] - tor[0])[0]
    punkty = []
    for i, punkt in enumerate(tor):
        a = (punkt - tor[i-1]).normalized() if i else Vector()
        b = (tor[i+1] - punkt).normalized() if i+1 < len(tor) else Vector()
        w = (a + b).normalized()
        v = w.cross(u).normalized()
        u = v.cross(w)
        punkty.extend(punkt + r*(x*u + y*v) for x, y in okrag(n))
        if spawy and i in (1, len(tor)-2):
            pierscien(punkt, r, .036*r, JASNY, w, n, 6)
    element("Przewód", punkty, pasy(n, len(tor)), kolor)


def obejma(p, r, os=PION):
    """Opaska z kontrastowym wkładem."""
    walec(p, 1.06*r, .42*r, CIEMNY, os, 24, 0)
    walec(p, 1.1*r, .28*r, JASNY, os, 24, .001)


def wiazka(trasa, r, opaski):
    """Przewód w osłonie z opaskami na prostych odcinkach."""
    rura(trasa, r, "#302E2B", 10, False, 4)
    for p, os in opaski:
        walec(p, 1.23*r, 1.6*r, BRAZ, os, 12, 0)


def czujnik(p, os, r=.025):
    """Króciec pomiarowy z izolatorem i gwintowaną końcówką."""
    for h, promien, kolor, n in ((0, 1, STAL, 6), (.8, .72, BRAZ, 20),
                                 (1.6, .54, CIEMNY, 16)):
        walec(Vector(p) + h*r*Vector(os), r*promien, r, kolor, os, n, .001)


def zawor(p, os, r):
    """Korpus zaworu i pokrywa rewizyjna."""
    walec(p, r, 1.6*r, CIEMNY, os, faza=.012)
    kolnierz(Vector(p) + .73*r*Vector(os), 1.15*r, os, 8)
    koniec = Vector(p) + .96*r*Vector(os)
    walec(koniec, .67*r, .21*r, CIEMNY, os)
    walec(koniec + .11*r*Vector(os), .46*r, .12*r, STAL, os, 6, .001)
    pierscien(koniec + .1*r*Vector(os), .58*r, .04*r, JASNY, os, 28)


def przegub(z, r):
    """Gniazdo kuliste i pierścień przenoszący ciąg."""
    tocz("Przegub", (0, 0, z), [(r*.64, -.34), (r*.85, -.22),
         (r*.88, -.16), (r*.82, -.1), (r, -.05), (r, 0)], STAL, 64,
         faza=.006)
    kolnierz((0, 0, z-.054), r*1.14, (0, 0, -1), 20)
    walec((0, 0, z-.012), r*1.06, .024, JASNY, faza=.003)
    pierscien((0, 0, z-.12), r*.84, .018, CIEMNY, n=64)


def ucho(p, os, r):
    """Para uszu siłownika ze wspólnym sworzniem."""
    for znak in (-1, 1):
        walec(Vector(p) + znak*.6*r*Vector(os), r, .48*r, STAL, os, 24,
              .004, "Ucho")
    walec(p, .46*r, 2*r, CIEMNY, os, 24, .003, "Sworzeń")
