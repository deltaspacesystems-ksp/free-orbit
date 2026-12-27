"""Silniki na paliwo ciekłe, złożone tak jak prawdziwe.

Komora z wtryskiwaczem i przegubem stoi na osi, po bokach pracują dwie
pompy, a rury prowadzą zawsze od króćca do króćca. Kąty są w stopniach wokół
osi, a miejsca nad gardzielą w jednostkach u, czyli w skali osprzętu.
"""
import numpy as np

from bryla import *
from detale import *

INCONEL, ODLEW, ZLOTO = "#8B8073", "#8E8F8D", "#B08D45"
PARA = (("#2F5D9A", "#A8442A"), ("#B08D45", "#2F5D9A"))


def miejsce(kat, r, y):
    t = np.radians(kat)
    return np.array([np.sin(t) * r, y, np.cos(t) * r])


def na_osi(mesh, point, axis):
    """Ustawia bryłę wzdłuż +Y tak, żeby stała w punkcie i szła wzdłuż osi."""
    axis = np.asarray(axis, float) / np.linalg.norm(axis)
    side = np.cross(axis, [0, 0, 1] if abs(axis[2]) < 0.9 else [1, 0, 0])
    side /= np.linalg.norm(side)
    return mesh.przeksztalc(
        np.stack([side, axis, np.cross(side, axis)], 1), point)


def nakretki(r, y, ile, size, color="#7F8286"):
    """Śruby na kołnierzu, łbem w górę: prostsze niż sruby(), bo setki."""
    nut = tocz([(size, 0), (size, 1.1 * size), (0, 1.3 * size)], STAL, color,
               6, zalamanie=20)
    return nut.przesun(0, y, r).wokol(ile)


def kolnierz_rury(r, color=STALOWY, ile=8):
    """Dwa skręcone krążki wokół rury o promieniu r, środek w y = 0."""
    half = tocz([(r, 0.03 * r), (1.5 * r, 0.03 * r), (1.5 * r, 0.3 * r),
                 (1.12 * r, 0.34 * r), (r, 0.6 * r)], STAL, color, 24)
    top = half + nakretki(1.32 * r, 0.3 * r, ile, 0.1 * r)
    return top + top.obroc("x", 180)


def rurociag(a, da, b, db, r, material=STAL, color=STALOWY, zawor_na=None,
             kolor_zaworu=ZLOTO, dlugo=0.45):
    """Gięta rura między króćcami; da i db to kierunki, w które patrzą."""
    a, b = np.asarray(a, float), np.asarray(b, float)
    da = np.asarray(da, float) / np.linalg.norm(da)
    db = np.asarray(db, float) / np.linalg.norm(db)
    reach = max(dlugo * np.linalg.norm(b - a), 2.2 * r)
    t = np.linspace(0, 1, 27)[:, None]
    path = ((1 - t) ** 3 * a + 3 * (1 - t) ** 2 * t * (a + da * reach)
            + 3 * (1 - t) * t ** 2 * (b + db * reach) + t ** 3 * b)
    result = rura(path, r, material, color, boki=22)
    result += na_osi(kolnierz_rury(r), a + da * 0.5 * r, da)
    result += na_osi(kolnierz_rury(r), b + db * 0.5 * r, db)
    if zawor_na:
        i = int(zawor_na * 26)
        result += na_osi(
            zawor(r, kolor_zaworu), path[i], path[i + 1] - path[i - 1])
    return result


def zawor(r, color):
    """Zawór kulowy z siłownikiem, wzdłuż +Y, środek w zerze."""
    body = tocz([(1.05 * r, -1.5 * r), (1.5 * r, -0.95 * r),
                 (1.62 * r, 0), (1.5 * r, 0.95 * r), (1.05 * r, 1.5 * r)],
                STAL, ODLEW, 30, zalamanie=50)
    for y in (-1.6 * r, 1.6 * r):
        body += kolnierz_rury(r).przesun(0, y, 0)
    drive = tocz([(0.7 * r, 0), (0.7 * r, 0.5 * r), (0.95 * r, 0.55 * r),
                  (0.95 * r, 1.9 * r), (0.8 * r, 2.05 * r),
                  (0.35 * r, 2.1 * r), (0.35 * r, 2.5 * r),
                  (0, 2.5 * r)], ALUMINIUM, color, 26)
    drive += nakretki(0.8 * r, 2.0 * r, 6, 0.09 * r)
    return body + drive.obroc("x", 90).przesun(0, 0, 1.3 * r)


def pompa(r, h, kat, strona, color=ODLEW):
    """Turbopompa stojąca na y = 0: turbina na dole, wirnik wyżej.

    Zwraca bryłę i króciec tłoczny (miejsce, kierunek, promień). kat to
    miejsce króćca na obwodzie, strona (1 albo -1) to kierunek obrotów.
    """
    turbine = tocz([(x * r, y * h) for x, y in (
        (0.42, 0), (0.58, 0), (0.58, 0.035), (0.47, 0.05), (0.5, 0.1),
        (0.74, 0.15), (0.86, 0.2), (0.87, 0.33), (0.98, 0.34),
        (0.98, 0.365))], STAL, INCONEL, 44, zalamanie=40)
    body = tocz([(x * r, y * h) for x, y in (
        (0.98, 0.37), (0.98, 0.395), (0.74, 0.41), (0.62, 0.46),
        (0.64, 0.5), (0.92, 0.53), (1.0, 0.57), (0.93, 0.62), (0.68, 0.67),
        (0.6, 0.74), (0.6, 0.77), (0.76, 0.775), (0.76, 0.825),
        (0.58, 0.83), (0.52, 0.89), (0.52, 0.95), (0.7, 0.955),
        (0.7, 1.0), (0.45, 1.0))], STAL, color, 44, zalamanie=40)
    rib = skrzynka((0.05 * r, 0.1 * h, 0.14 * r), STAL, color, 0.01 * r)
    result = turbine + body + rib.przesun(0, 0.45 * h, 0.72 * r).wokol(12)
    result += nakretki(0.9 * r, 0.395 * h, 20, 0.045 * r)
    result += nakretki(0.69 * r, 0.825 * h, 16, 0.04 * r)
    result += nakretki(0.9 * r, 0.34 * h, 20, 0.045 * r).przeksztalc(
        np.diag([1, -1, 1]), (0, 0.68 * h, 0))
    # Ślimacznica zbiera ciecz z wirnika i rozszerza się do wylotu.
    turns = np.radians(kat - strona * np.linspace(305, 0, 40))
    width = np.linspace(0.1, 0.33, 40) * r
    ring = 0.92 * r + 0.6 * width
    path = np.stack([np.sin(turns) * ring, np.full(40, 0.575 * h),
                     np.cos(turns) * ring], 1)
    t = np.radians(kat)
    way = strona * np.array([np.cos(t), 0, -np.sin(t)])
    path = np.concatenate([path, path[-1:] + way * 0.5 * r])
    result += rura(path, [*width, width[-1]], STAL, color, 20)
    # Czujniki i przewody smarowania.
    for turn in (40, 130, 250):
        plug = tocz([(0.07 * r, 0), (0.07 * r, 0.12 * r), (0.045 * r, 0.14
                     * r), (0.045 * r, 0.3 * r), (0, 0.3 * r)], STAL, ZLOTO,
                    12).obroc("x", 90)
        result += plug.przesun(0, 0.71 * h, 0.6 * r).obroc("y", kat + turn)
    return result, (path[-1], way, 0.33 * r)


def profil_dzwonu(gardlo, wylot, dlugosc, y):
    """Promień wewnętrzny dzwonu na wysokości y nad wylotem."""
    t = np.asarray(y) / dlugosc
    return gardlo + (wylot - gardlo) * (1 - 0.72 * t ** 1.75 - 0.28 * t)


def dzwon_silnika(gardlo, wylot, dlugosc, prozniowy, color):
    """Dzwon: u góry chłodzony paliwem, u dołu cienkie przedłużenie."""
    g = 0.022 * wylot
    y = np.linspace(0, dlugosc, 34)
    r = profil_dzwonu(gardlo, wylot, dlugosc, y)
    joint = 20 if prozniowy else 0
    result = tocz(list(zip(r + g, y))[joint:], DYSZA, color, 104)
    result += tocz(list(zip(r, y))[::-1], DYSZA, "#82786E", 104)
    if prozniowy:
        # Niob znosi żar bez chłodzenia, więc wystarcza cienka blacha.
        result += tocz(list(zip(r + 0.4 * g, y))[:joint + 1], DYSZA,
                       "#57524E", 104)
        bands = [(0.13, 0.5), (0.3, 0.5), (0.46, 0.5)]
        flange = tocz([(r[joint] + 1.3 * g, y[joint] - 1.6 * g),
                       (r[joint] + 3.2 * g, y[joint] - 1.6 * g),
                       (r[joint] + 3.2 * g, y[joint] + 1.2 * g),
                       (r[joint] + g, y[joint] + 1.8 * g)], STAL, STALOWY, 104)
        result += flange + nakretki(
            r[joint] + 2.3 * g, y[joint] + 1.2 * g, 60, 0.45 * g)
    else:
        bands = [(k, 1.0) for k in (0.12, 0.25, 0.39, 0.54, 0.7)]
        # Kolektor, w którym paliwo zawraca z rurek dzwonu.
        result += pierscien_rury(wylot + 1.6 * g, 1.6 * g, 1.7 * g, color)
    for share, size in bands:
        at = share * dlugosc
        s = size * g
        base = 0.4 * g + float(profil_dzwonu(
            gardlo, wylot, dlugosc, max(at - 1.4 * s, 0)))
        result += tocz([(base, at - 1.4 * s), (base + 1.9 * s, at - 1.1 * s),
                        (base + 2.3 * s, at), (base + 1.6 * s, at + 1.1 * s),
                        (base - 0.3 * s, at + 1.4 * s)], DYSZA, color, 104,
                       zalamanie=60)
    lip = tocz([(wylot, 0), (wylot + g, 0)], DYSZA, color, 104)
    cap = tocz([(gardlo * 1.02, dlugosc * 0.985), (0, dlugosc * 0.985)],
               DYSZA, "#15110E", 48)
    return result + lip + cap


def pierscien_rury(ring, y, r, color=STALOWY, material=STAL):
    """Rura zwinięta w pierścień wokół osi."""
    return tocz([(ring + r * np.cos(t), y + r * np.sin(t))
                 for t in np.linspace(-np.pi, np.pi, 21)], material, color,
                72, zalamanie=60)


def przegub(low, high, u):
    """Krzyżak, na którym silnik się wychyla, i stożek niosący ciąg."""
    result = 0
    for level, turn, flip in ((low + 0.045 * u, 0, 1), (low + 0.115 * u, 90,
                                                        -1)):
        ear = wytlocz(
            [(-0.07, -0.05), (0.07, -0.05), (0.045, 0.05), (-0.045, 0.05)],
            0.03, STAL, ODLEW, 0.004).skaluj(u, flip * u, u)
        pair = ear.przesun(0, 0, 0.075 * u) + ear.przesun(0, 0, -0.075 * u)
        pin = walec(0.026 * u, 0.24 * u, STAL, "#D9DBDD", 0.005 * u, 24)
        pair += pin.obroc("x", 90).przesun(0, 0.012 * flip * u, -0.12 * u)
        result += pair.przesun(0, level, 0).obroc("y", turn)
    result += skrzynka((0.11 * u, 0.1 * u, 0.11 * u), STAL, "#6F7275",
                       0.012 * u).przesun(0, low + 0.08 * u, 0)
    base = low + 0.16 * u
    result += tocz([(0, base), (0.13 * u, base), (0.13 * u, base + 0.03 * u),
                    (0.08 * u, base + 0.05 * u),
                    (0.2 * u, max(high - 0.02 * u, base + 0.07 * u)),
                    (0.2 * u, high)], STAL, ODLEW, 44)
    return result + nakretki(0.108 * u, base + 0.03 * u, 12, 0.009 * u)


def silnik(wylot, wysokosc, gardlo_udzial=0.17, dzwon=0.5,
           kolor_dyszy="#7A756E", seed=1, cykl="otwarty"):
    """Silnik ciekły: wylot na y = 0, mocowanie na y = wysokosc.

    cykl: "otwarty" wyrzuca spaliny turbiny rurą obok dzwonu, "zamkniety"
    dopala je w komorze, "cisnieniowy" nie ma pomp.
    """
    gardlo, bell = wylot * gardlo_udzial, wysokosc * dzwon
    u = min(1.2 * wylot, (wysokosc - bell) / 1.22)
    top = lambda y: bell + y * u
    bend = lambda y: float(profil_dzwonu(gardlo, wylot, bell, y)) \
        + 0.03 * wylot
    closed = cykl == "zamkniety"
    paint = PARA[seed % 2]
    vacuum = gardlo_udzial < 0.13
    result = dzwon_silnika(gardlo, wylot, bell, vacuum, kolor_dyszy)

    # Komora: zwężenie, ścianka z obręczami, głowica i kopuła tlenu.
    rc = max(1.75 * gardlo, 0.2 * u)
    neck = gardlo + 0.02 * wylot
    curve = [(neck + (rc - neck) * (0.5 - 0.5 * np.cos(np.pi * t)),
              top(-0.02 + 0.3 * t)) for t in np.linspace(0, 1, 12)]
    result += tocz(curve + [(rc, top(0.5))], STAL,
                   INCONEL if closed else "#A9A59E", 64)
    for y in (0.32, 0.38, 0.44):
        result += tocz([(rc - 0.002, top(y)), (rc + 0.014 * u, top(y + 0.006)),
                        (rc + 0.014 * u, top(y + 0.02)),
                        (rc - 0.002, top(y + 0.026))], STAL, STALOWY, 56)
    wide = 1.36 * rc
    for y in (0.5, 0.545):
        result += tocz([(rc, top(y)), (wide, top(y)), (wide, top(y + 0.036)),
                        (rc, top(y + 0.036))], STAL, STALOWY, 64)
    result += nakretki(0.5 * (rc + wide) + 0.02 * rc, top(0.581), 28,
                       0.016 * u)
    result += tocz([(1.12 * rc * np.cos(t), top(0.58 + 0.15 * np.sin(t)))
                    for t in np.linspace(0, 1.35, 12)]
                   + [(0.09 * u, top(0.735)), (0.09 * u, top(0.79)),
                      (0, top(0.79))], STAL, ODLEW, 56)
    # Kolektory: paliwo do dzwonu i, nad komorą, do głowicy.
    collar = bell - 0.09 * u
    ring = bend(collar) + 0.045 * u
    result += pierscien_rury(ring, collar, 0.055 * u)
    result += pierscien_rury(rc + 0.035 * u, top(0.47), 0.045 * u,
                             INCONEL if closed else STALOWY,
                             STAL)
    result += przegub(top(0.78), wysokosc, u)

    # Rama: rury od przegubu do kadłuba.
    for turn in (65, 155, 245, 335):
        low, high = miejsce(turn, 0.12 * u, top(0.96)), miejsce(
            turn, 0.66 * u, wysokosc - 0.02 * u)
        result += rura([low, high], 0.028 * u, ALUMINIUM, "#C3C5C7", 18)
        result += kula(0.042 * u, STAL, ODLEW, 18).przesun(*high)
    # Dwa siłowniki pod kątem prostym wychylają cały silnik.
    for turn in (65, 155):
        low = miejsce(turn, rc + 0.06 * u, top(0.2))
        high = miejsce(turn, 0.62 * u, top(1.02))
        way = (high - low) / np.linalg.norm(high - low)
        reach = np.linalg.norm(high - low)
        jack = tocz([(x * u, y * reach) for x, y in (
            (0, 0), (0.022, 0), (0.022, 0.38), (0.05, 0.39), (0.05, 0.43),
            (0.042, 0.44), (0.042, 0.86), (0.052, 0.87), (0.052, 0.92),
            (0.025, 0.94), (0.025, 1), (0, 1))], STAL, "#6A6D71", 26)
        result += na_osi(jack, low, way)
        result += skrzynka((0.05 * u, 0.12 * u, 0.05 * u), ALUMINIUM,
                           paint[0], 0.008 * u).przesun(
            *(low + way * 0.66 * reach + miejsce(turn, 0.055 * u, 0)))
        for end in (low, high):
            result += kula(0.035 * u, STAL, "#D9DBDD", 18).przesun(*end)
        result += skrzynka((0.05 * u, 0.09 * u, 0.12 * u), STAL, ODLEW,
                           0.006 * u).przesun(0, top(0.2), rc + 0.02 * u
                                              ).obroc("y", turn)

    dome = miejsce(248, 1.08 * rc, top(0.63)), miejsce(248, 1, 0.35)
    inlet = miejsce(325, ring + 0.03 * u, collar), miejsce(325, 1, 0.3)
    if cykl == "cisnieniowy":
        for turn, (spot, way), color in ((20, inlet, paint[0]),
                                         (200, dome, paint[1])):
            result += rurociag(
                miejsce(turn, 0.42 * u, wysokosc), (0, -1, 0), spot, way,
                0.045 * u, zawor_na=0.42, kolor_zaworu=color)
    else:
        result += osprzet_pomp(u, top, wysokosc, dome, inlet, bend, bell,
                               rc, closed, paint)

    # Sterownik na wsporniku, z wtyczkami, i wiązki kabli.
    box = skrzynka((0.24 * u, 0.2 * u, 0.1 * u), ALUMINIUM, "#34373B",
                   0.012 * u)
    for x in (-0.07, 0, 0.07):
        plug = walec(0.02 * u, 0.05 * u, STAL, ZLOTO, 0.004 * u, 20)
        box += plug.przesun(x * u, 0.1 * u, 0.01 * u)
    for y in (-0.05, 0, 0.05):
        box += skrzynka((0.2 * u, 0.012 * u, 0.02 * u), ALUMINIUM, "#4A4E53",
                        0.003 * u).przesun(0, y * u, 0.055 * u)
    result += box.przesun(0, top(0.24), rc + 0.16 * u).obroc("y", 110)
    random = np.random.default_rng(seed)
    for i in range(12):
        one, two = random.uniform(80, 330, 2)
        size = 0.011 if i < 6 else 0.007
        a = miejsce(one, rc + 0.015 * u, top(random.choice([0.35, 0.45])))
        b = miejsce(two, bend(bell - 0.2 * u) if i % 3 == 0 else rc,
                    bell - 0.2 * u if i % 3 == 0 else top(0.56))
        t = np.linspace(0, 1, 22)[:, None]
        out_a, out_b = miejsce(one, 0.3 * u, 0), miejsce(two, 0.3 * u, 0)
        path = ((1 - t) ** 3 * a + 3 * (1 - t) ** 2 * t * (a + out_a)
                + 3 * (1 - t) * t ** 2 * (b + out_b) + t ** 3 * b)
        result += rura(path, size * u, STAL if i < 6 else GUMA,
                       ("#C9CBCD", "#C9CBCD", MIEDZ, "#1B1C1E")[i % 4]
                       if i < 6 else "#1B1C1E", 8)
    return result


def osprzet_pomp(u, top, ceiling, dome, inlet, bend, bell, rc, closed,
                 paint):
    """Pompy paliwa i tlenu, ich zasilanie, turbina i spaliny."""
    fuel_r, ox_r = 0.18 * u, 0.155 * u
    fuel_at = miejsce(20, 0.6 * u, top(-0.14))
    ox_at = miejsce(200, 0.55 * u, top(0.0))
    fuel, (fuel_out, fuel_way, size) = pompa(fuel_r, 0.96 * u, 20, -1)
    ox, (ox_out, ox_way, ox_size) = pompa(ox_r, 0.82 * u, 200, 1, "#9A9B98")
    result = fuel.przesun(*fuel_at) + ox.przesun(*ox_at)
    result += rurociag(fuel_out + fuel_at, fuel_way, *inlet, 0.85 * size,
                       zawor_na=0.5, kolor_zaworu=paint[0])
    result += rurociag(ox_out + ox_at, ox_way, *dome, 0.9 * ox_size,
                       zawor_na=0.45, kolor_zaworu=paint[1])
    # Zasilanie z góry przez mieszek, bo silnik się wychyla, a zbiornik nie.
    for at, high, r in ((fuel_at, 0.96 * u, 0.1 * u),
                        (ox_at, 0.82 * u, 0.09 * u)):
        low = at[1] + high
        x, z = at[0], at[2]
        if ceiling - low > 0.12 * u:
            steps = np.linspace(low + 0.03 * u, ceiling, 45)
            waves = r * (1 + 0.1 * (np.arange(45) % 2))
            waves[:4] = waves[-4:] = r
            result += rura([(x, y, z) for y in steps], waves, STAL, "#C4C6C9",
                           30)
        result += kolnierz_rury(r).przesun(x, low + 0.02 * u, z)

    # Komora, w której powstaje gaz dla obu turbin.
    burner = miejsce(290, 0.5 * u, top(0.1))
    result += (tocz(luk((0, 0), 0.075 * u, -90, 0, 6)
                    + luk((0, 0.2 * u), 0.075 * u, 0, 90, 6), STAL,
                    INCONEL, 32)
               + pierscien_rury(0.082 * u, 0.1 * u, 0.018 * u)
               + nakretki(0.05 * u, 0.255 * u, 8, 0.009 * u)).przesun(
                   *burner)
    side = lambda at, r, turn, y: (
        at + miejsce(turn, 0.86 * r, y), miejsce(turn, 1, 0))
    hot = 0.048 * u if closed else 0.034 * u
    result += rurociag(burner + (0, -0.07 * u, 0), (0, -1, 0),
                       *side(fuel_at, fuel_r, 320, 0.26 * u), hot, STAL,
                       INCONEL)
    result += rurociag(burner + (0, 0.27 * u, 0), (0, 1, 0),
                       *side(ox_at, ox_r, 260, 0.22 * u), hot, STAL,
                       INCONEL)
    if closed:
        # Gorący gaz z obu turbin wraca grubymi rurami do głowicy.
        for at, r, turn, to in ((fuel_at, fuel_r, 70, 45),
                                (ox_at, ox_r, 150, 175)):
            result += rurociag(
                at + (0, 0, 0), (0, -1, 0),
                miejsce(to, rc + 0.07 * u, top(0.47)), miejsce(to, 1, 0.25),
                0.075 * u, STAL, "#7C6F62", dlugo=0.6)
        return result
    # Spaliny turbiny uchodzą rurą wzdłuż dzwonu.
    end_y = 0.45 * bell
    end = miejsce(20, bend(end_y) + 0.1 * u, end_y)
    result += rurociag(fuel_at, (0, -1, 0), end, (0, 1, 0), 0.075 * u, STAL,
                       "#6B6057", dlugo=0.38)
    result += tocz([(0.075 * u, 0), (0.1 * u, -0.2 * u), (0.094 * u, -0.2
                    * u), (0.07 * u, 0)][::-1], DYSZA, "#5A5049", 32
                   ).przesun(*end)
    link = ox_at + (0, 0.0, 0)
    result += rurociag(link, (0, -1, 0), miejsce(200, bend(
        0.6 * bell) + 0.07 * u, 0.6 * bell), (0, 1, 0), 0.05 * u, STAL,
        "#6B6057", dlugo=0.38)
    return result
