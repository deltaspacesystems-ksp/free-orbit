"""Zamienia mapę planety w układzie szerokość-długość na mapę dla gry.

Wymaga Pythona 3 z pakietami numpy i Pillow. Przykłady, które dały mapy
gry podstawowej:

  mapy.py kolor    kolory.jpg    4096 ziemia.color
  mapy.py wysokosc wysokosci.tif 2048 ziemia.height --krok 1 --morze
  mapy.py swiatla  swiatla.jpg   1024 ziemia.lights --tlo 50
  mapy.py kolor    kolory.tif    1024 ksiezyc.color
  mapy.py wysokosc LDEM_64.IMG   2048 ksiezyc.height --krok 2 \
      --surowe 23040 11520 0.5 --od 0

Wynik to sześcian: sześć ścian w kolejności i układzie Vulkana. Na osiach
gry +Y to południk 0, +X to długość 90 na wschód, a -Z to biegun północny.
Układ pliku opisuje SurfaceMap.cs.
"""
import argparse
import struct
import zlib

import numpy as np
from PIL import Image

VERSION = 1
COLOR, HEIGHT, LIGHTS = 1, 2, 3     # jak MapKind w SurfaceMap.cs
SAMPLES = 3                         # próbek na bok teksela
ROWS_AT_ONCE = 256


def face_directions(face, s, t):
    """Kierunki od środka sześcianu dla miejsc -1..1 na ścianie."""
    one = np.ones_like(s)
    return {
        0: (one, -t, -s),
        1: (-one, -t, s),
        2: (s, one, t),
        3: (s, -one, -t),
        4: (s, -t, one),
        5: (-s, -t, -one),
    }[face]


def sample_face(source, face, size, left_longitude):
    """Jedna ściana: średnia z SAMPLES x SAMPLES próbek na teksel."""
    height, width = source.shape[:2]
    fine = size * SAMPLES
    line = (np.arange(fine, dtype=np.float32) + 0.5) / fine * 2 - 1
    result = np.empty((size, size) + source.shape[2:], np.float32)
    for top in range(0, size, ROWS_AT_ONCE):
        rows = line[top * SAMPLES:(top + ROWS_AT_ONCE) * SAMPLES]
        s, t = np.meshgrid(line, rows)
        x, y, z = face_directions(face, s, t)
        latitude = np.degrees(np.arctan2(-z, np.hypot(x, y)))
        longitude = np.degrees(np.arctan2(x, y))
        column = ((longitude - left_longitude) / 360 * width).astype(int)
        row = ((90 - latitude) / 180 * height).astype(int)
        picked = source[np.minimum(row, height - 1), column % width]
        blocks = picked.astype(np.float32).reshape(
            (-1, SAMPLES, size, SAMPLES) + source.shape[2:])
        result[top:top + ROWS_AT_ONCE] = blocks.mean(axis=(1, 3))
    return result


def halved(face):
    """Ściana o połowę mniejsza: średnia z kwadratów 2 x 2."""
    half = face.shape[0] // 2
    return face.reshape(half, 2, half, 2, -1).mean(axis=(1, 3))


def to_linear(srgb):
    return np.where(
        srgb <= 0.04045, srgb / 12.92, ((srgb + 0.055) / 1.055) ** 2.4)


def to_srgb(linear):
    return np.where(
        linear <= 0.0031308,
        linear * 12.92,
        1.055 * np.maximum(linear, 0) ** (1 / 2.4) - 0.055)


# --- Kompresja BC1: blok 4 x 4 to dwa kolory i 16 numerów z czwórki barw. ---

def expand(quantized):
    """Kolor 5-6-5 bitów w skali 0..255."""
    scale = np.array([255 / 31, 255 / 63, 255 / 31], np.float32)
    return quantized * scale


def quantize(color):
    scale = np.array([31 / 255, 63 / 255, 31 / 255], np.float32)
    limit = np.array([31, 63, 31], np.float32)
    return np.clip(np.rint(color * scale), 0, limit)


def best_pairs(levels):
    """Dla każdej wartości 0..255 para, której mieszanka 2:1 jest najbliżej.
    Dzięki niej jednolity ocean nie dostaje plam."""
    values = np.arange(levels) * 255 / (levels - 1)
    first, second = np.meshgrid(values, values, indexing="ij")
    mixed = (2 * first + second) / 3
    # Bliskie sobie pary są lepsze: karty różnie zaokrąglają mieszanki.
    penalty = np.abs(first - second) * 0.03
    pairs = [
        np.unravel_index(
            np.argmin(np.abs(mixed - value) + penalty), mixed.shape)
        for value in range(256)]
    return np.array(pairs, np.float32)


PAIRS = [best_pairs(32), best_pairs(64), best_pairs(32)]


def choose(blocks, first, second):
    """Najlepsze numery barw i błąd dla podanych kolorów końcowych."""
    a, b = expand(first)[:, None], expand(second)[:, None]
    palette = np.concatenate(
        [a, b, (2 * a + b) / 3, (a + 2 * b) / 3], axis=1)
    errors = ((blocks[:, :, None] - palette[:, None]) ** 2).sum(-1)
    picked = errors.argmin(-1)
    error = np.take_along_axis(errors, picked[..., None], -1).sum((1, 2))
    return picked, error


def spread_ends(blocks):
    """Kolory końcowe na osi największej zmienności bloku."""
    center = blocks.mean(1, keepdims=True)
    off = blocks - center
    spread = np.einsum("nip,niq->npq", off, off)
    axis = np.full((len(blocks), 3), 0.577, np.float32)
    for _ in range(6):
        axis = np.einsum("npq,nq->np", spread, axis)
        axis /= np.linalg.norm(axis, axis=1, keepdims=True) + 1e-9
    along = np.einsum("nip,np->ni", off, axis)
    low, high = along.min(1), along.max(1)
    inset = (high - low) / 16
    center = center[:, 0]
    return (
        quantize(center + axis * (high - inset)[:, None]),
        quantize(center + axis * (low + inset)[:, None]))


def refined_ends(blocks, picked):
    """Najmniejsze kwadraty: najlepsze końce dla wybranych już numerów."""
    share = np.array([1, 0, 2 / 3, 1 / 3], np.float32)[picked]
    rest = 1 - share
    aa, bb = (share ** 2).sum(1), (rest ** 2).sum(1)
    ab = (share * rest).sum(1)
    ax = np.einsum("ni,nip->np", share, blocks)
    bx = np.einsum("ni,nip->np", rest, blocks)
    determinant = aa * bb - ab * ab
    usable = np.where(np.abs(determinant) > 1e-4, determinant, np.inf)
    first = (ax * bb[:, None] - bx * ab[:, None]) / usable[:, None]
    second = (bx * aa[:, None] - ax * ab[:, None]) / usable[:, None]
    return quantize(first), quantize(second)


def flat_ends(blocks):
    mean = np.clip(np.rint(blocks.mean(1)), 0, 255).astype(int)
    pairs = np.stack([PAIRS[c][mean[:, c]] for c in range(3)], axis=1)
    return pairs[..., 0], pairs[..., 1]


def packed(color):
    red, green, blue = color.astype(np.uint32).T
    return red << 11 | green << 5 | blue


def bc1(image):
    """Ściana RGB 0..255 jako bajty BC1."""
    side = image.shape[0] // 4
    blocks = image.reshape(side, 4, side, 4, 3).transpose(0, 2, 1, 3, 4)
    blocks = blocks.reshape(-1, 16, 3).astype(np.float32)
    first, second = spread_ends(blocks)
    picked, error = choose(blocks, first, second)
    for ends in (refined_ends(blocks, picked), flat_ends(blocks)):
        numbers, tried = choose(blocks, *ends)
        better = tried < error
        first[better], second[better] = ends[0][better], ends[1][better]
        picked[better], error[better] = numbers[better], tried[better]

    a, b = packed(first), packed(second)
    # Kolejność końców wybiera tryb czterech barw.
    swapped = a < b
    a[swapped], b[swapped] = b[swapped], a[swapped].copy()
    picked[swapped] ^= 1
    picked[a == b] = 0
    shifts = np.arange(16, dtype=np.uint32) * 2
    bits = (picked.astype(np.uint32) << shifts).sum(1, dtype=np.uint32)
    return np.stack([a | b << 16, bits], 1).astype("<u4").tobytes()


# --- Kompresja liczb: różnica względem sąsiadów, bajty osobno. ---

def predicted(face):
    """Różnice względem lewo + góra - skos; na zboczach prawie same zera."""
    grid = face.astype(np.int32)
    grid[:, 1:] -= grid[:, :-1].copy()
    grid[1:] -= grid[:-1].copy()
    return grid


def number_bytes(face):
    small = predicted(face).astype(np.int16)
    folded = ((small << 1) ^ (small >> 15)).astype("<u2")
    return (folded & 255).astype(np.uint8).tobytes() \
        + (folded >> 8).astype(np.uint8).tobytes()


def load(options):
    Image.MAX_IMAGE_PIXELS = None
    if options.surowe:
        width, height, unit = options.surowe
        return np.fromfile(options.zrodlo, "<i2").reshape(
            int(height), int(width)) * np.float32(unit)
    return np.asarray(Image.open(options.zrodlo))


def color_levels(options, source):
    """Barwy w świetle liniowym, żeby uśrednianie nie przyciemniało."""
    top = 65535 if source.dtype == np.uint16 else 255
    table = to_linear(np.arange(top + 1, dtype=np.float32) / top)
    linear = table[source[..., :3]].astype(np.float32)
    faces = [
        sample_face(linear, face, options.rozmiar, options.od)
        for face in range(6)]
    while True:
        for face in faces:
            yield bc1(to_srgb(face) * 255)
        if faces[0].shape[0] == 4:
            return
        faces = [halved(face) for face in faces]


def number_faces(options, source, low, step):
    for face in range(6):
        values = sample_face(source, face, options.rozmiar, options.od)
        numbers = np.clip(np.rint((values - low) / step), 0, 65535)
        yield number_bytes(numbers)


def convert(options):
    source = load(options)
    low, step = 0.0, 1.0
    if options.rodzaj == "kolor":
        kind, parts = COLOR, color_levels(options, source)
    elif options.rodzaj == "wysokosc":
        if options.morze:
            source = np.maximum(source, 0)
        low, step = float(np.floor(source.min())), options.krok
        kind = HEIGHT
        parts = number_faces(options, source, low, step)
    else:
        # Zostają same miasta: lądy i lód w oryginale też trochę świecą,
        # ale na niebiesko, więc w czerwieni prawie ich nie ma.
        red = source[..., 0].astype(np.float32)
        source = np.clip((red - options.tlo) / (255 - options.tlo), 0, 1)
        kind = LIGHTS
        parts = number_faces(options, source * 65535, low, step)

    packer = zlib.compressobj(9)
    with open(options.wynik, "wb") as file:
        file.write(struct.pack(
            "<4sBBHff", b"KMAP", VERSION, kind, options.rozmiar, low, step))
        for part in parts:
            file.write(packer.compress(part))
        file.write(packer.flush())
        print(f"{options.wynik}: {file.tell() / 1e6:.1f} MB")


def main():
    parser = argparse.ArgumentParser(
        description=__doc__,
        formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("rodzaj", choices=["kolor", "wysokosc", "swiatla"])
    parser.add_argument("zrodlo")
    parser.add_argument(
        "rozmiar", type=int, help="krawędź ściany, potęga dwójki")
    parser.add_argument("wynik")
    parser.add_argument(
        "--od", type=float, default=-180,
        help="długość geograficzna lewej krawędzi mapy, stopnie")
    parser.add_argument(
        "--krok", type=float, default=1, help="metry na jednostkę")
    parser.add_argument(
        "--morze", action="store_true", help="dno oceanów na poziom morza")
    parser.add_argument(
        "--tlo", type=float, default=0, help="najciemniejsza jasność lądu")
    parser.add_argument(
        "--surowe", type=float, nargs=3,
        metavar=("SZEROKOSC", "WYSOKOSC", "METRY"),
        help="plik samych liczb int16 zamiast obrazu")
    convert(parser.parse_args())


if __name__ == "__main__":
    main()
