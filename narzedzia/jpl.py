"""Dane JPL do układu gry: wektory z Horizons, stałe z SBDB i jądra NAIF.

  python -I jpl.py folder

Pobiera do folderu, po jednym pliku na ciało, i nie pobiera dwa razy:
  h/ID.txt   położenie i prędkość w chwilach z EPOCHS (ekliptyka J2000)
  s/ID.json  promień, GM, obrót małych ciał
Resztę, czyli pck.tpc i gm.tpc, trzeba ściągnąć z
https://naif.jpl.nasa.gov/pub/naif/generic_kernels/pck/ (pck00011.tpc
i gm_de440.tpc). Czyta to uklad.py.
"""
import pathlib
import sys
import time
import urllib.parse
import urllib.request

# Start gry, 1 lipca 2026 14:00 TDB, potem po 1, 30 i 365 dniach.
START = 2461223.0833333333
EPOCHS = [START, START + 1, START + 30, START + 365]

# Plik gry: numer w Horizons, środek, numer w SBDB dla małych ciał.
SUN = "10"
BODIES = {
    "merkury": ("199", SUN), "wenus": ("299", SUN), "ziemia": ("399", SUN),
    "ksiezyc": ("301", "399"), "mars": ("499", SUN), "fobos": ("401", "499"),
    "deimos": ("402", "499"), "jowisz": ("599", SUN), "io": ("501", "599"),
    "europa": ("502", "599"), "ganimedes": ("503", "599"),
    "kallisto": ("504", "599"), "amaltea": ("505", "599"),
    "himalia": ("506", "599"), "tebe": ("514", "599"),
    "saturn": ("699", SUN), "mimas": ("601", "699"),
    "enceladus": ("602", "699"), "tetyda": ("603", "699"),
    "dione": ("604", "699"), "rea": ("605", "699"), "tytan": ("606", "699"),
    "hyperion": ("607", "699"), "japet": ("608", "699"),
    "febe": ("609", "699"), "janus": ("610", "699"), "uran": ("799", SUN),
    "ariel": ("701", "799"), "umbriel": ("702", "799"),
    "tytania": ("703", "799"), "oberon": ("704", "799"),
    "miranda": ("705", "799"), "puk": ("715", "799"),
    "neptun": ("899", SUN), "tryton": ("801", "899"),
    "nereida": ("802", "899"), "larysa": ("807", "899"),
    "proteusz": ("808", "899"), "pluton": ("999", SUN),
    "charon": ("901", "999"), "nix": ("902", "999"), "hydra": ("903", "999"),
}
SMALL = {
    "ceres": "1", "pallas": "2", "junona": "3", "westa": "4", "higieja": "10",
    "psyche": "16", "lutecja": "21", "dawida": "511", "ida": "243",
    "matylda": "253", "eros": "433", "interamnia": "704", "gaspra": "951",
    "itokawa": "25143", "didymos": "65803", "apophis": "99942",
    "bennu": "101955", "ryugu": "162173", "chiron": "2060",
    "chariklo": "10199", "orkus": "90482", "haumea": "136108",
    "eris": "136199", "makemake": "136472", "sedna": "90377",
    "quaoar": "50000", "gonggong": "225088", "arrokoth": "486958",
    "halley": "1P", "encke": "2P", "tempel": "9P", "czuriumow": "67P",
    "wild": "81P", "hartley": "103P", "borrelly": "19P",
    "hale-bopp": "C/1995 O1",
}
DWARF_MOONS = {
    "wanth": ("120090482", "20090482"), "dysnomia": ("120136199", "20136199"),
    "weywot": ("120050000", "20050000"),
}


def fetch(url, path):
    if path.exists():
        return path.read_text("utf8")
    with urllib.request.urlopen(url, timeout=60) as answer:
        text = answer.read(4_000_000).decode("utf8")
    path.write_text(text, "utf8")
    time.sleep(0.5)     # serwer JPL prosi o jedno zapytanie naraz
    return text


def horizons(folder, name, command, center):
    quoted = {
        "format": "text", "COMMAND": command, "OBJ_DATA": "YES",
        "MAKE_EPHEM": "YES", "EPHEM_TYPE": "VECTORS",
        "CENTER": f"500@{center}", "REF_PLANE": "ECLIPTIC",
        "OUT_UNITS": "KM-S", "VEC_TABLE": "2", "CSV_FORMAT": "YES",
        "TLIST": " ".join(f"{day:.9f}" for day in EPOCHS),
    }
    query = urllib.parse.urlencode({
        key: value if key == "format" else f"'{value}'"
        for key, value in quoted.items()})
    text = fetch(f"https://ssd.jpl.nasa.gov/api/horizons.api?{query}",
                 folder / "h" / f"{name}.txt")
    if "$$SOE" not in text:
        print(name, "bez wektorów:", text[:300].replace("\n", " "))


def main(folder):
    folder = pathlib.Path(folder)
    for part in "hs":
        (folder / part).mkdir(parents=True, exist_ok=True)
    for name, (command, center) in (BODIES | DWARF_MOONS).items():
        horizons(folder, name, command, center)
    for name, number in SMALL.items():
        comet = not number.isdigit()
        horizons(folder, name,
                 f"DES={number};CAP;NOFRAG" if comet else f"{number};", SUN)
        query = urllib.parse.urlencode(
            {"sstr": number, "phys-par": 1, "full-prec": 1})
        fetch(f"https://ssd-api.jpl.nasa.gov/sbdb.api?{query}",
              folder / "s" / f"{name}.json")


if __name__ == "__main__":
    main(sys.argv[1])
