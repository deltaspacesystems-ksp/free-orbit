"""Małe narzędzia do modelowania części i budynków w kodzie.

Bryła to trójkąty z normalnymi, barwą, materiałem i miejscem na powierzchni
w metrach (z niego shader maluje spawy, zacieki i ogniwa). Oś części to +Y,
wymiary w metrach. Bryły dodaje się znakiem +.

  zbiornik = tocz([(0, 0), (1, 0), (1, 5), (0, 5)], farba, BIALY)
  zbiornik += skrzynka((0.2, 1, 0.1), stal, SZARY).przesun(0, 2, 1)
  zapisz("zbiornik", zbiornik)

Układ pliku .model: KMDL, wersja u32, wierzchołki u32, indeksy u32, potem
spakowane kolumny liczb, patrz spakuj(). Zmieniać razem z Model.cs.
Opcjonalna mapa .kpbr o tej samej nazwie leży obok, patrz kpbr.py.
Zawsze zapisujemy barwy siatki na wypadek braku mapy.
"""
import struct
import zlib
from contextlib import contextmanager
from pathlib import Path

import numpy as np

VERSION = 2
VERSION_UV = 3
FOLDER = Path(__file__).parents[2] / "mods" / "core" / "models"

# Numery jak w materials.glsl.
FARBA, ALUMINIUM, STAL, DYSZA, ZLOTA_FOLIA, OGNIWA, SZKLO, GUMA = range(8)
ABLATOR, PIANKA, BETON, BLACHA, LAMPA, WEGIEL, SREBRNA_FOLIA = range(8, 15)
OKNA, TKANINA, SIATKA, ASFALT, CEGLA, TRAWA = range(15, 21)


def barwa(kod):
    """"#RRGGBB" jako liniowy RGB."""
    srgb = np.array([int(kod[i:i + 2], 16) / 255 for i in (1, 3, 5)])
    return np.where(
        srgb <= 0.04045, srgb / 12.92, ((srgb + 0.055) / 1.055) ** 2.4)


BIALY, CZARNY, SZARY = "#E4E3DE", "#1C1D1F", "#8E9092"
CIEMNY, POMARANCZOWY, CZERWONY = "#3A3C3F", "#C4622A", "#A3201F"


class Bryla:
    """Trójkąty; wszystkie tablice mają tyle wierszy, ile wierzchołków."""

    def __init__(self, points, normals, places, faces, material=0,
                 color="#FFFFFF", panels=(0, 0)):
        count = len(points)
        self.points = np.asarray(points, float).reshape(-1, 3)
        self.normals = np.asarray(normals, float).reshape(-1, 3)
        self.places = np.asarray(places, float).reshape(-1, 2)
        self.faces = np.asarray(faces, int).reshape(-1, 3)
        self.colors = np.tile(barwa(color), (count, 1))
        self.materials = np.full(count, material)
        self.panels = np.tile(np.asarray(panels, float), (count, 1))

    def __add__(self, other):
        if other == 0:
            return self
        result = object.__new__(Bryla)
        for name in ("points", "normals", "places", "colors",
                     "materials", "panels"):
            setattr(result, name, np.concatenate(
                [getattr(self, name), getattr(other, name)]))
        result.faces = np.concatenate(
            [self.faces, other.faces + len(self.points)])
        return result

    __radd__ = __add__

    def kopia(self):
        result = object.__new__(Bryla)
        for name, value in vars(self).items():
            setattr(result, name, value.copy())
        return result

    def przeksztalc(self, matrix, offset=(0, 0, 0)):
        """Macierz 3x3 i przesunięcie; odbicie też odwraca trójkąty."""
        matrix = np.asarray(matrix, float)
        result = self.kopia()
        result.points = self.points @ matrix.T + np.asarray(offset, float)
        turned = self.normals @ np.linalg.inv(matrix)
        result.normals = turned / np.maximum(
            np.linalg.norm(turned, axis=1, keepdims=True), 1e-9)
        if np.linalg.det(matrix) < 0:
            result.faces = self.faces[:, ::-1].copy()
        return result

    def przesun(self, x=0, y=0, z=0):
        return self.przeksztalc(np.eye(3), (x, y, z))

    def skaluj(self, x, y=None, z=None):
        return self.przeksztalc(np.diag([
            x, x if y is None else y, x if z is None else z]))

    def obroc(self, os, stopnie):
        """Obrót wokół osi 'x', 'y' albo 'z'."""
        c, s = np.cos(np.radians(stopnie)), np.sin(np.radians(stopnie))
        return self.przeksztalc({
            "x": [[1, 0, 0], [0, c, -s], [0, s, c]],
            "y": [[c, 0, s], [0, 1, 0], [-s, 0, c]],
            "z": [[c, -s, 0], [s, c, 0], [0, 0, 1]],
        }[os])

    def wokol(self, ile, od=0, zakres=360):
        """Tyle kopii równo rozstawionych wokół osi części."""
        return sum(
            self.obroc("y", od + zakres * i / ile) for i in range(ile))

    def lustro(self, os="x"):
        """Bryła i jej odbicie."""
        flip = {"x": (-1, 1, 1), "y": (1, -1, 1), "z": (1, 1, -1)}[os]
        return self + self.przeksztalc(np.diag(flip))

    def szereg(self, ile, x=0, y=0, z=0):
        """Kopie co stały krok."""
        return sum(
            self.przesun(x * i, y * i, z * i) for i in range(ile))


DETAL = [1.0]


@contextmanager
def uproszczone(detal):
    """Wewnątrz tego bloku bryły obrotowe i rury mają mniej ścian."""
    DETAL.append(detal)
    try:
        yield
    finally:
        DETAL.pop()


def ile_scian(boki):
    return max(min(boki, 6), round(boki * DETAL[-1]))


def _sfazuj(profil, smooth):
    """Ścina ostre narożniki profilu. Zwraca profil i numery ścian fazy.

    Ostra krawędź bez fazy nie łapie światła, więc wygląda jak z papieru.
    """
    steps = np.diff(profil, axis=0)
    lengths = np.hypot(*steps.T)
    ways = steps / lengths[:, None]
    result, bevels = [profil[0]], set()
    for i in range(1, len(profil) - 1):
        size = min(0.012, 0.22 * min(lengths[i - 1], lengths[i]))
        sharp = ways[i - 1] @ ways[i] < smooth
        if sharp and size > 0.0012 and profil[i][0] > 4 * size:
            bevels.add(len(result))
            result += [profil[i] - ways[i - 1] * size,
                       profil[i] + ways[i] * size]
        else:
            result.append(profil[i])
    return np.array([*result, profil[-1]]), bevels


def tocz(profil, material, color, boki=64, zalamanie=32, panels=(0, 0),
         zakres=360):
    """Bryła obrotowa: profil to punkty (promień, wysokość) od dołu.

    Załamanie profilu większe niż podany kąt zostaje ostrą krawędzią. Ściana
    zewnętrzna wychodzi, gdy profil idzie w górę.
    """
    profil = np.asarray(profil, float)
    steps = np.diff(profil, axis=0)
    lengths = np.hypot(*steps.T)
    kept = np.concatenate([[True], lengths > 1e-6])
    profil = profil[kept]
    smooth = np.cos(np.radians(zalamanie))
    boki = ile_scian(boki)
    bevels = set()
    if boki >= 20:
        profil, bevels = _sfazuj(profil, smooth)
    steps = np.diff(profil, axis=0)
    lengths = np.hypot(*steps.T)
    outward = np.stack([steps[:, 1], -steps[:, 0]], 1) / lengths[:, None]
    along = np.concatenate([[0], np.cumsum(lengths)])
    turns = np.radians(np.linspace(0, zakres, boki + 1))
    circle = np.stack([np.sin(turns), np.cos(turns)], 1)
    points, normals, places, faces = [], [], [], []
    for i in range(len(steps)):
        ends = []
        for end in (0, 1):
            near = i - 1 if end == 0 else i + 1
            normal = outward[i]
            if i in bevels:
                # Faza przechodzi gładko między sąsiednimi ścianami, a one
                # same zostają płaskie.
                normal = outward[near]
            elif near not in bevels and 0 <= near < len(steps) and outward[near] @ normal > smooth:
                normal = normal * lengths[i] + outward[near] * lengths[near]
                normal = normal / np.linalg.norm(normal)
            ends.append(normal)
        base = sum(map(len, points))
        widest = max(profil[i][0], profil[i + 1][0])
        for end, normal in enumerate(ends):
            radius, height = profil[i + end]
            points.append(np.stack([
                circle[:, 0] * radius, np.full(boki + 1, height),
                circle[:, 1] * radius], 1))
            normals.append(np.stack([
                circle[:, 0] * normal[0], np.full(boki + 1, normal[1]),
                circle[:, 1] * normal[0]], 1))
            places.append(np.stack(
                [turns * widest, np.full(boki + 1, along[i + end])], 1))
        a = base + np.arange(boki)
        b, c, d = a + 1, a + boki + 1, a + boki + 2
        if profil[i][0] > 1e-6:
            faces.append(np.stack([a, b, d], 1))
        if profil[i + 1][0] > 1e-6:
            faces.append(np.stack([a, d, c], 1))
    return Bryla(
        np.concatenate(points), np.concatenate(normals),
        np.concatenate(places), np.concatenate(faces),
        material, color, panels)


def luk(srodek, promien, od, do, kroki=8):
    """Punkty profilu na łuku; kąty w stopniach, 0 = na zewnątrz, 90 = góra.
    """
    turns = np.radians(np.linspace(od, do, kroki + 1))
    return [
        (srodek[0] + promien * np.cos(t), srodek[1] + promien * np.sin(t))
        for t in turns]


def walec(promien, wysokosc, material, color, faza=0.0, boki=64,
          panels=(0, 0)):
    """Walec stojący na y = 0, ze ściętymi krawędziami."""
    return tocz(
        [(0, 0), (promien - faza, 0), (promien, faza),
         (promien, wysokosc - faza), (promien - faza, wysokosc),
         (0, wysokosc)], material, color, boki, panels=panels)


def wielokat(points, faces, material, color, panels=(0, 0)):
    """Płaskie ściany; każda ma własne wierzchołki, więc ostre krawędzie."""
    all_points, normals, places, all_faces = [], [], [], []
    for face in faces:
        corners = np.array([points[i] for i in face], float)
        normal = sum(
            np.cross(corners[i] - corners[0], corners[i + 1] - corners[0])
            for i in range(1, len(corners) - 1))
        length = np.linalg.norm(normal)
        if length < 1e-12:
            continue
        normal = normal / length
        up = np.array([0, 1.0, 0])
        if abs(normal[1]) > 0.9:
            up = np.array([0, 0, 1.0])
        across = np.cross(up, normal)
        across /= np.linalg.norm(across)
        above = np.cross(normal, across)
        base = len(all_points)
        all_points += list(corners)
        normals += [normal] * len(corners)
        places += [(c @ across, c @ above) for c in corners]
        all_faces += [
            (base, base + i, base + i + 1)
            for i in range(1, len(corners) - 1)]
    return Bryla(
        all_points, normals, places, all_faces, material, color, panels)


def skrzynka(size, material, color, faza=0.0, panels=(0, 0)):
    """Prostopadłościan wokół środka, ze ściętymi krawędziami."""
    x, y, z = (s / 2 for s in size)
    f = min(faza, 0.49 * min(size))
    if f <= 0 and min(size) >= 0.02 and DETAL[-1] >= 1:
        f = min(0.12 * min(size), 0.01)
    if f <= 0:
        points = [
            (sx * x, sy * y, sz * z)
            for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        faces = [
            (0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6),
            (0, 2, 6, 4), (1, 5, 7, 3)]
        return wielokat(points, faces, material, color, panels)
    points, normals, places, index = [], [], [], {}
    for corner in np.ndindex(2, 2, 2):
        sign = np.array(corner) * 2 - 1
        for axis in range(3):
            inner = np.array([x - f, y - f, z - f])
            inner[axis] += f
            index[(*corner, axis)] = len(points)
            points.append(sign * inner)
            # Normalna ściany głównej: faza staje się gładkim przejściem.
            normals.append(np.eye(3)[axis] * sign)
            flat = [a for a in (0, 2, 1) if a != axis]
            places.append(points[-1][flat])
    faces = []
    half = np.array([x, y, z])

    def add(ids):
        corners = np.array([points[i] for i in ids])
        middle = corners.mean(0)
        normal = np.cross(corners[1] - corners[0], corners[2] - corners[0])
        faces.append(ids if normal @ (middle / half) > 0 else ids[::-1])

    for axis in range(3):
        a, b = (axis + 1) % 3, (axis + 2) % 3
        for side in (0, 1):
            ids = []
            for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                corner = [0, 0, 0]
                corner[axis], corner[a], corner[b] = side, u, v
                ids.append(index[(*corner, axis)])
            add(ids)
        for u in (0, 1):
            for v in (0, 1):
                low, high = [0, 0, 0], [0, 0, 0]
                low[a] = high[a] = u
                low[b] = high[b] = v
                high[axis] = 1
                add([index[(*low, a)], index[(*high, a)],
                     index[(*high, b)], index[(*low, b)]])
    for corner in np.ndindex(2, 2, 2):
        add([index[(*corner, axis)] for axis in range(3)])
    triangles = [(face[0], face[i], face[i + 1])
                 for face in faces for i in range(1, len(face) - 1)]
    return Bryla(points, normals, places, triangles, material, color, panels)


def wytlocz(obrys, grubosc, material, color, faza=0.0, panels=(0, 0)):
    """Wypukły obrys (x, y) przeciw wskazówkom, gruby wzdłuż z."""
    obrys = np.asarray(obrys, float)
    if faza <= 0 and grubosc >= 0.02 and DETAL[-1] >= 1:
        faza = min(0.12 * grubosc, 0.008)
    middle = obrys.mean(0)
    reach = np.linalg.norm(obrys - middle, axis=1, keepdims=True)
    inner = middle + (obrys - middle) * (1 - faza / reach)
    half, count = grubosc / 2, len(obrys)
    rings = [
        (inner, -half), (obrys, -half + faza), (obrys, half - faza),
        (inner, half)] if faza > 0 else [(obrys, -half), (obrys, half)]
    points = [(*p, z) for ring, z in rings for p in ring]
    faces = [tuple(range(count))[::-1],
             tuple(range((len(rings) - 1) * count, len(rings) * count))]
    for ring in range(len(rings) - 1):
        for i in range(count):
            j = (i + 1) % count
            low, high = ring * count, (ring + 1) * count
            faces.append((low + i, low + j, high + j, high + i))
    return wielokat(points, faces, material, color, panels)


def rura(sciezka, promien, material, color, boki=12, zamknij=True):
    """Rura po łamanej; promień może być listą, po jednym na punkt."""
    boki = ile_scian(boki)
    path = np.asarray(sciezka, float)
    radii = np.broadcast_to(np.asarray(promien, float), len(path))
    steps = np.diff(path, axis=0)
    steps /= np.linalg.norm(steps, axis=1, keepdims=True)
    tangents = np.concatenate([steps[:1], steps[1:] + steps[:-1], steps[-1:]])
    tangents /= np.linalg.norm(tangents, axis=1, keepdims=True)
    side = np.cross(tangents[0], [0.0, 1.0, 0.0])
    if np.linalg.norm(side) < 0.1:
        side = np.cross(tangents[0], [1.0, 0.0, 0.0])
    turns = np.linspace(0, 2 * np.pi, boki + 1)
    points, normals, places = [], [], []
    along = 0.0
    for i, (center, tangent, radius) in enumerate(
            zip(path, tangents, radii)):
        side = side - tangent * (side @ tangent)
        side /= np.linalg.norm(side)
        other = np.cross(tangent, side)
        around = np.outer(np.cos(turns), side) + np.outer(
            np.sin(turns), other)
        if i:
            along += np.linalg.norm(path[i] - path[i - 1])
        points.append(center + around * radius)
        normals.append(around)
        places.append(np.stack(
            [turns * radius, np.full(boki + 1, along)], 1))
    faces = []
    for i in range(len(path) - 1):
        a = i * (boki + 1) + np.arange(boki)
        b, c, d = a + 1, a + boki + 1, a + boki + 2
        faces += [np.stack([a, b, d], 1), np.stack([a, d, c], 1)]
    result = Bryla(
        np.concatenate(points), np.concatenate(normals),
        np.concatenate(places), np.concatenate(faces), material, color)
    if zamknij:
        for ring, sign in ((points[0], -1), (points[-1], 1)):
            face = tuple(range(boki))
            result += wielokat(
                ring[:-1], [face if sign > 0 else face[::-1]],
                material, color)
    return result


def gladka(punkty, na_odcinek=8):
    """Gładka krzywa Catmulla-Roma przez podane punkty."""
    p = np.asarray(punkty, float)
    p = np.concatenate([2 * p[:1] - p[1:2], p, 2 * p[-1:] - p[-2:-1]])
    result = []
    for i in range(1, len(p) - 2):
        for t in np.linspace(0, 1, na_odcinek, endpoint=False):
            a, b, c, d = p[i - 1:i + 3]
            result.append(0.5 * (
                2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2
                + (3 * b - a - 3 * c + d) * t ** 3))
    return np.array([*result, p[-2]])


def pret(od, do, grubosc, material, color):
    """Belka o kwadratowym przekroju między dwoma punktami."""
    od, do = np.asarray(od, float), np.asarray(do, float)
    axis = do - od
    length = np.linalg.norm(axis)
    axis = axis / length
    side = np.cross(axis, [0, 1, 0] if abs(axis[1]) < 0.9 else [1, 0, 0])
    side /= np.linalg.norm(side)
    matrix = np.stack([side, axis, np.cross(side, axis)], 1)
    return skrzynka(
        (grubosc, length, grubosc), material, color
    ).przeksztalc(matrix, (od + do) / 2)


def zacienienie(mesh, kierunki=96, siatka=192):
    """Ile nieba widzi każdy wierzchołek, 0..1.

    Z każdego kierunku powstaje obraz głębi z punktów rozsypanych po
    powierzchni. Wierzchołek schowany za czymś w danym kierunku ciemnieje.
    """
    corners = mesh.points[mesh.faces]
    areas = np.linalg.norm(np.cross(
        corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0]),
        axis=1) / 2
    random = np.random.default_rng(1)
    count = 60 * siatka * siatka // 8
    chosen = random.choice(len(areas), count, p=areas / areas.sum())
    mix = np.sort(random.random((count, 2)), 1)
    weights = np.stack(
        [mix[:, 0], mix[:, 1] - mix[:, 0], 1 - mix[:, 1]], 1)
    samples = (corners[chosen] * weights[..., None]).sum(1)
    center = (mesh.points.min(0) + mesh.points.max(0)) / 2
    size = np.linalg.norm(mesh.points - center, axis=1).max() + 1e-6
    bias = 3.0 * size / siatka
    open_sum = np.zeros(len(mesh.points))
    total = np.zeros(len(mesh.points))
    for i in range(kierunki):
        height = 1 - 2 * (i + 0.5) / kierunki
        turn = i * 2.399963
        flat = np.sqrt(1 - height * height)
        axis = np.array([np.cos(turn) * flat, height, np.sin(turn) * flat])
        side = np.cross(axis, [0.3, 0.2, 0.93])
        side /= np.linalg.norm(side)
        frame = np.stack([side, np.cross(axis, side), axis], 1)

        def seen(points):
            local = (points - center) @ frame / size
            cell = ((local[:, :2] + 1) / 2 * (siatka - 1)).round()
            cell = cell.astype(int).clip(0, siatka - 1)
            return cell[:, 0] * siatka + cell[:, 1], local[:, 2] * size

        cells, depth = seen(samples)
        nearest = np.full(siatka * siatka, -np.inf)
        np.maximum.at(nearest, cells, depth)
        cells, depth = seen(mesh.points + mesh.normals * 0.5 * bias)
        facing = np.maximum(mesh.normals @ axis, 0)
        open_sum += facing * (depth > nearest[cells] - bias)
        total += facing
    return open_sum / np.maximum(total, 1e-6)


def zakoduj_uv(miejsca, uv):
    """KMDL 3. Na oś 18 bitów ze znakiem w 1/4096 m i 14 bitów UV."""
    metry = np.rint(miejsca * 4096)
    if not np.all((metry >= -131072) & (metry < 131072)):
        raise ValueError("Miejsce poza zakresem [-32, 32) m")
    if uv.shape != metry.shape or not np.all((uv >= 0) & (uv <= 1)):
        raise ValueError("Błędne UV siatki")
    return (metry.astype("<i4").view("<u4") << 14
            | np.rint(uv * 16383).astype("<u4"))


def spakuj(vertices, faces, uv=None):
    """Osiem kolumn wierzchołka jak ModelVertex w models.glsl i trójkąty.

    Zapisuje różnice sąsiednich liczb, i to bajtami: najpierw wszystkie
    najmłodsze. Punkty zaokrągla do 1/8192 m, miejsca do 1/4096 m.
    """
    def column(values):
        change = np.diff(np.asarray(values).astype("<u4"), prepend=np.uint32(0))
        return change.astype("<u4").view("u1").reshape(-1, 4).T.tobytes()

    words = vertices.view("<u4").reshape(-1, 8)
    steps = {0: 8192, 1: 8192, 2: 8192, 4: 4096, 5: 4096}
    if uv is not None:
        miejsca = zakoduj_uv(vertices["place"], uv)
        words = words.copy()
        words[:, 4:6] = miejsca
        del steps[4], steps[5]
    columns = [
        column(np.rint(words[:, i].copy().view("<f4").astype(float)
                       * steps[i]).astype("<i4") if i in steps
               else words[:, i]) for i in range(8)]
    return zlib.compress(b"".join(columns) + column(faces.ravel()), 9)


def zapisz(nazwa, mesh, ao=True, uv=None):
    """Zapisuje model gry; zwraca go, żeby można było z niego budować."""
    light = zacienienie(mesh) if ao else np.ones(len(mesh.points))
    normal = mesh.normals / np.abs(mesh.normals).sum(1, keepdims=True)
    x, y = normal[:, 0], normal[:, 1]
    below = normal[:, 2] < 0
    sign = lambda v: np.where(v >= 0, 1.0, -1.0)
    x, y = (np.where(below, (1 - np.abs(y)) * sign(x), x),
            np.where(below, (1 - np.abs(x)) * sign(y), y))
    data = np.zeros(len(mesh.points), dtype=[
        ("point", "<f4", 3), ("normal", "<i2", 2), ("place", "<f4", 2),
        ("color", "u1", 4), ("material", "u1", 4)])
    data["point"] = mesh.points
    data["normal"] = np.rint(np.stack([x, y], 1) * 32767)
    data["place"] = mesh.places
    data["color"][:, :3] = np.rint(np.sqrt(mesh.colors) * 255)
    data["color"][:, 3] = np.rint(light * 255)
    data["material"][:, 0] = mesh.materials
    data["material"][:, 1:3] = np.clip(np.rint(mesh.panels * 10), 0, 255)
    wersja = VERSION if uv is None else VERSION_UV
    blok = spakuj(data, mesh.faces, uv)
    FOLDER.mkdir(exist_ok=True)
    with open(FOLDER / f"{nazwa}.model", "wb") as file:
        file.write(struct.pack(
            "<4sIII", b"KMDL", wersja, len(data), mesh.faces.size))
        file.write(blok)
    low, high = mesh.points.min(0), mesh.points.max(0)
    print(f"{nazwa:24} {len(mesh.faces):7} trójkątów  "
          f"{np.round(high - low, 2)}")
    return mesh


if __name__ == "__main__":
    # Ściany mają patrzeć na zewnątrz, a normalne zgadzać się z nimi.
    for shape in (
            tocz([(0, 0), (1, 0), (1, 2), (0, 2)], 0, BIALY),
            skrzynka((1, 2, 3), 0, BIALY), skrzynka((1, 2, 3), 0, BIALY, 0.1),
            rura([(0, 0, 0), (0, 1, 0), (1, 1, 0)], 0.1, 0, BIALY),
            wytlocz([(0, 0), (1, 0), (1, 1), (0, 1)], 0.5, 0, BIALY, 0.1)):
        a, b, c = np.moveaxis(shape.points[shape.faces], 1, 0)
        cross = np.cross(b - a, c - a)
        volume = np.einsum("ij,ij->i", a, np.cross(b, c)).sum() / 6
        agree = np.einsum(
            "ij,ij->i", cross, shape.normals[shape.faces[:, 0]])
        assert volume > 0 and (agree > -1e-9).all(), (volume, agree.min())
    print("bryły OK")
