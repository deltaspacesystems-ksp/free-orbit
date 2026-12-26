"""Zamienia mapę planety w układzie szerokość-długość na mapę dla gry.

Wymaga Pythona 3 z pakietami numpy, Pillow i brotli. Przykłady, które dały mapy
gry podstawowej:

  mapy.py kolor    kolory.jpg    4096 ziemia.color
  mapy.py wysokosc wysokosci.tif 4096 ziemia.height --krok 1 --morze
  mapy.py swiatla  swiatla.jpg   1024 ziemia.lights --tlo 50
  mapy.py kolor    kolory.tif    4096 ksiezyc.color
  mapy.py wysokosc LDEM_64.IMG   4096 ksiezyc.height --krok 2 \
      --surowe 23040 11520 0.5 --od 0

Wynik to sześcian: sześć ścian w kolejności i układzie Vulkana. Na osiach
gry +Y to południk 0, +X to długość 90 na wschód, a -Z to biegun północny.
Mapy pozostałych ciał robi planety.py. Układ pliku opisują kmap.py
i SurfaceMap.cs.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image

import kmap
from bc1 import THREADS, bc1

SAMPLES = 3                         # próbek na bok teksela
ROWS_AT_ONCE = 256

# Numery pól w pliku TIFF.
BITS, COMPRESSION, STARTS, LAYERS, PLANES = 258, 259, 273, 277, 284
NUMBERS, GEOTIFF_GAP = 339, 42113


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


def sample_face(source, face, size, left_longitude, table=None, gap=None):
    """Jedna ściana: średnia z SAMPLES x SAMPLES próbek na teksel.

    table zamienia liczby ze źródła na uśredniane wartości. Zamiana całego
    źródła naraz nie zmieściłaby się w pamięci. gap to liczba, która
    w źródle oznacza brak danych; tam wynik to NaN.
    """
    height, width = source.shape[:2]
    fine = size * SAMPLES
    line = (np.arange(fine, dtype=np.float32) + 0.5) / fine * 2 - 1
    result = np.empty((size, size) + source.shape[2:], np.float32)

    def fill(top):
        rows = line[top * SAMPLES:(top + ROWS_AT_ONCE) * SAMPLES]
        s, t = np.meshgrid(line, rows)
        x, y, z = face_directions(face, s, t)
        latitude = np.degrees(np.arctan2(-z, np.hypot(x, y)))
        longitude = np.degrees(np.arctan2(x, y))
        column = ((longitude - left_longitude) / 360 * width).astype(int)
        row = ((90 - latitude) / 180 * height).astype(int)
        picked = source[np.minimum(row, height - 1), column % width]
        missing = None if gap is None else picked == gap
        if missing is not None and missing.ndim == 3:
            missing = np.repeat(
                missing.all(-1, keepdims=True), missing.shape[-1], -1)
        if table is not None:
            picked = table[picked]
        picked = picked.astype(np.float32)
        shape = (-1, SAMPLES, size, SAMPLES) + source.shape[2:]
        if missing is None:
            blocks = picked.reshape(shape).mean(axis=(1, 3))
        else:
            known = (~missing).reshape(shape).sum(axis=(1, 3))
            total = np.where(missing, 0, picked).reshape(shape).sum(
                axis=(1, 3))
            blocks = np.where(known, total / np.maximum(known, 1), np.nan)
        result[top:top + ROWS_AT_ONCE] = blocks

    with ThreadPoolExecutor(THREADS) as pool:
        list(pool.map(fill, range(0, size, ROWS_AT_ONCE)))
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


def load(options):
    """Obraz i liczba, która oznacza w nim brak danych, albo None."""
    Image.MAX_IMAGE_PIXELS = None
    if options.surowe:
        width, height, unit = options.surowe
        return np.fromfile(options.zrodlo, "<i2").reshape(
            int(height), int(width)) * np.float32(unit), None
    image = Image.open(options.zrodlo)
    gap = options.brak
    tags = getattr(image, "tag_v2", {})
    if gap is None and GEOTIFF_GAP in tags:
        gap = float(str(tags[GEOTIFF_GAP]).strip("\0 "))
    if tags.get(COMPRESSION) != 1 or tags.get(PLANES) != 2:
        return np.asarray(image), gap
    return plain_tiff(options.zrodlo, image, tags), gap


def plain_tiff(path, image, tags):
    """Nieskompresowany TIFF. Pillow nie zna wszystkich jego odmian."""
    kind = {(8, 1): "u1", (16, 2): "<i2", (32, 3): "<f4"}[
        tags[BITS][0], tags.get(NUMBERS, (1,))[0]]
    layers = tags.get(LAYERS, 1)
    shape = (layers, image.height, image.width)
    data = np.fromfile(
        path, kind, count=int(np.prod(shape)), offset=tags[STARTS][0]
    ).reshape(shape)
    return data[0] if layers == 1 else np.moveaxis(data, 0, -1)


def filled_rows(source):
    """Braki przy biegunach planet z chmur: barwa z najbliższego pasa."""
    source = np.array(source)
    # Na skraju zdjęcia brakuje czasem tylko niektórych barw, stąd zapas.
    known = source.min(-1) > 0
    rows = np.flatnonzero(known.mean(1) > 0.9)
    spare = len(source) // 15
    rows = rows[spare:-spare]
    for row in range(len(source)):
        nearest = rows[np.abs(rows - row).argmin()]
        color = np.rint(source[nearest][known[nearest]].mean(0))
        source[row][~known[row] | (nearest != row)] = color
    return source


def color_levels(options, source, gap):
    """Barwy w świetle liniowym, żeby uśrednianie nie przyciemniało."""
    top = 65535 if source.dtype == np.uint16 else 255
    table = to_linear(np.arange(top + 1, dtype=np.float32) / top)
    if source.ndim == 2:
        source = source[..., None]
    faces = [
        sample_face(
            source[..., :3], face, options.rozmiar, options.od, table, gap)
        for face in range(6)]
    mean = np.mean([np.nanmean(face, axis=(0, 1)) for face in faces], 0)
    wanted = mean
    if options.srednia:
        code = options.srednia.lstrip("#")
        wanted = to_linear(np.array(
            [int(code[i:i + 2], 16) / 255 for i in (0, 2, 4)], np.float32))
    for number, face in enumerate(faces):
        face = np.where(np.isnan(face), mean, face)
        if options.odcien:
            light = face.mean(-1, keepdims=True) / mean.mean()
            face += options.odcien * (mean * light - face)
        faces[number] = np.clip(
            face * (wanted / mean).astype(np.float32), 0, 1)
    while True:
        for face in faces:
            yield bc1(to_srgb(face) * 255)
        if faces[0].shape[0] == 4:
            return
        faces = [halved(face) for face in faces]


def number_faces(options, source, low, step, gap=None):
    for face in range(6):
        values = sample_face(
            source, face, options.rozmiar, options.od, gap=gap)
        values = np.where(
            np.isnan(values), 0, (values - options.zero) * options.metry)
        yield np.clip(np.rint((values - low) / step), 0, 65535)


def lowest(source, gap):
    rows = (row if gap is None else row[row != gap] for row in source)
    return min(row.min() for row in rows if row.size)


def convert(options):
    source, gap = load(options)
    if options.pasy:
        source = filled_rows(source)
    low, step = 0.0, 1.0
    if options.rodzaj == "kolor":
        kind, parts = kmap.COLOR, color_levels(options, source, gap)
    elif options.rodzaj == "wysokosc":
        if options.morze:
            source = np.maximum(source, 0)
        low = min(0.0, float(np.floor(
            (lowest(source, gap) - options.zero) * options.metry)))
        step, kind = options.krok, kmap.HEIGHT
        parts = number_faces(options, source, low, step, gap)
    else:
        # Zostają same miasta: lądy i lód w oryginale też trochę świecą,
        # ale na niebiesko, więc w czerwieni prawie ich nie ma.
        red = source[..., 0].astype(np.float32)
        source = np.clip((red - options.tlo) / (255 - options.tlo), 0, 1)
        kind = kmap.LIGHTS
        parts = number_faces(options, source * 65535, low, step)

    kmap.write(options.wynik, kind, options.rozmiar, low, step, parts)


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
        "--metry", type=float, default=1, help="metrów w jednostce źródła")
    parser.add_argument(
        "--zero", type=float, default=0,
        help="liczba w źródle, od której liczy się wysokość")
    parser.add_argument(
        "--brak", type=float,
        help="liczba, która oznacza brak danych; zwykle zna ją sam plik")
    parser.add_argument(
        "--srednia", metavar="#RRGGBB",
        help="średni kolor całości; barwi i rozjaśnia czarno-białe zdjęcia")
    parser.add_argument(
        "--odcien", type=float, default=0,
        help="0..1, jak bardzo wyrównać barwę do średniej, bez jasności")
    parser.add_argument(
        "--pasy", action="store_true",
        help="puste bieguny w barwie najbliższego pasa, dla planet z chmur")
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
