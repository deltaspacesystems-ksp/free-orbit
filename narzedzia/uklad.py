"""Orbity, obroty, promienie i masy ciał gry z danych JPL.

  python -I uklad.py folder_z_jpl.py mods/core/bodies JplVectors.cs

Zmienia w plikach ciał "radius", "surfaceGravity", "orbit" i "spin", a resztę
i komentarze zostawia. Ciało bez pliku dostaje nowy. JplVectors.cs to
położenia, z którymi SelfCheck porównuje ruch policzony przez grę.

Układ gry: ekliptyka J2000 to płaszczyzna XY, +Y to punkt równonocy, +X
długość 90 stopni, a biegun północny -Z.
"""
import json
import pathlib
import re
import sys

import numpy as np

from jpl import BODIES, EPOCHS, SMALL, START

G = 6.6743e-20          # km³/(kg s²)
J2000 = 2451545.0
OBLIQUITY = np.radians(84381.448 / 3600)
STAR = "slonce"

# Nowe ciała: nazwa, promień w km, kolor, półosie bryły w km albo None,
# a na końcu gęstość w g/cm³ dla tych, których masy nikt nie zmierzył.
NEW = {
    "deimos": ("Deimos", 6.2, "#5A544C", (8.04, 5.89, 5.11), None),
    "amaltea": ("Amalthea", 83.5, "#6B3A28", (125, 73, 64), None),
    "himalia": ("Himalia", 85, "#4A4744", (102, 75, 75), None),
    "tebe": ("Thebe", 49.3, "#5A4438", (58, 49, 42), None),
    "mimas": ("Mimas", 198.2, "#B9B8B4", None, None),
    "hyperion": ("Hyperion", 135, "#8E7B68", (180.1, 133, 102.7), None),
    "febe": ("Phoebe", 106.5, "#4A4846", (109.4, 108.5, 101.8), None),
    "janus": ("Janus", 89.5, "#B5B1AA", (101.7, 93, 76.3), None),
    "ariel": ("Ariel", 578.9, "#9C9893", None, None),
    "umbriel": ("Umbriel", 584.7, "#66635F", None, None),
    "tytania": ("Titania", 788.9, "#8C8580", None, None),
    "oberon": ("Oberon", 761.4, "#7E7672", None, None),
    "miranda": ("Miranda", 235.8, "#928F8B", None, None),
    "puk": ("Puck", 81, "#55534F", None, 1.3),
    "nereida": ("Nereid", 170, "#67645F", None, 1.5),
    "larysa": ("Larissa", 97, "#56524D", (108, 102, 84), None),
    "proteusz": ("Proteus", 210, "#524E49", (218, 208, 201), None),
    "nix": ("Nix", 19, "#B3AFAA", (24.8, 16.6, 15.6), None),
    "hydra": ("Hydra", 18.5, "#BDBBB8", (25.4, 18, 15.5), None),
    "wanth": ("Vanth", 221, "#6B625A", None, None),
    "dysnomia": ("Dysnomia", 308, "#5B5550", None, 1.0),
    "weywot": ("Weywot", 100, "#5E5046", None, None),
    "pallas": ("Pallas", 256.5, "#6A6A68", (284, 266, 224), None),
    "junona": ("Juno", 123.3, "#8D7C6A", (144, 125, 111), None),
    "higieja": ("Hygiea", 217, "#4B4A48", (225, 215, 212), None),
    "psyche": ("Psyche", 111, "#7C736A", (139, 119, 85.5), None),
    "lutecja": ("Lutetia", 49, "#7B7267", (60.5, 50.5, 37.5), None),
    "dawida": ("Davida", 135.2, "#4C4A47", (179, 147, 127), None),
    "ida": ("Ida", 15.7, "#85776A", (29.9, 12.7, 9.3), None),
    "matylda": ("Mathilde", 26.4, "#3C3A38", (33, 24, 23), None),
    "eros": ("Eros", 8.42, "#8D7862", (17.2, 5.6, 5.6), None),
    "interamnia": ("Interamnia", 166, "#474644", (181, 174, 155), None),
    "gaspra": ("Gaspra", 6.1, "#8B7C6B", (9.1, 5.25, 4.45), 2.7),
    "itokawa": ("Itokawa", 0.165, "#7E7365", (0.268, 0.147, 0.104), None),
    "didymos": ("Didymos", 0.38, "#7C6E60", (0.399, 0.392, 0.38), None),
    "apophis": ("Apophis", 0.17, "#857562", (0.225, 0.15, 0.14), 2.7),
    "ryugu": ("Ryugu", 0.448, "#363534", (0.502, 0.49, 0.438), None),
    "chiron": ("Chiron", 98, "#5C5C5B", (126, 109, 68), 1.1),
    "chariklo": ("Chariklo", 125, "#50483F", (143.8, 135.2, 99.1), 1.0),
    "orkus": ("Orcus", 458, "#8A8886", None, None),
    "haumea": ("Haumea", 798, "#C9CCCE", (1161, 852, 513), None),
    "eris": ("Eris", 1163, "#DAD7D2", None, None),
    "makemake": ("Makemake", 715, "#C3A189", None, 2.02),
    "sedna": ("Sedna", 498, "#8E5238", None, 2.0),
    "quaoar": ("Quaoar", 545, "#7A5A46", None, None),
    "gonggong": ("Gonggong", 615, "#83503B", None, 1.75),
    "arrokoth": ("Arrokoth", 9.1, "#6E3F2C", (17.5, 9.7, 5), 0.5),
    "encke": ("Encke", 2.4, "#3A3632", (3.0, 2.3, 2.1), 0.5),
    "tempel": ("Tempel 1", 3.0, "#38342F", (3.7, 3.0, 2.5), 0.5),
    "wild": ("Wild 2", 2.0, "#35322E", (2.75, 2.0, 1.65), 0.5),
    "hartley": ("Hartley 2", 0.58, "#3B3733", (1.15, 0.45, 0.45), 0.3),
    "borrelly": ("Borrelly", 2.17, "#33302C", (4, 1.6, 1.6), 0.5),
    "hale-bopp": ("Hale-Bopp", 30, "#3A3733", (34, 29, 27), 0.5),
}

# Numery w jądrach NAIF dla ciał, których numer jest inny niż w Horizons.
NAIF = {
    "ceres": 2000001, "pallas": 2000002, "junona": 2000003, "westa": 2000004,
    "higieja": 2000010, "psyche": 2000016, "lutecja": 2000021,
    "eros": 2000433, "dawida": 2000511, "interamnia": 2000704,
    "itokawa": 2025143, "gaspra": 9511010, "ida": 2431010,
    "didymos": 920065803, "quaoar": 920050000, "orkus": 920090482,
    "haumea": 20136108, "eris": 20136199, "tempel": 1000093,
    "borrelly": 1000005, "wanth": 120090482, "weywot": 120050000,
}

# Spłaszczenie grawitacji J2 i promień, km, dla którego je podano; z tych
# samych rozwiązań JPL co masy (DE440, JUP365, SAT441, URA182, NEP097).
J2 = {
    "ziemia": (1.0826e-3, 6378.137), "ksiezyc": (2.0321e-4, 1738),
    "mars": (1.9566e-3, 3396.19), "jowisz": (1.4696e-2, 71492),
    "saturn": (1.6291e-2, 60330), "uran": (3.5107e-3, 25559),
    "neptun": (3.4084e-3, 25225),
}

# Księżyce bez pomiaru osi: doba w godzinach; None = zawsze ta sama strona.
UNKNOWN_SPIN = {
    "himalia": 7.7819, "nereida": 11.594, "hyperion": 13 * 24,
    "febe": 9.2735, "nix": 43.9, "hydra": 10.31, "wanth": None,
    "dysnomia": None, "weywot": None,
}
MOONS_OF_DWARFS = {
    "wanth": "orkus", "dysnomia": "eris", "weywot": "quaoar"}


def kernel(text):
    """Zmienne z jądra NAIF; wygrywa ostatnie przypisanie."""
    data = " ".join(re.findall(
        r"\\begindata(.*?)(?=\\begintext|\Z)", text, re.S))
    found = {}
    for name, value in re.findall(r"(\w+)\s*=\s*\(([^)]*)\)", data):
        try:
            found[name] = [float(v.replace("D", "E")) for v in value.split()]
        except ValueError:
            pass
    return found


def vectors(path):
    """Położenia (km) i prędkości (km/s) w układzie gry, wiersz na chwilę."""
    text = path.read_text("utf8").split("$$SOE")[1].split("$$EOE")[0]
    rows = [[float(v) for v in line.split(",")[2:8]]
            for line in text.strip().splitlines()]
    return [(to_game(np.array(r[:3])), to_game(np.array(r[3:])))
            for r in rows]


def to_game(ecliptic):
    return np.array([ecliptic[1], ecliptic[0], -ecliptic[2]])


def equatorial(ra, dec):
    """Kierunek o rektascensji i deklinacji w stopniach w układzie gry."""
    a, d = np.radians([ra, dec])
    x, y, z = np.cos(d) * np.cos(a), np.cos(d) * np.sin(a), np.sin(d)
    c, s = np.cos(OBLIQUITY), np.sin(OBLIQUITY)
    return to_game(np.array([x, c * y + s * z, c * z - s * y]))


NORTH, ZERO = np.array([0, 0, -1.0]), np.array([0, 1.0, 0])


def angle(value):
    return round(float(np.degrees(value)) % 360, 9)


def orbit(position, velocity, mu):
    """Pola BodyOrbit z położenia i prędkości; odwrotność Start()."""
    spin = np.cross(position, velocity)
    north = spin / np.linalg.norm(spin)
    aside = np.cross(NORTH, ZERO)
    away = np.linalg.norm(position)
    toward = np.cross(velocity, spin) / mu - position / away
    e = np.linalg.norm(toward)
    a = 1 / (2 / away - velocity @ velocity / mu)
    inclination = np.arctan2(
        np.linalg.norm(np.cross(NORTH, north)), north @ NORTH)
    node = np.cross(NORTH, north)
    node = node / np.linalg.norm(node)
    ahead = np.cross(north, node)
    periapsis = np.arctan2(toward @ ahead, toward @ node)
    place = np.arctan2(position @ ahead, position @ node)
    return {
        "distance": float(f"{a * 1000:.13g}"),
        "eccentricity": round(float(e), 12),
        "inclination": angle(inclination),
        "node": angle(np.arctan2(node @ aside, node @ ZERO)),
        "periapsis": angle(periapsis),
        "phase": angle(place - periapsis),
    }


def spin_from(pole, meridian, day):
    """Pola Spin z bieguna, kierunku południka 0 i doby w sekundach."""
    start = ZERO - pole * (ZERO @ pole)
    start /= np.linalg.norm(start)
    return {
        "day": round(float(day), 6),
        "tilt": angle(np.arccos(np.clip(pole @ NORTH, -1, 1))),
        "winterAt": angle(np.arctan2(pole[0], pole[1])),
        "phase": angle(np.arctan2(
            meridian @ np.cross(pole, start), meridian @ start)),
    }


def nutation(pck, number, days):
    """Drobne wahania osi: sumy sinusów z raportu IAU."""
    planet = number // 100 if 100 < number < 1000 else 0
    angles = pck.get(f"BODY{planet}_NUT_PREC_ANGLES", [])
    degree = int(pck.get(f"BODY{planet}_MAX_PHASE_DEGREE", [1])[0]) + 1
    centuries = days / 36525
    phases = np.radians([
        sum(c * centuries ** i for i, c in enumerate(angles[k:k + degree]))
        for k in range(0, len(angles), degree)])

    def total(kind, wave):
        parts = pck.get(f"BODY{number}_NUT_PREC_{kind}", [])
        return sum(p * wave(q) for p, q in zip(parts, phases))
    return total("RA", np.sin), total("DEC", np.cos), total("PM", np.sin)


def measured_spin(pck, number):
    """Obrót z raportu IAU, czyli z jądra pck00011."""
    if f"BODY{number}_POLE_RA" not in pck:
        return None
    days = START - J2000
    centuries = days / 36525
    more = nutation(pck, number, days)

    def poly(kind, time):
        values = pck[f"BODY{number}_{kind}"]
        return sum(v * time ** i for i, v in enumerate(values))
    ra = poly("POLE_RA", centuries) + more[0]
    dec = poly("POLE_DEC", centuries) + more[1]
    turn = np.radians(poly("PM", days) + more[2])
    pole, node = equatorial(ra, dec), equatorial(ra + 90, 0)
    meridian = node * np.cos(turn) + np.cross(pole, node) * np.sin(turn)
    rate = pck[f"BODY{number}_PM"][1]
    return spin_from(pole, meridian, 360 / rate * 86400)


def facts(path):
    found = json.loads(path.read_text("utf8")).get("phys_par", [])
    return {item["name"]: item["value"] for item in found}


def simple_spin(hours, pole_text):
    """Obrót znany tylko z krzywej blasku; bez osi stoi ona prosto."""
    numbers = re.findall(r"[+-]?\d+\.?\d*", pole_text or "")
    pole = equatorial(*map(float, numbers[:2])) if len(numbers) >= 2 \
        else NORTH
    side = ZERO - pole * (ZERO @ pole)
    return spin_from(pole, side / np.linalg.norm(side), hours * 3600)


def locked_spin(position, velocity, period):
    pole = np.cross(position, velocity)
    pole /= np.linalg.norm(pole)
    return spin_from(pole, -position / np.linalg.norm(position), period)


def block(fields):
    inside = ",\n".join(
        f"    {json.dumps(k)}: {json.dumps(v)}" for k, v in fields.items())
    return "{\n" + inside + "\n  }"


def with_fields(text, fields):
    """Podmienia pola najwyższego poziomu, nie ruszając reszty pliku."""
    for name, value in fields.items():
        shape = rf'("{name}"\s*:\s*)' \
            + (r"\{[^}]*\}" if isinstance(value, dict) else r"[-\d.eE+]+")
        new = block(value) if isinstance(value, dict) else json.dumps(value)
        # Szukamy tylko na najwyższym poziomie, czyli z wcięciem dwóch spacji.
        text, count = re.subn(
            rf"(?m)^  {shape}", lambda m: f"  {m[1]}{new}", text, count=1)
        if not count:
            text = re.sub(
                r'(?m)^(  "surfaceGravity"[^\n]*\n)',
                lambda m: m[1] + f'  "{name}": {new},\n', text, count=1)
    return text


def new_file(name, radius, color, axes):
    # Ponad najdłuższym końcem bryły i jego kraterami.
    orbit_height = float(
        f"{(max(axes or [radius]) * 1.45 - radius) * 1000:.2g}")
    craters = 1 if radius > 400 else 0.8
    return f"""{{
  "name": "{name[0]}",
  "radius": 0,
  "surfaceGravity": 0,
  "orbit": {{}},
  "spin": {{}},
  "maps": "{name[1]}",
  "relief": {{ "craters": {craters}, "rocks": 0.6 }},
  "color": "{color}",
  "launchSites": [
    {{
      "name": "{name[0]} orbit",
      "latitude": 0, "longitude": 0, "orbit": {orbit_height:g}
    }}
  ]
}}
"""


def main(source, bodies, table):
    source, bodies = pathlib.Path(source), pathlib.Path(bodies)
    pck = kernel((source / "pck.tpc").read_text("latin1"))
    gm = kernel((source / "gm.tpc").read_text("latin1"))
    centers = {number: name for name, (number, _) in BODIES.items()}
    centers["10"] = STAR
    parents = {n: centers[c] for n, (_, c) in BODIES.items()}
    parents |= {name: STAR for name in SMALL} | MOONS_OF_DWARFS

    def naif(name):
        return NAIF.get(name) or int(BODIES.get(name, ("0",))[0])

    radii, masses, known = {}, {}, {}
    star_text = (bodies / f"{STAR}.json").read_text("utf8")
    radii[STAR] = float(re.search(
        r'"radius"\s*:\s*([\d.eE+]+)', star_text)[1]) / 1000
    masses[STAR] = gm["BODY10_GM"][0]
    for name in parents:
        known[name] = facts(source / "s" / f"{name}.json") \
            if name in SMALL else {}
        path = bodies / f"{name}.json"
        radii[name] = NEW[name][1] if name in NEW else float(re.search(
            r'"radius"\s*:\s*([\d.eE+]+)', path.read_text("utf8"))[1]) / 1000
        density = NEW[name][4] if name in NEW else None
        measured = gm.get(f"BODY{naif(name)}_GM", [0])[0] \
            or float(known[name].get("GM") or 0)
        guess = G * (density or 0.6) * 1e12 \
            * 4 / 3 * np.pi * radii[name] ** 3
        masses[name] = measured or guess
        if not measured:
            print(f"{name}: masa z gęstości {density or 0.6} g/cm³")

    # JPL podaje masę całej pary, a księżyc Eris nie ma własnego pomiaru.
    masses["eris"] -= masses["dysnomia"]
    rows = []
    for name, parent in parents.items():
        states = vectors(source / "h" / f"{name}.txt")
        position, velocity = states[0]
        mu = masses[name] + masses[parent]
        path = orbit(position, velocity, mu)
        spin = measured_spin(pck, naif(name))
        if spin is None:
            hours = UNKNOWN_SPIN[name] if name in UNKNOWN_SPIN \
                else float(known[name].get("rot_per") or 24)
            if hours is None:
                a = path["distance"] / 1000
                spin = locked_spin(
                    position, velocity, 2 * np.pi * np.sqrt(a ** 3 / mu))
            else:
                spin = simple_spin(hours, known[name].get("pole"))
        file = bodies / f"{name}.json"
        text = file.read_text("utf8") if file.exists() else new_file(
            (NEW[name][0], name), radii[name], *NEW[name][2:4])
        radius = radii[name] * 1000
        text = with_fields(text, {
            "radius": float(f"{radius:.10g}"),
            "surfaceGravity": float(
                f"{masses[name] * 1e9 / radius ** 2:.12g}"),
            **({"oblateness": float(
                f"{J2[name][0] * (J2[name][1] / radii[name]) ** 2:.7g}")}
               if name in J2 else {}),
            "orbit": {"around": parent, **path},
            "spin": spin,
        })
        file.write_text(text, "utf8", newline="\n")
        places = ", ".join(
            "new({:.9e}, {:.9e}, {:.9e})".format(*(p * 1000))
            for p, _ in states[1:])
        rows.append(f'        new("{name}", [{places}]),')
    gravity = masses[STAR] * 1e9 / (radii[STAR] * 1000) ** 2
    (bodies / f"{STAR}.json").write_text(with_fields(
        star_text, {"surfaceGravity": float(f"{gravity:.12g}")}),
        "utf8", newline="\n")
    days = ", ".join(f"{round(day - START)}" for day in EPOCHS[1:])
    lines = "\n".join(
        row.replace(", new(", ",\n            new(")
        .replace("[new(", "\n            [new(") for row in rows)
    pathlib.Path(table).write_text(f"""namespace Kosmos;

/// <summary>
/// Położenia ciał z JPL Horizons, m względem ciała, wokół którego krążą.
/// Plik robi narzedzia/uklad.py; nie poprawiać ręcznie.
/// </summary>
static class JplVectors
{{
    /// <summary>Ile dni po starcie gry są kolejne położenia.</summary>
    public static readonly double[] Days = [{days}];

    /// <summary>Ciała, w kolejności z jpl.py.</summary>
    public static readonly (string Body, Vector3D[] Places)[] All =
    [
{lines}
    ];
}}
""", "utf8", newline="\n")
    print(len(rows), "ciał")


if __name__ == "__main__":
    main(*sys.argv[1:])
