"""Pas planetoid, Trojańczycy i Pas Kuipera z bazy JPL dla mapy gry.

  python -I pas.py pas.json kuiper.json pas.belt

Pliki .json to odpowiedzi https://ssd-api.jpl.nasa.gov/sbdb_query.api z polami
full_name,H,a,e,i,om,w,ma,epoch: klasy MBA,IMB,OMB,TJN do wielkości 13 oraz
TNO,CEN. Wynik, little-endian: FBLT, liczba ciał u32 i dla każdego siedem
float32: półoś (au), mimośród, nachylenie, węzeł, argument perycentrum
i anomalia średnia na starcie gry (radiany) oraz jasność 0..1.
"""
import json
import math
import struct
import sys

from jpl import START

FAINT_BELT, FAINT_KUIPER = 12.4, 6.6          # wielkość absolutna; razem ma być do 8 tysięcy
DAILY = 0.01720209895       # rad na dobę dla półosi 1 au


def bodies(path, faintest):
    for _, h, *numbers in (row[:9] for row in json.load(open(path))["data"]):
        if h is None or float(h) > faintest or None in numbers:
            continue
        a, e, i, node, peri, mean, epoch = map(float, numbers)
        if not (0.5 < a < 1000 and 0 <= e < 0.95):
            continue
        mean = math.radians(mean) + DAILY / a ** 1.5 * (START - epoch)
        bright = min(max((faintest + 1 - float(h)) / 6, 0.15), 1)
        yield (a, e, math.radians(i), math.radians(node),
               math.radians(peri), mean % math.tau, bright)


def main(belt, kuiper, out):
    rows = [*bodies(belt, FAINT_BELT), *bodies(kuiper, FAINT_KUIPER)]
    with open(out, "wb") as file:
        file.write(b"FBLT" + struct.pack("<I", len(rows)))
        for row in rows:
            file.write(struct.pack("<7f", *row))
    print(len(rows), "ciał")


if __name__ == "__main__":
    main(*sys.argv[1:])
