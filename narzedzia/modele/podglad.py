"""Arkusz z podglądem modeli bez uruchamiania gry, do sprawdzania kształtu.

  python narzedzia/modele/podglad.py arkusz.png nazwa1 nazwa2:tyl...

Z dopiskiem ":tyl" widać stronę -Z.
"""
import sys

import numpy as np
from PIL import Image, ImageDraw

from bryla import FOLDER

SIZE, COLUMNS = 380, 5
VERTEX = np.dtype([("point", "<f4", 3), ("normal", "<i2", 2),
                   ("place", "<f4", 2), ("color", "u1", 4),
                   ("material", "u1", 4)])


def wczytaj(nazwa):
    data = (FOLDER / f"{nazwa}.model").read_bytes()
    count, indices = np.frombuffer(data, "<u4", 2, 8)
    vertices = np.frombuffer(data, VERTEX, count, 16)
    faces = np.frombuffer(data, "<u4", indices, 16 + count * VERTEX.itemsize)
    return vertices, faces.reshape(-1, 3)


def obraz(nazwa):
    """Punkty rozsypane po ścianach, najbliższy wygrywa."""
    nazwa, _, strona = nazwa.partition(":")
    vertices, faces = wczytaj(nazwa)
    corners = vertices["point"][faces].astype(float)
    cross = np.cross(corners[:, 1] - corners[:, 0],
                     corners[:, 2] - corners[:, 0])
    area = np.linalg.norm(cross, axis=1)
    random = np.random.default_rng(1)
    count = 14 * SIZE * SIZE
    chosen = random.choice(len(faces), count, p=area / area.sum())
    mix = np.sort(random.random((count, 2)), 1)
    weight = np.stack([mix[:, 0], mix[:, 1] - mix[:, 0], 1 - mix[:, 1]], 1)
    points = (corners[chosen] * weight[..., None]).sum(1)
    color = (vertices["color"][faces[chosen]] / 255.0
             * weight[..., None]).sum(1)
    normal = cross[chosen] / area[chosen][:, None]
    view = np.array([0.55, 0.42, 0.72])
    if strona:
        view[2] *= -1
    view /= np.linalg.norm(view)
    side = np.cross([0, 1, 0], view)
    side /= np.linalg.norm(side)
    up = np.cross(view, side)
    points -= (points.min(0) + points.max(0)) / 2
    x, y = points @ side, points @ up
    half = max(np.abs(x).max(), np.abs(y).max()) * 1.05
    front = normal @ view > 0
    column = ((x / half + 1) / 2 * (SIZE - 1)).astype(int)
    row = ((1 - y / half) / 2 * (SIZE - 1)).astype(int)
    order = np.argsort(points @ view)
    order = order[front[order]]
    star = np.array([0.2, 0.75, 0.65])
    light = 0.35 + 0.75 * np.maximum(normal @ star, 0)
    shade = color[:, :3] * (light * (0.3 + 0.7 * color[:, 3]))[:, None]
    image = np.full((SIZE, SIZE, 3), 0.28)
    image[row[order], column[order]] = np.clip(shade[order], 0, 1)
    result = Image.fromarray((image * 255).astype("u1"))
    ImageDraw.Draw(result).text((6, 4), nazwa, "white")
    return result


names = sys.argv[2:]
rows = -(-len(names) // COLUMNS)
sheet = Image.new("RGB", (SIZE * COLUMNS, SIZE * rows))
for i, name in enumerate(names):
    sheet.paste(obraz(name), (i % COLUMNS * SIZE, i // COLUMNS * SIZE))
sheet.save(sys.argv[1])
