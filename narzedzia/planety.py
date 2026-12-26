"""Robi mapy planet, księżyców i planetoid z plików USGS, NASA i OPAL.

  planety.py FOLDER_ZE_ZRODLAMI FOLDER_NA_MAPY [nazwa...]

Same nazwy ciał ograniczają pracę do nich. Każda mapa dostaje średnią barwę
i jasność zmierzoną dla całego ciała, patrz barwy.py.
"""
import subprocess
import sys
from pathlib import Path

import barwy

CONVERTER = Path(__file__).with_name("mapy.py")
STEP = ["--krok", "2"]

# Nazwa, rodzaj, krawędź ściany, początek nazwy źródła, reszta parametrów.
MAPS = [
    ("merkury", "kolor", 4096, "Mercury_MESSENGER"),
    ("merkury", "wysokosc", 4096, "Mercury_Messenger_USGS",
     [*STEP, "--metry", "0.5"]),
    ("wenus", "kolor", 2048, "Venus_Magellan_C3",
     # Radar nie zna barw. Skały są ciemnoszare, a pomarańczowe robi je
     # dopiero światło pod chmurami (lądowniki Wenera).
     ["--srednia", "#6A6560", "--odcien", "0.85"]),
    ("wenus", "wysokosc", 2048, "Venus_Magellan_Topo", STEP),
    ("mars", "kolor", 4096, "Mars_Viking",
     ["--odcien", "0.65"]),
    ("mars", "wysokosc", 4096, "Mars_MGS", STEP),
    ("fobos", "kolor", 2048, "Phobos"),
    ("jowisz", "kolor", 1024, "PIA07782"),
    ("io", "kolor", 4096, "Io_"),
    ("europa", "kolor", 4096, "Europa_"),
    ("ganimedes", "kolor", 4096, "Ganymede_"),
    ("kallisto", "kolor", 4096, "Callisto_"),
    # Hubble widzi przez wąskie filtry, które przesadzają różnice barw.
    ("saturn", "kolor", 512, "hlsp_opal_hst_wfc3-uvis_saturn",
     ["--pasy", "--odcien", "0.75"]),
    # Sam grunt; barwę całej tarczy robi mgła.
    ("tytan", "kolor", 1024, "Titan_", ["--srednia", "#A87A3E"]),
    ("enceladus", "kolor", 4096, "Enceladus_",
     ["--od", "0"]),
    ("tetyda", "kolor", 4096, "Tethys_"),
    ("dione", "kolor", 4096, "Dione_"),
    ("rea", "kolor", 4096, "Rhea_", ["--od", "0"]),
    ("japet", "kolor", 2048, "Iapetus_"),
    ("uran", "kolor", 256, "hlsp_opal_hst_wfc3-uvis_uranus",
     ["--pasy", "--odcien", "0.75"]),
    ("neptun", "kolor", 256, "hlsp_opal_hst_wfc3-uvis_neptune",
     ["--pasy", "--odcien", "0.75"]),
    ("tryton", "kolor", 4096, "Triton_",
     ["--odcien", "0.85"]),
    ("pluton", "kolor", 4096, "Pluto_NewHorizons_Global_Mosaic"),
    ("pluton", "wysokosc", 4096, "Pluto_NewHorizons_Global_DEM", STEP),
    ("charon", "kolor", 4096, "Charon_NewHorizons_Global_Mosaic"),
    ("charon", "wysokosc", 4096, "Charon_NewHorizons_Global_DEM", STEP),
    ("westa", "kolor", 4096, "Vesta_Dawn_FC"),
    # W źródle jest odległość od środka, a nie wysokość.
    ("westa", "wysokosc", 4096, "Vesta_Dawn_HAMO",
     [*STEP, "--zero", "261400"]),
    ("ceres", "wysokosc", 4096, "Ceres_Dawn", STEP),
    ("bennu", "kolor", 4096, "Bennu_"),
]

SUFFIXES = {"kolor": "color", "wysokosc": "height"}


def main():
    sources, results = Path(sys.argv[1]), Path(sys.argv[2])
    chosen = set(sys.argv[3:])
    for name, kind, size, prefix, *extra in MAPS:
        result = results / f"{name}.{SUFFIXES[kind]}"
        if (chosen and name not in chosen) or result.exists():
            continue
        source = next(sources.glob(f"{prefix}*.tif"))
        extra = extra[0] if extra else []
        if kind == "kolor" and "--srednia" not in extra:
            extra = [*extra, "--srednia", barwy.code(barwy.color(name))]
        subprocess.run(
            [sys.executable, CONVERTER, kind, source, str(size), result,
             *extra],
            check=False)


if __name__ == "__main__":
    main()
