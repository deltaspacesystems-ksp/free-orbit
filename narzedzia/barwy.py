"""Prawdziwe barwy planet i księżyców, policzone z pomiarów odbitego światła.

Większość map w grze to zdjęcia czarno-białe albo zrobione przez filtry,
których oko nie ma. Tu z części światła odbitej w kilku długościach fali
wychodzi średnia barwa ciała, jaką zobaczyłoby oko w świetle Słońca. Biel to
kartka, która odbija wszystko.

  barwy.py            wypisuje barwy wszystkich ciał
"""
import numpy as np

WAVES = np.arange(390.0, 721.0, 5.0)            # nm

# Środki filtrów U, B, g', V, r', Rc i R, nm. Dwa zestawy filtrów razem, bo
# w czerwieni pojedyncze pomiary różnią się o kilkanaście procent.
FILTERS = (366, 438, 469, 545, 617, 641, 700)
SUN_BV = 0.65                                   # Mallama i in. 2017, tabela 6

# Ile światła odbija tarcza: Mallama, Krobusek i Pavlov 2017, tabela 7.
PLANETS = {
    "merkury": (0.087, 0.105, 0.130, 0.142, 0.169, 0.158, 0.172),
    "wenus":   (0.348, 0.658, 0.664, 0.689, 0.712, 0.658, 0.708),
    "mars":    (0.060, 0.088, 0.111, 0.170, 0.245, 0.250, 0.288),
    "jowisz":  (0.358, 0.443, 0.509, 0.538, 0.575, 0.513, 0.495),
    "saturn":  (0.203, 0.339, 0.436, 0.499, 0.618, 0.646, 0.568),
    "uran":    (0.502, 0.561, 0.559, 0.488, 0.355, 0.264, 0.202),
    "neptun":  (0.578, 0.562, 0.533, 0.442, 0.307, 0.226, 0.181),
}

# Długości fali (nm) i odbicie w nich, z różnych sond.
MEASURED = {
    # Cassini ISS, arXiv 2009.05467, tabela 5.
    "io":        ((420, 569, 647, 752), (0.341, 0.621, 0.670, 0.757)),
    "europa":    ((420, 569, 647, 752), (0.554, 0.661, 0.671, 0.742)),
    "ganimedes": ((420, 569, 647, 752), (0.370, 0.428, 0.433, 0.451)),
    "kallisto":  ((420, 569, 647), (0.149, 0.183, 0.183)),
    # Mars Express HRSC, arXiv 2403.12156, tabela 3.
    "fobos":     ((444, 538, 748), (0.0611, 0.0683, 0.0702)),
    # Wyliczone tak, żeby zgadzały się B-V i barwa z arXiv 2508.13368.
    "tytan":     ((438, 545, 640, 700), (0.130, 0.232, 0.305, 0.315)),
    # Buratti i in. 2003.
    "pluton":    ((438, 545, 700), (0.44, 0.52, 0.58)),
}

# Wskaźnik B-V i odbicie w zieleni. Księżyce Saturna: Pace 1971, JPL,
# i Cassini VIMS, arXiv 2111.15541; planetoidy: baza JPL; Tryton: HST;
# Charon: Buie i in.
INDEXED = {
    "ksiezyc":   (0.92, 0.12),
    "enceladus": (0.62, 0.89),
    "tetyda":    (0.73, 0.74),
    "dione":     (0.71, 0.65),
    "rea":       (0.76, 0.60),
    "japet":     (0.71, 0.25),
    "tryton":    (0.70, 0.72),
    "charon":    (0.71, 0.37),
    "westa":     (0.782, 0.42),
    "ceres":     (0.713, 0.090),
    "bennu":     (0.64, 0.044),
}
# shortcut: czerwieni tych ciał nie mam zmierzonej, więc rośnie tak jak na
# Ganimedesie i Fobosie: 0,3 tego, co między błękitem a zielenią.
RED_SHARE = 0.3
# Gra naświetla obraz pod ciemną Ziemię i skały. Jaśniejsze ciała wyszłyby
# białe, więc dostają mniej światła, jak na zdjęciach sond. Barwa zostaje.
BRIGHTEST = 0.24


def bell(waves, center, left, right):
    """Dzwon o innej szerokości z każdej strony, jak w pracy Wymana."""
    width = np.where(waves < center, left, right)
    return np.exp(-0.5 * ((waves - center) * width) ** 2)


def eye(waves):
    """Czułość oka CIE 1931 w przybliżeniu Wymana, Sloana i Shirleya 2013."""
    return np.stack([
        0.362 * bell(waves, 442.0, 0.0624, 0.0374)
        + 1.056 * bell(waves, 599.8, 0.0264, 0.0323)
        - 0.065 * bell(waves, 501.1, 0.0490, 0.0382),
        0.821 * bell(waves, 568.8, 0.0213, 0.0247)
        + 0.286 * bell(waves, 530.9, 0.0613, 0.0322),
        1.217 * bell(waves, 437.0, 0.0845, 0.0278)
        + 0.681 * bell(waves, 459.0, 0.0385, 0.0725),
    ])


def sunlight(waves):
    """Widmo Słońca jako ciała doskonale czarnego, 5772 K; skala dowolna."""
    return waves ** -5.0 / np.expm1(1.4388e7 / (waves * 5772.0))


def spectrum(name):
    """Długości fali i odbicie, z których liczymy barwę ciała."""
    if name in PLANETS:
        return FILTERS, PLANETS[name]
    if name in MEASURED:
        return MEASURED[name]
    index, green = INDEXED[name]
    blue = 10 ** (-0.4 * (index - SUN_BV))
    return (438, 545, 700), (
        green * blue, green, green * blue ** -RED_SHARE)


def linear_color(waves, reflected):
    """Czerwień, zieleń i błękit sRGB w świetle liniowym; 1 = biała kartka."""
    seen = eye(WAVES) * sunlight(WAVES)
    # Biel Słońca przechodzi w biel ekranu, tak jak przyzwyczaja się oko.
    xyz = (seen * np.interp(WAVES, waves, reflected)).sum(1) / seen.sum(1)
    xyz = xyz * (0.9505, 1.0, 1.0890)
    return np.array([
        [3.2406, -1.5372, -0.4986],
        [-0.9689, 1.8758, 0.0415],
        [0.0557, -0.2040, 1.0570],
    ]) @ xyz


def color(name):
    """Średnia barwa ciała w świetle liniowym."""
    linear = linear_color(*spectrum(name))
    return linear * min(1, BRIGHTEST / linear.max())


def code(linear):
    srgb = np.where(
        linear <= 0.0031308, linear * 12.92,
        1.055 * linear ** (1 / 2.4) - 0.055)
    return "#%02X%02X%02X" % tuple(np.rint(srgb * 255).astype(int))


if __name__ == "__main__":
    white = linear_color((400, 700), (1, 1))
    assert np.allclose(white, 1, atol=0.01), white
    for body in [*PLANETS, *MEASURED, *INDEXED]:
        print(f"{body:10} {code(color(body))}")
