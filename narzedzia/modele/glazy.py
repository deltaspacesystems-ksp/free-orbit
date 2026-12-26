"""Głazy glaz-0 ... glaz-5: kula ociosana losowymi płaszczyznami.

  python narzedzia/modele/glazy.py

Promień około 1 m, środek na poziomie gruntu. Barwę daje grunt pod głazem,
więc kolor w modelu to tylko odcień względem niego.
"""
import numpy as np

from bryla import Bryla, zapisz

SKALA = 21
SHAPES = 6          # jak RockField.Shapes


def ikosfera(poziom):
    """Kula z równych trójkątów."""
    g = (1 + 5 ** 0.5) / 2
    points = [(-1, g, 0), (1, g, 0), (-1, -g, 0), (1, -g, 0),
              (0, -1, g), (0, 1, g), (0, -1, -g), (0, 1, -g),
              (g, 0, -1), (g, 0, 1), (-g, 0, -1), (-g, 0, 1)]
    faces = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11),
             (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
             (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9),
             (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    points = [np.array(p) / np.linalg.norm(p) for p in points]
    for _ in range(poziom):
        middles, smaller = {}, []

        def middle(a, b):
            key = (min(a, b), max(a, b))
            if key not in middles:
                p = points[a] + points[b]
                middles[key] = len(points)
                points.append(p / np.linalg.norm(p))
            return middles[key]

        for a, b, c in faces:
            ab, bc, ca = middle(a, b), middle(b, c), middle(c, a)
            smaller += [(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]
        faces = smaller
    return np.array(points), np.array(faces)


def glaz(seed):
    random = np.random.default_rng(100 + seed)
    points, faces = ikosfera(3)
    # Odłupane ściany: wszystko za płaszczyzną ląduje na niej.
    for _ in range(22):
        normal = random.normal(size=3)
        normal /= np.linalg.norm(normal)
        beyond = np.maximum(points @ normal - random.uniform(0.62, 0.95), 0)
        points -= beyond[:, None] * normal
    for scale, strength in ((2.1, 0.07), (5.0, 0.03), (11.0, 0.014)):
        wave = sum(
            np.sin(points @ random.normal(size=3) * scale
                   + random.uniform(0, 6.28)) for _ in range(5)) / 5
        points *= (1 + strength * wave)[:, None]
    points *= random.uniform((0.85, 0.55, 0.7), (1.2, 0.85, 1.05))
    corners = points[faces]
    flat = np.cross(corners[:, 1] - corners[:, 0],
                    corners[:, 2] - corners[:, 0])
    smooth = np.zeros_like(points)
    for k in range(3):
        np.add.at(smooth, faces[:, k], flat)
    smooth /= np.linalg.norm(smooth, axis=1, keepdims=True)
    flat /= np.linalg.norm(flat, axis=1, keepdims=True)
    # Krawędzie są ostre, ale nie jak w krysztale.
    normals = 0.55 * np.repeat(flat, 3, 0) + 0.45 * smooth[faces.ravel()]
    normals /= np.linalg.norm(normals, axis=1, keepdims=True)
    count = 3 * len(faces)
    spread = corners.reshape(-1, 3)
    return Bryla(spread, normals, spread[:, :2],
                 np.arange(count).reshape(-1, 3), SKALA, "#E6E2DC")


if __name__ == "__main__":
    for i in range(SHAPES):
        zapisz(f"glaz-{i}", glaz(i))
