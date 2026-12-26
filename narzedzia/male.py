"""Bryły i barwy małych ciał, których map nikt nie zrobił albo nie mamy.

  male.py mods/core/maps [nazwa...]

Kształt i wymiary są zmierzone (półosie w uklad.py), a kratery i odcienie są
losowe, ale o prawdziwym rozkładzie: liczba kraterów rośnie jak odwrotność
kwadratu średnicy, a głębokość to najwyżej piąta część średnicy. To samo
ciało wychodzi za każdym razem takie samo.
"""
import sys
import zlib
from pathlib import Path

import numpy as np
from scipy.ndimage import map_coordinates
from scipy.spatial import cKDTree

import kmap
from bc1 import bc1
from mapy import face_directions, halved, to_linear, to_srgb
from uklad import NEW

SIZE = 512
FACES = 6

# Jak wygląda grunt: ile kraterów, jak głębokich, ile nierówności, ile
# różnicy odcieni i jak jasne są świeże kratery.
ROCK = dict(craters=2600, depth=0.16, rough=0.035, tone=0.10, fresh=0.25)
KINDS = {
    "skała": ROCK,
    "duża": ROCK | dict(craters=4200, depth=0.07, rough=0.006, tone=0.14),
    "lód": ROCK | dict(craters=4200, depth=0.06, rough=0.005, tone=0.10,
                       fresh=0.45),
    "gruz": ROCK | dict(craters=260, depth=0.08, rough=0.05, tone=0.12,
                        fresh=0.1),
    "kometa": ROCK | dict(craters=160, depth=0.12, rough=0.075, tone=0.22,
                          fresh=0.0),
    "gładka": ROCK | dict(craters=500, depth=0.04, rough=0.004, tone=0.30,
                          fresh=0.2),
    "gąbka": ROCK | dict(craters=5200, depth=0.30, rough=0.03, tone=0.2,
                         fresh=-0.5),
}
KIND_OF = {
    **dict.fromkeys(["higieja", "interamnia", "dawida", "pallas", "junona",
                     "proteusz", "nereida", "wanth", "dysnomia", "chariklo",
                     "umbriel", "oberon", "psyche"], "duża"),
    **dict.fromkeys(["ariel", "tytania", "miranda", "puk", "orkus",
                     "haumea"], "lód"),
    **dict.fromkeys(["itokawa", "ryugu", "didymos", "apophis"], "gruz"),
    **dict.fromkeys(["encke", "tempel", "wild", "hartley", "borrelly",
                     "hale-bopp"], "kometa"),
    **dict.fromkeys(["eris", "makemake", "sedna", "quaoar", "gonggong"],
                    "gładka"),
    "hyperion": "gąbka",
}

# Ciała z dwóch zlepionych części: udział większej w długości.
TWINS = {"arrokoth": 0.55, "itokawa": 0.62, "hartley": 0.52, "borrelly": 0.6}


def directions(size):
    line = (np.arange(size, dtype=np.float32) + 0.5) / size * 2 - 1
    s, t = np.meshgrid(line, line)
    points = np.stack([
        np.stack(face_directions(face, s, t), -1) for face in range(FACES)])
    return points / np.linalg.norm(points, axis=-1, keepdims=True)


def noise(points, scale, dice):
    """Gładki szum -1..1 o ziarnie 1/scale."""
    lattice = dice.uniform(-1, 1, (32, 32, 32)).astype(np.float32)
    place = (points * scale + dice.uniform(0, 32, 3)).reshape(-1, 3).T
    return map_coordinates(lattice, place, order=2, mode="grid-wrap") \
        .reshape(points.shape[:-1])


def rough(points, dice, first=2.0, octaves=7, fade=0.52):
    """Szum z wielu skal; z grzbietami, bo skały nie są z waty."""
    total, strength = 0, 1.0
    for octave in range(octaves):
        layer = noise(points, first * 2 ** octave, dice)
        if octave > 1:
            layer = 0.5 - np.abs(layer) * 1.6
        total = total + layer * strength
        strength *= fade
    return total


def ellipsoid(points, axes, center=0.0):
    """Odległość od zera do powierzchni elipsoidy przesuniętej wzdłuż +Y."""
    a, b, c = axes
    shape = np.array([1 / b, 1 / a, 1 / c], np.float32)
    ray, start = points * shape, np.array([0, -center / a, 0], np.float32)
    k = (ray ** 2).sum(-1)
    half = ray @ start
    inside = half ** 2 - k * (start @ start - 1)
    return np.where(
        inside > 0, (-half + np.sqrt(np.maximum(inside, 0))) / k, 0)


def solid(points, name, radius, axes):
    if axes is None:
        return np.ones(points.shape[:-1], np.float32)
    axes = np.array(axes) / radius
    if name not in TWINS:
        return ellipsoid(points, axes)
    share = TWINS[name]
    big, small = axes[0] * share, axes[0] * (1 - share)
    first = ellipsoid(points, (big, axes[1], axes[2]), big * 0.86)
    second = ellipsoid(
        points, (small, axes[1] * 0.85, axes[2] * 0.85), -small * 0.86)
    # Szyja łączy obie części miękko.
    neck = np.full_like(first, 0.45 * min(axes[1], axes[2]))
    parts = np.stack([first, second, neck]) * 9 / axes[1]
    return np.log(np.exp(parts).sum(0)) / 9 * axes[1]


def dent(far):
    """Przekrój krateru; far = 1 na krawędzi, wynik w głębokościach."""
    bowl = far ** 2 * 1.25 - 1.0
    apron = 0.25 * np.maximum(far, 1) ** -3.5
    return np.where(far < 1, np.minimum(bowl, 0.25), apron) \
        * np.clip((2.4 - far) / 0.6, 0, 1)


def add_craters(points, height, tone, kind, dice):
    tree = cKDTree(points.reshape(-1, 3))
    flat, shade = height.reshape(-1), tone.reshape(-1)
    count = kind["craters"]
    # Rozkład skumulowany N(>D) ~ D^-2; najmniejsze mają kilka tekseli.
    least, most = 0.011, 0.42
    chance = dice.uniform(0, 1, count)
    sizes = 1 / np.sqrt(
        chance / least ** 2 + (1 - chance) / most ** 2)
    centers = dice.normal(size=(count, 3))
    centers /= np.linalg.norm(centers, axis=1, keepdims=True)
    # Duże są najstarsze, więc mniejsze leżą na nich.
    for size, center in sorted(
            zip(sizes, centers), key=lambda item: -item[0]):
        near = np.array(tree.query_ball_point(center, 2.4 * size), int)
        if not len(near):
            continue
        spots = points.reshape(-1, 3)[near]
        wobble = 1 + 0.12 * np.sin(
            spots @ dice.normal(size=3) * 3 / size + dice.uniform(0, 6))
        far = np.linalg.norm(spots - center, axis=1) / size * wobble
        age = dice.uniform(0.25, 1)
        # Wielkie kratery są płytsze, bo ich dna się podniosły.
        deep = 2 * size * kind["depth"] * age / (1 + 3 * size)
        flat[near] += deep * dent(far)
        if age > 0.86:
            shade[near] += kind["fresh"] * np.clip(1.9 - far, 0, 1)
        shade[near] -= 0.05 * age * (far < 0.8)


def color_parts(tone, code):
    base = to_linear(np.array(
        [int(code[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32))
    # Ciemniejsze miejsca są odrobinę czerwieńsze, jak grunt zwietrzały.
    tint = np.array([-0.06, 0.0, 0.08], np.float32)
    faces = [
        np.clip(base * light[..., None]
                * (1 + tint * (light[..., None] - 1)), 0, 1)
        for light in tone]
    while True:
        for face in faces:
            yield bc1(to_srgb(face) * 255)
        if faces[0].shape[0] == 4:
            return
        faces = [halved(face) for face in faces]


def build(name, folder):
    _, radius, color, axes, _ = NEW[name]
    kind = KINDS[KIND_OF.get(name, "skała")]
    dice = np.random.default_rng(zlib.crc32(name.encode()))
    points = directions(SIZE)
    shape = solid(points, name, radius, axes)
    height = kind["rough"] * rough(points, dice).astype(np.float64)
    tone = 1 + kind["tone"] * rough(points, dice, 1.3, 6, 0.6) \
        .astype(np.float64)
    add_craters(points, height, tone, kind, dice)
    if name == "miranda":       # korony: wielokąty pełne równoległych rowów
        for center in ((0.2, 0.3, 0.93), (0.9, 0.2, 0.3), (-0.8, -0.1, 0.5)):
            axis = np.array(center) / np.linalg.norm(center)
            far = np.arccos(points @ axis) + 0.05 * noise(points, 5, dice)
            inside = 1 / (1 + np.exp((far - 0.5) * 60))
            height += inside * 0.006 * np.sin(far * 75)
            tone -= inside * (0.12 + 0.1 * np.sin(far * 75))
    # Bryła rośnie razem z kraterami, więc na wąskim końcu są mniejsze.
    meters = ((shape * (1 + height)) - 1) * radius * 1000
    low = float(np.floor(meters.min()))
    step = float((meters.max() - low) / 60000)
    faces = np.clip(np.rint((meters - low) / step), 0, 65535)
    kmap.write(
        folder / f"{name}.height", kmap.HEIGHT, SIZE, low, step, faces)
    kmap.write(
        folder / f"{name}.color", kmap.COLOR, SIZE, 0, 1,
        color_parts(np.clip(tone, 0.35, 2.2), color))


def main():
    folder, chosen = Path(sys.argv[1]), sys.argv[2:]
    for name in chosen or [n for n in NEW if n != "mimas"]:
        build(name, folder)


if __name__ == "__main__":
    main()
