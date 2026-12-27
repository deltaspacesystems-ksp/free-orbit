"""Rysuje plan Przylądka Canaveral i ustawia na nim budynki.

Użycie: python narzedzia/canaveral.py

Zapisuje mods/core/sites/canaveral.plan (barwa gruntu, woda i drzewa) oraz
canaveral.json (budynki). Wszystko liczy się z szerokości i długości
geograficznej niżej, więc odległości są prawdziwe: z platformy 39A do hali
montażowej jest ponad 5 km. Brzegi są obrysowane ręcznie z dokładnością do
kilkuset metrów, a drobne zatoki dorysowuje szum.

Układ pliku .plan: "FPLN", bajt wersji 1, bok w punktach (uint16), potem zlib
z RGBA: barwa sRGB i grunt, gdzie 0 to woda, 128 ląd bez drzew, a 255 ląd
z drzewami. Czyta go SitePlan.cs. Rysujemy do krawędzi kwadratu, bo dopiero
siteplan.glsl po próbkowaniu wygasza plan wraz z odległością od platformy.
"""
import json
import math
import struct
import zlib
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SITES = Path(__file__).parent.parent / "mods/core/sites"
PAD = (28.608, -80.604)         # platforma 39A, jak w ziemia.json
HALF = 26000.0                  # m, jak PLAN_HALF w siteplan.glsl
SIDE, FINER = 2048, 2           # punkty; rysunek jest dwa razy dokładniejszy
NORTH = 110870.0                # m na stopień szerokości
EAST = 111320.0 * math.cos(math.radians(PAD[0]))

# Brzegi od północy na południe: (szerokość, długość).
ATLANTIC = [
    (28.90, -80.800), (28.80, -80.737), (28.75, -80.708), (28.70, -80.676),
    (28.655, -80.634), (28.627, -80.610), (28.608, -80.596),
    (28.590, -80.581), (28.578, -80.572), (28.560, -80.567),
    (28.545, -80.560), (28.530, -80.556), (28.515, -80.552),
    (28.491, -80.541), (28.470, -80.530), (28.458, -80.524),
    (28.450, -80.528), (28.440, -80.545), (28.428, -80.564),
    (28.417, -80.580), (28.405, -80.590), (28.385, -80.600),
    (28.350, -80.604), (28.300, -80.606)]
# Zachodni brzeg mierzei, nad rzeką Banana.
BANANA_EAST = [
    (28.300, -80.612), (28.350, -80.617), (28.385, -80.626),
    (28.405, -80.632), (28.420, -80.617), (28.435, -80.601),
    (28.460, -80.592), (28.490, -80.592), (28.520, -80.597),
    (28.545, -80.602), (28.566, -80.600), (28.580, -80.604)]
BANANA_WEST = [
    (28.586, -80.614), (28.580, -80.628), (28.555, -80.634),
    (28.525, -80.644), (28.490, -80.656), (28.455, -80.661),
    (28.420, -80.664), (28.380, -80.664), (28.300, -80.655)]
INDIAN_EAST = [
    (28.300, -80.692), (28.350, -80.706), (28.400, -80.721),
    (28.450, -80.733), (28.500, -80.741), (28.530, -80.744),
    (28.560, -80.738), (28.590, -80.733), (28.608, -80.742),
    (28.630, -80.752), (28.660, -80.768), (28.700, -80.780),
    (28.750, -80.792), (28.800, -80.808), (28.900, -80.840)]
MAINLAND = [
    (28.300, -80.710), (28.355, -80.726), (28.400, -80.746),
    (28.450, -80.764), (28.500, -80.779), (28.530, -80.789),
    (28.570, -80.798), (28.610, -80.806), (28.650, -80.826),
    (28.700, -80.846), (28.750, -80.858), (28.900, -80.890)]
# Laguna Mosquito między mierzeją a wyspą Merritt.
MOSQUITO = [
    (28.662, -80.647), (28.700, -80.686), (28.750, -80.717),
    (28.800, -80.745), (28.900, -80.808), (28.900, -80.835),
    (28.800, -80.785), (28.755, -80.765), (28.720, -80.735),
    (28.690, -80.715), (28.668, -80.672)]
BANANA_CREEK = [
    (28.597, -80.735), (28.606, -80.712), (28.603, -80.690),
    (28.607, -80.668), (28.602, -80.650), (28.605, -80.632),
    (28.612, -80.624)]
CHANNEL = [                     # do basenu przy hali montażowej
    (28.408, -80.640), (28.460, -80.625), (28.520, -80.620),
    (28.570, -80.618), (28.584, -80.628), (28.5838, -80.6445)]
PORT = [(28.409, -80.584), (28.411, -80.600), (28.413, -80.640)]

WIDE_ROADS = [
    # Kennedy Parkway z północy na południe
    [(28.72, -80.73), (28.66, -80.700), (28.625, -80.672), (28.597, -80.664),
     (28.585, -80.659), (28.555, -80.655), (28.523, -80.651),
     (28.49, -80.668), (28.45, -80.690), (28.40, -80.700), (28.30, -80.680)],
    # NASA Parkway z lądu przez wyspę na przylądek
    [(28.527, -80.800), (28.527, -80.742), (28.523, -80.682),
     (28.523, -80.651), (28.521, -80.640), (28.514, -80.600),
     (28.512, -80.570)],
    # mosty w Titusville i w Cocoa
    [(28.615, -80.81), (28.628, -80.75), (28.640, -80.690),
     (28.655, -80.66), (28.660, -80.640)],
    [(28.357, -80.73), (28.357, -80.605)],
    [(28.405, -80.75), (28.405, -80.625), (28.395, -80.604)],
    [(28.395, -80.606), (28.30, -80.609)],
    [(28.90, -80.88), (28.75, -80.866), (28.61, -80.815), (28.50, -80.788),
     (28.355, -80.735), (28.30, -80.72)]]
ROADS = [
    # Saturn Causeway i drogi do platform
    [(28.585, -80.659), (28.583, -80.640), (28.592, -80.622),
     (28.603, -80.609)],
    [(28.592, -80.622), (28.607, -80.624), (28.623, -80.622)],
    [(28.603, -80.609), (28.590, -80.594), (28.583, -80.586),
     (28.562, -80.580), (28.532, -80.568), (28.522, -80.564),
     (28.491, -80.550), (28.470, -80.541), (28.458, -80.531)],
    [(28.512, -80.570), (28.490, -80.568), (28.470, -80.562),
     (28.440, -80.572), (28.420, -80.600)],
    [(28.512, -80.570), (28.522, -80.564)],
    [(28.470, -80.562), (28.460, -80.5434), (28.458, -80.531)],
    [(28.597, -80.664), (28.606, -80.682), (28.615, -80.690)]]
CRAWLERWAY = [
    (28.6045, -80.604), (28.6005, -80.6055), (28.5945, -80.6160),
    (28.5880, -80.6330), (28.5862, -80.6420), (28.5862, -80.6494)]
CRAWLERWAY_B = [
    (28.5945, -80.6160), (28.6010, -80.6215), (28.6150, -80.6212),
    (28.6236, -80.6208)]

# Platformy: szerokość, długość, promień placu, m.
PADS = {
    "39A": (28.608, -80.604, 330), "39B": (28.6272, -80.6208, 330),
    "41": (28.5834, -80.5830, 210), "40": (28.5620, -80.5772, 200),
    "37": (28.5317, -80.5650, 230), "34": (28.5218, -80.5614, 120),
    "20": (28.5122, -80.5567, 90), "19": (28.5068, -80.5541, 90),
    "16": (28.5017, -80.5519, 100), "15": (28.4964, -80.5494, 90),
    "14": (28.4911, -80.5469, 90), "13": (28.4859, -80.5444, 150),
    "12": (28.4806, -80.5420, 90), "11": (28.4754, -80.5395, 90),
    "36": (28.4707, -80.5379, 210), "46": (28.4585, -80.5284, 110)}
RUNWAY = (28.6150, -80.6945, 330, 4572, 91)     # środek, kurs, m
SKID_STRIP = (28.4677, -80.5667, 310, 3048, 61)

TOWNS = [                       # środek i połowy boków, m
    (28.612, -80.822, 1700, 4200), (28.360, -80.612, 500, 5200),
    (28.392, -80.610, 700, 1600), (28.370, -80.690, 1300, 3500),
    (28.36, -80.745, 1500, 3500)]
INDUSTRY = [
    (28.5860, -80.6530, 750, 700), (28.5235, -80.6490, 1500, 700),
    (28.5235, -80.6830, 450, 300), (28.487, -80.572, 900, 700),
    (28.409, -80.607, 1300, 450)]


def place(lat, lon):
    """Metry na wschód i na północ od platformy."""
    return (lon - PAD[1]) * EAST, (lat - PAD[0]) * NORTH


def dots(points, scale):
    return [
        ((east + HALF) * scale, (HALF - north) * scale)
        for east, north in (place(*point[:2]) for point in points)]


def smooth_noise(size, cells, random):
    """Gładki szum około -1..1 o podanej liczbie fal na bok."""
    grid = random.random((cells, cells)).astype(np.float32) * 2 - 1
    return np.asarray(Image.fromarray(grid).resize(
        (size, size), Image.BICUBIC))


def layered(size, cells, octaves, random):
    return sum(
        smooth_noise(size, cells << i, random) * 0.55 ** i
        for i in range(octaves))


def draw(size, scale, *shapes):
    """Maska 0..1 z wielokątów (True) i łamanych o szerokości w m."""
    image = Image.new("L", (size, size), 0)
    pen = ImageDraw.Draw(image)
    for points, width, value in shapes:
        at = dots(points, scale)
        if width is None:
            pen.polygon(at, fill=value)
            continue
        thick = max(1, round(width * scale))
        pen.line(at, fill=value, width=thick, joint="curve")
        for x, y in (at[0], at[-1]):
            r = thick / 2
            pen.ellipse((x - r, y - r, x + r, y + r), fill=value)
    return np.asarray(image, np.float32) / 255


def bent(mask, reach, random):
    """Przesuwa brzegi o szum, żeby nie były złożone z odcinków."""
    size = len(mask)
    y, x = np.mgrid[:size, :size]
    dx = layered(size, 60, 5, random) * reach
    dy = layered(size, 60, 5, random) * reach
    return mask[
        np.clip(y + dy, 0, size - 1).astype(int),
        np.clip(x + dx, 0, size - 1).astype(int)]


def strip(lat, lon, course, length, wide):
    """Końce pasa startowego i jego szerokość."""
    turn = math.radians(course)
    north = math.cos(turn) * length / 2 / NORTH
    east = math.sin(turn) * length / 2 / EAST
    return [(lat - north, lon - east), (lat + north, lon + east)], wide


def shores(size, scale, random):
    """Ląd 0..1 razem z groblami i kanałami."""
    far = 28.90, 28.30
    land = draw(
        size, scale,
        # mierzeja, wyspa Merritt i stały ląd
        (ATLANTIC + BANANA_EAST + BANANA_WEST + INDIAN_EAST, None, 255),
        (MAINLAND + [(far[0], -81.2), (far[1], -81.2)], None, 255),
        (MOSQUITO, None, 0))
    land = bent(land, 75 * scale, random)
    # Atlantyk wygładza swój brzeg, więc plaża zostaje równa.
    ocean = draw(size, scale, (
        ATLANTIC + [(far[1], -80.2), (far[0], -80.2)], None, 255))
    beach = draw(size, scale, (ATLANTIC, 420, 255))
    land = np.where(beach > 0, 1 - ocean, land)
    creek = bent(draw(
        size, scale, (BANANA_CREEK, 520, 255)), 160 * scale, random)
    land *= 1 - creek
    # Moczary Merritt: setki płytkich stawów.
    ponds = layered(size, 90, 4, random)
    marsh = draw(size, scale, ([
        (28.74, -80.76), (28.70, -80.70), (28.655, -80.645),
        (28.628, -80.628), (28.612, -80.640), (28.612, -80.70),
        (28.64, -80.735)], None, 255))
    land *= 1 - (ponds > 0.62) * (marsh > 0)
    return land, ocean


def solid_ground(size, scale):
    """Groble, nasypy i platformy, które zawsze są lądem."""
    shapes = [(road, 55, 255) for road in WIDE_ROADS]
    shapes += [(road, 45, 255) for road in ROADS]
    shapes += [(CRAWLERWAY, 130, 255), (CRAWLERWAY_B, 130, 255)]
    shapes += [(strip(*s)[0], s[4] + 260, 255) for s in (RUNWAY, SKID_STRIP)]
    shapes += [
        ([(lat, lon)] * 2, 2.6 * r, 255) for lat, lon, r in PADS.values()]
    shapes += [
        (box(lat, lon, 0.7 * wide, 0.7 * high), None, 255)
        for lat, lon, wide, high in INDUSTRY]
    return draw(size, scale, *shapes)


def box(lat, lon, wide, high):
    north, east = high / NORTH, wide / EAST
    return [
        (lat + north, lon - east), (lat + north, lon + east),
        (lat - north, lon + east), (lat - north, lon - east)]


def paint():
    random = np.random.default_rng(39)
    size = SIDE * FINER
    scale = size / (2 * HALF)
    land, ocean = shores(size, scale, random)
    land = np.maximum(land, solid_ground(size, scale))
    water = draw(
        size, scale, (CHANNEL, 70, 255), (PORT, 230, 255),
        ([(28.5838, -80.6445)] * 2, 330, 255))
    land *= 1 - water

    def mix(under, color, part):
        part = np.clip(part, 0, 1)[..., None]
        return under * (1 - part) + np.array(color, np.float32) * part

    broad = layered(size, 26, 7, random)
    fine = layered(size, 400, 3, random)
    # Zarośla palmowe, sosny i jaśniejsze trawy.
    color = np.empty((size, size, 3), np.float32)
    color[:] = (74, 82, 48)
    color = mix(color, (46, 58, 34), 0.5 + 0.9 * broad)
    color = mix(color, (112, 108, 70), 0.9 * fine - 0.25)
    wood = np.clip(0.55 + 0.9 * broad + 0.3 * fine, 0, 1)
    # Mokradła wzdłuż rzek są brunatne.
    soaked = np.asarray(Image.fromarray(
        (land * 255).astype(np.uint8)).filter(
            ImageFilter.GaussianBlur(350 * scale)), np.float32) / 255
    wet = np.clip((0.86 - soaked) * 4, 0, 1) * np.clip(0.8 + broad, 0, 1)
    color = mix(color, (88, 82, 50), 0.8 * wet)
    wood *= 1 - 0.85 * wet

    town = draw(size, scale, *((box(*area), None, 255) for area in TOWNS))
    town = bent(town, 700 * scale, random)
    y, x = np.mgrid[:size, :size]
    street = ((x % round(105 * scale) < 2) | (y % round(160 * scale) < 2))
    color = mix(color, (112, 112, 94), town * (0.45 + 0.35 * fine))
    color = mix(color, (150, 148, 144), 0.8 * town * street)
    wood *= 1 - 0.75 * town
    # Trawniki między budynkami nie kończą się równą krawędzią.
    trade = draw(
        size, scale, *((box(*area), None, 255) for area in INDUSTRY))
    trade = np.asarray(Image.fromarray(
        (trade * 255).astype(np.uint8)).filter(
            ImageFilter.GaussianBlur(170 * scale)), np.float32) / 255
    trade = np.clip((trade + 0.45 * broad + 0.2 * fine - 0.4) * 5, 0, 1)
    color = mix(color, (92, 98, 60), 0.65 * trade)
    wood *= 1 - trade

    dunes = draw(size, scale, (ATLANTIC, 330, 255))
    color = mix(color, (136, 128, 92), 0.55 * dunes)
    wood *= 1 - dunes
    sand = draw(size, scale, (ATLANTIC, 110, 255))
    color = mix(color, (214, 202, 172), sand)

    def line(points, width, tone, part=1.0):
        nonlocal color, wood
        shape = draw(size, scale, (points, width, 255))
        color = mix(color, tone, shape * part)
        around = draw(size, scale, (points, width + 50, 255))
        wood = wood * (1 - around)

    for lat, lon, radius in PADS.values():
        line([(lat, lon)] * 2, 2 * radius + 160, (110, 110, 72), 0.8)
        line([(lat, lon)] * 2, 0.9 * radius, (158, 154, 144))
    for road in WIDE_ROADS:
        line(road, 28, (112, 110, 106))
    for road in ROADS:
        line(road, 16, (120, 118, 112))
    for way in (CRAWLERWAY, CRAWLERWAY_B):
        line(way, 62, (112, 108, 74))
        line(way, 40, (176, 164, 138))
    for runway in (RUNWAY, SKID_STRIP):
        ends, wide = strip(*runway)
        line(ends, wide + 170, (106, 112, 66))
        line(ends, wide, (166, 163, 154))

    # Woda: rzeki płytkie i zielonkawe, ocean ciemnieje od brzegu.
    away = np.asarray(Image.fromarray(
        (land * 255).astype(np.uint8)).filter(
            ImageFilter.GaussianBlur(500 * scale)), np.float32) / 255
    sea = np.empty_like(color)
    sea[:] = (20, 52, 66)
    sea = mix(sea, (34, 72, 76), 1.6 * away)
    sea = mix(sea, (38, 58, 52), (1 - ocean) * 0.8)
    color = color * land[..., None] + sea * (1 - land[..., None])

    ground = land * (128 + 127 * wood)
    whole = np.dstack((color, ground)).clip(0, 255)
    whole = whole.reshape(
        SIDE, FINER, SIDE, FINER, 4).mean((1, 3)) + 0.5
    return whole.astype(np.uint8)


# --- budynki

def stand(model, lat, lon, **more):
    east, north = place(lat, lon)
    return {"model": model, "east": round(east), "north": round(north),
            **more}


def around(lat, lon, *buildings):
    """Budynki ustawione względem miejsca: (model, wschód, północ, reszta).
    """
    east, north = place(lat, lon)
    return [
        {"model": model, "east": round(east + x, 1),
         "north": round(north + y, 1), **more}
        for model, x, y, more in buildings]


def along(model, points, length, **more):
    """Układa odcinki modelu wzdłuż łamanej; oś odcinka to północ."""
    result = []
    at = [place(*point) for point in points]
    for (x0, y0), (x1, y1) in zip(at, at[1:]):
        reach = math.hypot(x1 - x0, y1 - y0)
        count = max(1, round(reach / length))
        turn = -math.degrees(math.atan2(x1 - x0, y1 - y0))
        dx, dy = (x1 - x0) / count, (y1 - y0) / count
        result.append({
            "model": model, "east": round(x0 + dx / 2, 1),
            "north": round(y0 + dy / 2, 1), "turn": round(turn, 1),
            "count": count, "stepEast": round(dx, 2),
            "stepNorth": round(dy, 2), **more})
    return result


def runway(lat, lon, course, length, wide):
    """Pas startowy z odcinków po 250 m i progów na końcach."""
    ends, _ = strip(lat, lon, course, length, wide)
    (x0, y0), (x1, y1) = (place(*end) for end in ends)
    count = round(length / 250)
    dx, dy = (x1 - x0) / count, (y1 - y0) / count
    turn = -course
    return [
        {"model": "pas-startowy", "east": round(x0 + dx / 2, 1),
         "north": round(y0 + dy / 2, 1), "turn": turn, "count": count,
         "stepEast": round(dx, 2), "stepNorth": round(dy, 2)},
        {"model": "pas-prog", "east": round(x0 - dx * 0.2, 1),
         "north": round(y0 - dy * 0.2, 1), "turn": turn},
        {"model": "pas-prog", "east": round(x1 + dx * 0.2, 1),
         "north": round(y1 + dy * 0.2, 1), "turn": turn + 180}]


CARS = ["#8C1F1B", "#D8D8D4", "#2B4C7E", "#1E2022", "#9A9C9E", "#C9C4B4"]


def parked(east, north, count, turn=0):
    """Rząd samochodów na parkingu 60 x 40 m."""
    return [
        ("samochod", east - 20.25 + 2.7 * (3 * i + i % 2),
         north + (8 if i % 2 else -8),
         {"tint": CARS[(i * 5 + int(east)) % 6],
          "turn": 180 * (i // 2 % 2)})
        for i in range(count)]


def tanks(side=1):
    """Zbiorniki paliwa i tlenu, które stoją przy dużych platformach."""
    return [
        ("kula-paliwowa", 330 * side, 190, {}),
        ("kula-paliwowa", -330 * side, 200, {"turn": 35}),
        ("zbiorniki-stojace", 250 * side, 60, {"turn": 90}),
        ("zbiorniki-lezace", -230 * side, 70, {}),
        ("wieza-cisnien", -190 * side, 150, {}),
        ("rurociag", 126 * side, 95, {}),
        ("rurociag", -126 * side, 60, {}),
        ("transformatory", 190 * side, -90, {}),
        ("cysterna", 200 * side, 82, {"turn": 20})]


def masts(wide, deep, size=1.0):
    return [
        ("maszt-odgromowy", x * wide, y * deep, {"scale": size})
        for x in (-1, 1) for y in (-1, 1)]


def buildings():
    result = around(
        *PADS["39A"][:2],
        ("wyrzutnia-duza", 0, 0, {}),
        ("wieza-obslugi", 22, 0, {"up": 12}),
        *masts(86, 70), *tanks(),
        ("hangar", -120, -520, {"turn": 90, "scale": 1.5}),
        ("magazyn", -210, -60, {}), ("magazyn", -210, -120, {}),
        ("bunkier", 170, -230, {"turn": 90}),
        ("reflektory", 95, -150, {"turn": 30}),
        ("reflektory", -95, -150, {"turn": -30}),
        ("straznica", 60, -560, {}),
        ("ogrodzenie", -425, 400, {"count": 18, "stepEast": 50}),
        ("ogrodzenie", 450, 375, {
            "turn": 90, "count": 16, "stepNorth": -50}),
        ("ogrodzenie", -450, 375, {
            "turn": 90, "count": 16, "stepNorth": -50}))
    result += around(
        *PADS["39B"][:2],
        ("wyrzutnia-duza", 0, 0, {}),
        ("maszt-odgromowy", 0, 95, {"scale": 1.6}),
        ("maszt-odgromowy", 95, -60, {"scale": 1.6}),
        ("maszt-odgromowy", -95, -60, {"scale": 1.6}),
        *tanks(-1), ("magazyn", 210, -60, {}),
        ("straznica", 60, -480, {}),
        ("ogrodzenie", -425, 400, {"count": 18, "stepEast": 50}))
    for way in (CRAWLERWAY, CRAWLERWAY_B):
        result += along("droga-transportera", way, 100)
    result.append(stand("transporter", 28.5915, -80.6240, turn=70))

    # Hala montażowa, centrum kontroli i ich sąsiedztwo.
    result += around(
        28.5861, -80.6513,
        ("hala-montazowa", 0, 0, {"turn": 90}),
        ("centrum-kontroli", 175, -150, {"turn": 0}),
        ("hangar", -330, 210, {"scale": 1.6}),
        ("hangar", -330, 90, {"scale": 1.6}),
        ("hangar", -330, -30, {"scale": 1.6}),
        ("magazyn", -210, -260, {}), ("magazyn", -150, -260, {}),
        ("magazyn", -90, -260, {}),
        ("biurowiec", 10, -330, {}), ("biurowiec", 90, -330, {}),
        ("biurowiec", -420, -330, {"turn": 90}),
        ("parking", -160, -350, {}), ("parking", -230, -350, {}),
        ("parking", 180, -330, {}), ("parking", 250, -330, {}),
        *parked(-160, -350, 6), *parked(-230, -350, 5),
        *parked(180, -330, 6), *parked(250, -330, 4),
        ("kula-paliwowa", 330, 320, {"scale": 0.7}),
        ("transformatory", 290, 180, {}),
        ("wieza-cisnien", -430, 290, {}),
        ("maszty-flag", 610, -480, {}),
        ("zegar-startowy", 640, -495, {"turn": 150}),
        ("trybuna", 590, -580, {"turn": 150}),
        ("antena-srednia", 540, -640, {"turn": 60}),
        ("straznica", -520, -120, {"turn": 90}))

    # Strefa przemysłowa: dawne centrum załóg i siedziba.
    result += around(
        28.5235, -80.6480,
        ("biurowiec", 0, 0, {"scale": 1.9, "tint": "#D7D2C6"}),
        ("biurowiec", 190, 0, {"scale": 1.6}),
        ("hangar", 350, 40, {"scale": 2.0}),
        ("hangar", 480, 40, {"scale": 2.0}),
        ("hala-pionowa", 610, 40, {"scale": 0.6}),
        ("magazyn", -160, -120, {}), ("magazyn", -100, -120, {}),
        ("biurowiec", -330, 30, {"scale": 1.4, "turn": 90}),
        ("parking", -60, 110, {}), ("parking", 10, 110, {}),
        ("parking", 80, 110, {}), ("parking", 150, 110, {}),
        *parked(-60, 110, 6), *parked(10, 110, 6), *parked(80, 110, 5),
        ("wieza-cisnien", 420, -190, {}),
        ("antena-duza", -700, -260, {"turn": 40}),
        ("antena-duza", -790, -260, {"turn": 40}),
        ("radar-kopula", -640, -180, {}))

    # Centrum dla zwiedzających z ogrodem rakiet.
    result += around(
        28.5235, -80.6825,
        ("hangar", 0, 0, {"scale": 2.4, "tint": "#C9793A"}),
        ("biurowiec", -150, -20, {"scale": 1.2}),
        ("zbiornik-pionier", 90, 60, {}), ("zbiornik-iskra", 115, 60, {}),
        ("zbiornik-jaskolka", 140, 60, {}),
        ("rakieta-stala-duza", 165, 60, {}),
        ("maszty-flag", 60, -70, {}),
        ("parking", -90, -140, {}), ("parking", -20, -140, {}),
        ("parking", 50, -140, {}), ("parking", 120, -140, {}),
        *parked(-90, -140, 6), *parked(-20, -140, 6),
        *parked(50, -140, 6), *parked(120, -140, 5))

    # Czynne wyrzutnie sił kosmicznych.
    result += around(
        *PADS["41"][:2],
        ("wyrzutnia-mala", 0, 0, {"scale": 1.4}), *masts(62, 62),
        *tanks(), ("hala-pionowa", -40, -560, {}),
        ("tory", 0, -110, {"count": 8, "stepNorth": -50}))
    result += around(
        *PADS["40"][:2],
        ("wyrzutnia-mala", 0, 0, {"scale": 1.3}), *masts(75, 75, 0.9),
        ("wieza-obslugi", 26, 8, {"scale": 0.8}), *tanks(-1),
        ("hangar", -20, -230, {"scale": 1.7}),
        ("tory", 0, -90, {"count": 2, "stepNorth": -50}))
    result += around(
        *PADS["37"][:2],
        ("wyrzutnia-mala", 0, 0, {"scale": 1.4}), *masts(80, 60),
        ("wieza-obslugi", 24, 0, {}), *tanks(),
        ("hangar", -330, -420, {"scale": 2.0, "turn": 90}))
    result += around(
        *PADS["36"][:2],
        ("wyrzutnia-mala", 0, 0, {"scale": 1.4}), *masts(85, 85, 1.2),
        ("wieza-obslugi", 24, 0, {}), *tanks(-1),
        ("hangar", -260, -40, {"scale": 2.4}))
    result += around(
        *PADS["46"][:2],
        ("wyrzutnia-mala", 0, 0, {}), *masts(40, 40, 0.6),
        ("magazyn", -90, 0, {}))
    # Lądowiska pierwszych członów tam, gdzie kiedyś stała platforma 13.
    result += around(
        *PADS["13"][:2],
        ("ladowisko", 0, 0, {"scale": 2.0}),
        ("ladowisko", 110, 290, {"scale": 2.0}),
        ("magazyn", -170, 40, {}))
    # Stare wyrzutnie: beton, bunkier i nic więcej.
    for name in ("34", "20", "19", "16", "15", "14", "12", "11"):
        result += around(
            *PADS[name][:2],
            ("plac-beton", 0, 0, {}), ("plac-beton", 50, 0, {}),
            ("bunkier", -190, -30, {"turn": 90}))

    result.append(stand("latarnia-morska", 28.4604, -80.5434))
    result += around(
        28.487, -80.572,
        *(("hangar", 130 * (i % 5) - 260, 170 * (i // 5) - 80,
           {"scale": 1.5}) for i in range(10)),
        ("biurowiec", -430, 0, {"turn": 90}), ("parking", -430, 90, {}),
        *parked(-430, 90, 6), ("wieza-cisnien", 420, 120, {}))
    result += runway(*RUNWAY)
    result += runway(*SKID_STRIP)
    result += around(
        28.6090, -80.6870,
        ("hangar", 0, 0, {"scale": 2.0, "turn": 60}),
        ("magazyn", 90, -60, {}), ("radar-kopula", -110, 130, {}),
        ("wieza-obslugi", -60, 60, {"scale": 0.4}))
    result += around(
        28.4720, -80.5620,
        ("hangar", 0, 0, {"scale": 1.6, "turn": 50}),
        ("hangar", 90, -70, {"scale": 1.6, "turn": 50}))
    # Port: magazyny przy nabrzeżu.
    result += around(
        28.4128, -80.6100,
        *(("magazyn", 90 * i - 400, 60, {"scale": 1.6})
          for i in range(10)),
        ("zbiorniki-stojace", 560, 80, {"scale": 1.6}),
        ("hala-pionowa", -560, 90, {"scale": 0.45}))
    return result


def main():
    plan = paint()
    packed = zlib.compress(
        np.diff(plan.astype(np.uint8), axis=1, prepend=np.uint8(0))
        .transpose(2, 0, 1).tobytes(), 9)
    (SITES / "canaveral.plan").write_bytes(
        b"FPLN" + struct.pack("<BH", 1, SIDE) + packed)
    rows = ",\n".join(
        "    " + json.dumps(row, ensure_ascii=False).replace(
            "{", "{ ").replace("}", " }") for row in buildings())
    (SITES / "canaveral.json").write_text(
        '{\n  // Robi go narzedzia/canaveral.py.\n  "plan": "canaveral",\n'
        f'  "buildings": [\n{rows}\n  ]\n}}\n',
        encoding="utf-8", newline="\n")
    print(f"plan {len(packed) / 1e6:.1f} MB, wierszy budynków "
          f"{rows.count(chr(10)) + 1}")
    return plan


if __name__ == "__main__":
    main()
