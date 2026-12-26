"""Robi mapę pogody Ziemi ze zdjęć satelitarnych NASA „Blue Marble: Clouds".

Wymaga Pythona 3 z pakietami numpy i Pillow. Tak powstała mapa Ziemi:

  chmury.py zachod.png wschod.png 4096 ziemia.clouds --podglad podglad.png

Zdjęcia to dwie półkule w układzie szerokość-długość: zachodnia od -180 do 0
i wschodnia od 0 do 180 stopni. Widać na nich, gdzie są chmury, ale nie
jakie. Rodzaj zgadujemy tak, jak robi to człowiek: gładka i jasna płachta to
warstwy, a jasna i nierówna, zwłaszcza w tropikach, to wysokie kłęby.

Kanały: wysokość kłębów, udział warstw, wysokie chmury, pokrycie.
"""
import argparse

import numpy as np
from PIL import Image

import kmap
from bc1 import bc1
from mapy import halved, sample_face

CLOUDS = 4                  # jak MapKind w SurfaceMap.cs
COARSE = 2048               # szerokość obrazu do zgadywania rodzaju, ok. 20 km
KIND_SIZE = 512             # krawędź ściany z rodzajami, punkty
DARKEST, BRIGHTEST = 0.07, 0.92     # jasność czystego nieba i pełnych chmur


def smoothstep(low, high, value):
    part = np.clip((value - low) / (high - low), 0, 1)
    return part * part * (3 - 2 * part)


def hemisphere(path):
    return np.asarray(Image.open(path).convert("L"))


def without_ice(picture):
    """Lód Antarktydy na zdjęciu jest biały jak chmury, więc go przygasza."""
    height = picture.shape[0]
    latitude = 90 - (np.arange(height) + 0.5) / height * 180
    kept = 1 - 0.65 * smoothstep(-64, -74, latitude)
    icy = np.flatnonzero(kept < 1)
    picture[icy] = (picture[icy] * kept[icy, None]).astype(np.uint8)
    return picture


def shrunk(image, times):
    """Średnie z kwadratów, wiersz po wierszu, bo całość jest ogromna."""
    height, width = (side // times for side in image.shape)
    return np.stack([
        image[row * times:(row + 1) * times, :width * times]
        .reshape(times, width, times).mean(axis=(0, 2), dtype=np.float32)
        for row in range(height)])


def blurred(image, radius):
    """Rozmycie Gaussa, dla którego lewy i prawy brzeg mapy to sąsiedzi."""
    edge = int(3 * radius) + 1
    away = np.arange(-edge, edge + 1)
    weights = np.exp(-(away / radius) ** 2 / 2)
    weights /= weights.sum()
    rows = np.pad(image, ((edge, edge), (0, 0)), mode="edge")
    height = image.shape[0]
    soft = sum(
        weight * rows[edge + step:edge + step + height]
        for step, weight in zip(away, weights))
    return sum(
        weight * np.roll(soft, -step, axis=1)
        for step, weight in zip(away, weights))


def kinds(coverage):
    """Wysokość kłębów, warstwy i wysokie chmury z wyglądu okolicy."""
    height, width = coverage.shape
    latitude = 90 - (np.arange(height) + 0.5)[:, None] / height * 180
    around = blurred(coverage, 5)
    rough = np.sqrt(np.maximum(
        blurred(coverage ** 2, 5) - around ** 2, 0))
    smooth = smoothstep(0.20, 0.08, rough)
    tropical = np.exp(-(latitude / 24.0) ** 2)
    core = smoothstep(0.45, 0.85, blurred(coverage, 2))
    tall = core * (0.25 + 0.75 * tropical) * (1 - 0.6 * smooth)
    layered = smooth * smoothstep(0.35, 0.70, around) \
        * (1 - 0.8 * tropical * core)
    # Lód z burz i frontów rozlewa się daleko poza same chmury.
    high = smoothstep(0.30, 0.75, blurred(coverage, 9))
    return np.stack([tall, layered, high], -1).astype(np.float32)


def bc4(face):
    """Ściana 0..255 jako bajty BC4: dwa końce i 16 numerów z ośmiu."""
    side = face.shape[0] // 4
    blocks = face.reshape(side, 4, side, 4).transpose(0, 2, 1, 3)
    blocks = np.rint(blocks.reshape(-1, 16)).astype(np.int32)
    high, low = blocks.max(1), blocks.min(1)
    span = np.maximum(high - low, 1)[:, None]
    # Numer 0 to górny koniec, 1 dolny, a 2..7 schodzą między nimi.
    down = np.rint((high[:, None] - blocks) * 7 / span).astype(np.uint64)
    numbers = np.where(down == 0, 0, np.where(down == 7, 1, down + 1))
    shifts = np.arange(16, dtype=np.uint64) * np.uint64(3) + np.uint64(16)
    bits = (numbers.astype(np.uint64) << shifts).sum(1, dtype=np.uint64)
    ends = high.astype(np.uint64) | low.astype(np.uint64) << np.uint64(8)
    return (bits | ends).astype("<u8")


def bc3(face):
    """Ściana czterech kanałów 0..1: blok BC4 z ostatniego, potem BC1."""
    colors = np.frombuffer(bc1(face[..., :3] * 255), "<u8")
    return np.stack([bc4(face[..., 3] * 255), colors], 1).tobytes()


def enlarged(face, size):
    return np.stack([
        np.asarray(Image.fromarray(face[..., channel], "F").resize(
            (size, size), Image.BILINEAR))
        for channel in range(face.shape[-1])], -1)


def covered(brightness):
    """Pokrycie 0..1 z jasności zdjęcia 0..255."""
    return np.clip(
        (brightness / 255 - DARKEST) / (BRIGHTEST - DARKEST), 0, 1)


def coarse(picture):
    return covered(shrunk(picture, picture.shape[1] // COARSE))


def level_parts(picture, size):
    """Kolejne części pliku: poziomy, a w każdym sześć ścian."""
    kind = kinds(coarse(picture))
    faces = []
    for face in range(6):
        cover = covered(sample_face(picture, face, size, -180))
        what = enlarged(sample_face(kind, face, KIND_SIZE, -180), size)
        faces.append(np.concatenate(
            [what, cover[..., None]], -1).astype(np.float16))
    while True:
        for face in faces:
            yield bc3(np.clip(face.astype(np.float32), 0, 1))
        if faces[0].shape[0] == 4:
            return
        faces = [
            halved(face.astype(np.float32)).astype(np.float16)
            for face in faces]


def preview(picture, path):
    small = coarse(picture)
    both = np.concatenate(
        [np.repeat(small[..., None], 3, -1), kinds(small)])
    Image.fromarray((both * 255).astype(np.uint8)).save(path)


def check():
    """Zapisany blok po odczytaniu ma dać prawie te same liczby."""
    face = np.linspace(0, 255, 64, dtype=np.float32).reshape(8, 8)
    for number, block in enumerate(bc4(face)):
        block = int(block)
        high, low = block & 255, block >> 8 & 255
        steps = [high, low] + [
            ((7 - i) * high + i * low) / 7 for i in range(1, 7)]
        row, column = number // 2 * 4, number % 2 * 4
        read = np.array([steps[block >> 16 + 3 * i & 7] for i in range(16)])
        wanted = face[row:row + 4, column:column + 4].ravel()
        assert np.abs(read - wanted).max() <= (high - low) / 14 + 1


def main():
    parser = argparse.ArgumentParser(
        description=__doc__,
        formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("zachod")
    parser.add_argument("wschod")
    parser.add_argument(
        "rozmiar", type=int, help="krawędź ściany, potęga dwójki")
    parser.add_argument("wynik")
    parser.add_argument(
        "--podglad", help="obraz pokrycia i rodzajów do obejrzenia")
    options = parser.parse_args()
    check()
    Image.MAX_IMAGE_PIXELS = None
    picture = without_ice(np.hstack(
        [hemisphere(options.zachod), hemisphere(options.wschod)]))
    if options.podglad:
        preview(picture, options.podglad)
    kmap.write(
        options.wynik, kmap.CLOUDS, options.rozmiar, 0.0, 1.0,
        level_parts(picture, options.rozmiar))


if __name__ == "__main__":
    main()
