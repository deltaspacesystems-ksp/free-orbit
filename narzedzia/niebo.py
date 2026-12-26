"""Niebo gry z map NASA SVS "Deep Star Maps 2020".

  python -I niebo.py hiptyc_2020_16k.exr milkyway_2020_4k.exr niebo.sky

Mapy: https://svs.gsfc.nasa.gov/4851 (NASA/Goddard Space Flight Center
Scientific Visualization Studio; gwiazdy z Hipparcos-2, Tycho-2 i Gaia DR2).

Z pierwszej mapy powstaje spis gwiazd, żeby były ostre w każdym powiększeniu,
a z drugiej rozmyta Droga Mleczna. Obie są w układzie gry: ekliptyka to
płaszczyzna XY, biegun północny -Z, +Y to punkt równonocy wiosennej, a +X
leży 90 stopni dalej w stronę obiegu Ziemi (J2000).

Plik .sky, wszystko little-endian i spakowane Brotli:
  FSKY, wersja u8, bok siatki gwiazd u16, warstwy u8, bok obrazu u16
  gwiazdy  warstwy x bok x bok x 4 liczby u16: miejsce w komórce (x, y),
           jasność i barwa
  obraz    bok x bok x 4 bajty: pierwiastek z RGB i 255
"""
import struct
import sys
import zlib

import brotli
import numpy as np
from scipy.ndimage import (
    center_of_mass, label, map_coordinates, maximum_filter)

VERSION = 1
CELLS, LAYERS = 512, 3          # jak w StarMap.cs
IMAGE = 2048
MARGIN = 0.25                   # o tyle komórki gwiazda wystaje do sąsiada
FAINTEST = 7.6                  # wielkość gwiazdowa, słabszych nie ma
OBLIQUITY = np.radians(23.4392911)      # J2000


def read_exr(path):
    """RGB float32 z pliku OpenEXR z liniami half i kompresją ZIP."""
    data = open(path, "rb").read()
    if data[:4] != b"\x76\x2f\x31\x01":
        raise SystemExit(f"{path}: to nie EXR")
    at, fields = 8, {}
    while data[at]:
        name = data.index(0, at)
        kind = data.index(0, name + 1)
        size = struct.unpack_from("<I", data, kind + 1)[0]
        fields[data[at:name].decode()] = data[kind + 5:kind + 5 + size]
        at = kind + 5 + size
    if fields["compression"] != b"\x03":
        raise SystemExit(f"{path}: umiem tylko kompresję ZIP")
    left, top, right, bottom = struct.unpack("<4i", fields["dataWindow"])
    width, height = right - left + 1, bottom - top + 1
    blocks = (height + 15) // 16
    offsets = struct.unpack_from(f"<{blocks}Q", data, at + 1)
    image = np.empty((height, width, 3), np.float32)
    for offset in offsets:
        row, size = struct.unpack_from("<2i", data, offset)
        row -= top
        rows = min(16, height - row)
        raw = rows * width * 6
        packed = data[offset + 8:offset + 8 + size]
        if size == raw:
            plain = np.frombuffer(packed, np.uint8)
        else:
            steps = np.frombuffer(zlib.decompress(packed), np.uint8)
            total = np.cumsum(steps.astype(np.int64)
                              - np.r_[0, np.full(raw - 1, 128)])
            total = (total & 255).astype(np.uint8)
            plain = np.empty(raw, np.uint8)
            plain[::2] = total[:(raw + 1) // 2]
            plain[1::2] = total[(raw + 1) // 2:]
        # Kanały leżą w kolejności alfabetycznej: B, G, R.
        half = plain.view("<f2").reshape(rows, 3, width)
        image[row:row + rows] = half.transpose(0, 2, 1)[:, :, ::-1]
    return image


# Rektascensja, deklinacja i wielkość gwiazdowa.
BRIGHTEST = [
    (101.287, -16.716, -1.46), (95.988, -52.696, -0.74),    # Syriusz, Kanopus
    (219.90, -60.835, -0.27), (213.915, 19.182, -0.05),     # Rigil K., Arktur
    (279.235, 38.784, 0.03), (79.172, 45.998, 0.08),        # Wega, Kapella
]


def equatorial_from(ra, dec):
    a, d = np.radians([ra, dec])
    return np.array(
        [np.cos(d) * np.cos(a), np.cos(d) * np.sin(a), np.sin(d)])


def equatorial(row, column, height, width):
    """Kierunek w układzie równikowym; rektascensja rośnie w lewo."""
    dec = np.pi * (0.5 - (row + 0.5) / height)
    ra = -2 * np.pi * ((column + 0.5) / width - 0.5)
    return np.stack([np.cos(dec) * np.cos(ra), np.cos(dec) * np.sin(ra),
                     np.sin(dec)], -1)


# Kolumny: równikowe X, Y, Z zapisane w układzie gry.
def game_axes():
    c, s = np.cos(OBLIQUITY), np.sin(OBLIQUITY)
    ecliptic = np.array([[1, 0, 0], [0, c, s], [0, -s, c]])
    return np.array([[0, 1, 0], [1, 0, 0], [0, 0, -1]]) @ ecliptic


def octahedral(d):
    """Kierunek na kwadrat 0..1, jak octahedral w stars.glsl."""
    p = d / np.abs(d).sum(-1, keepdims=True)
    folded = (1 - np.abs(p[..., 1::-1])) * np.where(p[..., :2] >= 0, 1, -1)
    return np.where(p[..., 2:] < 0, folded, p[..., :2]) * 0.5 + 0.5


def from_octahedral(uv):
    p = uv * 2 - 1
    z = 1 - np.abs(p).sum(-1)
    folded = (1 - np.abs(p[..., ::-1])) * np.where(p >= 0, 1, -1)
    d = np.concatenate([np.where(z[..., None] < 0, folded, p),
                        z[..., None]], -1)
    return d / np.linalg.norm(d, axis=-1, keepdims=True)


def magnitudes(flux):
    """Wielkości gwiazdowe ze strumienia kropki.

    Mapa przepala jasne gwiazdy, więc skala jest zmierzona na znanych, od
    HD 209458 (7,65) przez 51 Peg, Megrez i Betelgezę po Syriusza.
    """
    known = [(0.388, 7.65), (4.65, 5.49), (6.96, 4.80), (10.1, 4.45),
             (12.5, 4.0), (17.4, 3.31), (29.2, 2.23), (35.9, 1.82),
             (48.6, 1.36), (60.8, 0.98), (83.7, 0.5), (109, 0.13),
             (118, -0.7), (125, -1.46)]
    levels, values = zip(*known)
    faint = 7.65 - 2.5 * np.log10(np.maximum(flux, 1e-6) / 0.388)
    return np.where(flux < 0.388, faint,
                    np.interp(np.log(flux), np.log(levels), values))


def find_stars(image):
    """Kierunki równikowe, wielkości i barwy z mapy kropek."""
    height, width = image.shape[:2]
    light = image.sum(-1)
    peak = (light == maximum_filter(light, 5, mode=("nearest", "wrap"))) \
        & (light > 0.05)
    # Przepalona gwiazda ma na środku plamę równych punktów.
    marks, count = label(peak, np.ones((3, 3)))
    spots = np.round(center_of_mass(
        peak, marks, np.arange(1, count + 1))).astype(int)
    spots = spots[(spots[:, 0] > 7) & (spots[:, 0] < height - 8)]
    rows, columns = spots.T
    # Słaba kropka jest mała, a szersze okno złapałoby jej sąsiadów.
    bright = light[rows, columns] > 2.4
    flux = np.zeros((len(rows), 3))
    middle = np.zeros((len(rows), 2))
    for dy in range(-6, 7):
        for dx in range(-6, 7):
            inside = bright | (max(abs(dy), abs(dx)) <= 2)
            color = image[rows + dy, (columns + dx) % width] \
                * inside[:, None]
            flux += color
            middle += color.sum(-1, keepdims=True) * [dy, dx]
    middle /= flux.sum(-1, keepdims=True)
    # Blisko biegunów kropka jest rozciągnięta wzdłuż wiersza.
    shrink = np.cos(np.pi * (0.5 - (rows + 0.5) / height))
    # Barwę widać tylko na nieprzepalonym brzegu, czyli w całej sumie.
    hue = np.clip(0.5 + 0.3 * np.log2(
        (flux[:, 2] + 1e-9) / (flux[:, 0] + 1e-9)), 0, 1)
    total = flux.sum(-1) * shrink
    # Przy samym biegunie kropka nie mieści się w oknie, więc jej pole
    # wychodzi z wysokości, jak dla koła.
    tall = sum(light[rows + dy, columns] for dy in range(-6, 7))
    total = np.where(shrink < 0.25, np.pi / 12 * tall ** 2, total)
    return (equatorial(rows + middle[:, 0], columns + middle[:, 1], height,
                       width), magnitudes(total), hue)


def main(stars_path, milky_path, out_path):
    directions, magnitude, hue = find_stars(read_exr(stars_path))
    # Kropki najjaśniejszych gwiazd są za bardzo przepalone, a podwójne się
    # zlewają, więc tu wielkości są z katalogu.
    for ra, dec, real in BRIGHTEST:
        near = directions @ equatorial_from(ra, dec) \
            > np.cos(np.radians(0.3))
        spots = np.nonzero(near)[0]
        magnitude[spots[np.argmin(magnitude[spots])]] = real
    order = np.argsort(magnitude)
    directions, magnitude, hue = \
        directions[order], magnitude[order], hue[order]
    for name, ra, dec in (("Syriusz", 101.287, -16.716),
                          ("Kanopus", 95.988, -52.696),
                          ("Wega", 279.235, 38.784),
                          ("Polarna", 37.95, 89.264)):
        want = equatorial_from(ra, dec)
        near = directions @ want > np.cos(np.radians(0.5))
        best = np.nonzero(near)[0][:1]
        print(name, "wielkość", magnitude[best], "błąd, stopnie", np.degrees(
            np.arccos(np.clip(directions[best] @ want, -1, 1))))
    for limit in (2, 4, 6.5, FAINTEST):
        print(f"jaśniejszych niż {limit}: {(magnitude < limit).sum()}")

    keep = magnitude < FAINTEST
    place = octahedral(directions[keep] @ game_axes().T) * CELLS
    magnitude, hue = magnitude[keep], hue[keep]     # 0 czerwona, 1 niebieska
    grid = np.zeros((LAYERS, CELLS, CELLS, 4), np.uint16)
    used = np.zeros((CELLS, CELLS), int)
    lost = 0
    for (x, y), m, h in zip(place, magnitude, hue):
        for cx in {int(x - MARGIN), int(x + MARGIN)}:
            for cy in {int(y - MARGIN), int(y + MARGIN)}:
                if not (0 <= cx < CELLS and 0 <= cy < CELLS):
                    continue
                layer = used[cy, cx]
                if layer == LAYERS:
                    lost += 1
                    continue
                used[cy, cx] += 1
                inside = [(x - cx + MARGIN) / (1 + 2 * MARGIN),
                          (y - cy + MARGIN) / (1 + 2 * MARGIN)]
                values = [*inside, (FAINTEST - m) / 10, h]
                grid[layer, cy, cx] = np.round(np.clip(values, 0, 1) * 65535)
    print("barwy", np.percentile(hue, [5, 25, 50, 75, 95]))
    print("gwiazd", len(place), "miejsc zabrakło", lost)

    milky = read_exr(milky_path)
    height, width = milky.shape[:2]
    corner = (np.arange(IMAGE) + 0.5) / IMAGE
    uv = np.stack(np.meshgrid(corner, corner), -1)
    d = from_octahedral(uv) @ game_axes()
    row = (0.5 - np.arcsin(np.clip(d[..., 2], -1, 1)) / np.pi) * height - 0.5
    column = (0.5 - np.arctan2(d[..., 1], d[..., 0]) / (2 * np.pi)) \
        * width - 0.5
    image = np.stack([map_coordinates(
        milky[..., c], [row, column], order=1, mode="grid-wrap")
        for c in range(3)], -1)
    brightest = np.percentile(image.max(-1), 99.95)
    print("Droga Mleczna, najjaśniej", brightest)
    root = np.sqrt(np.clip(image / brightest, 0, 1)) * 255
    # Losowe zaokrąglenie zamiast schodków na ciemnym tle.
    noise = np.random.default_rng(1).random(root.shape)
    pixels = np.full((IMAGE, IMAGE, 4), 255, np.uint8)
    pixels[..., :3] = np.floor(np.minimum(root + noise, 255))
    header = b"FSKY" + struct.pack("<BHBH", VERSION, CELLS, LAYERS, IMAGE)
    body = grid.astype("<u2").tobytes() + pixels.tobytes()
    packed = header + brotli.compress(body, quality=9, lgwin=24)
    open(out_path, "wb").write(packed)
    print("plik", len(packed) // 1024, "KB")


if __name__ == "__main__":
    main(*sys.argv[1:])
