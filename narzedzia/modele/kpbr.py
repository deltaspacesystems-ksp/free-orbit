"""Mapy części KPBR v1. Czyta je PartMap.cs.

Wejście: liniowe RGB, metaliczność, normalna styczna XYZ (Z >= 0),
szorstkość i dostęp światła nieba. Wiersz 0 odpowiada v = 0.
Każdy poziom to dwie płaszczyzny RGBA8: sqrt(RGB) i metaliczność,
potem XY normalnej z [-1, 1], szorstkość i dostęp nieba.
"""

import hashlib
import struct
import zlib
from pathlib import Path

import numpy as np


def srednia(dane):
    h, w, c = dane.shape
    return dane.reshape(max(h//2, 1), min(h, 2),
                        max(w//2, 1), min(w, 2), c).mean(axis=(1, 3))


def bajty(dane):
    return np.rint(255 * dane.clip(0, 1)).astype(np.uint8)


def pakuj(dane):
    # Skrócenie średniej normalnej mierzy rozrzut kierunków.
    # Dodajemy go do kwadratu parametru alfa GGX (alfa = rough^2).
    n = dane[..., 4:7]
    dlugosc = np.linalg.norm(n, axis=2, keepdims=True)
    rozrzut = np.maximum(0, 1 - dlugosc**2)
    xy = n[..., :2] / np.maximum(dlugosc, 1e-6)
    szorstkosc = (dane[..., 7:8] + rozrzut)**.25
    kolor = np.concatenate((np.sqrt(dane[..., :3]), dane[..., 3:4]), 2)
    detal = np.concatenate((.5 + .5*xy, szorstkosc, dane[..., 8:]), 2)
    mapy = bajty(np.stack((kolor, detal)))
    # Różnice względem lewego sąsiada, modulo 256.
    mapy[:, :, 1:] -= mapy[:, :, :-1]
    return zlib.compress(mapy.tobytes(), 9)


def zapisz(sciezka, mapa, krok):
    """Krok to długość boku teksela w metrach na modelu w skali 1."""
    dane = np.array(mapa, dtype=np.float32, copy=True)
    h, w, c = dane.shape
    if c != 9 or not 1e-7 <= krok <= 100:
        raise ValueError("Oczekiwano 9 kanałów i kroku w metrach")
    for bok in (w, h):
        if not 1 <= bok <= 1024 or bok & (bok - 1):
            raise ValueError("Bok musi być potęgą 2 do 1024")
    if not np.isfinite(dane).all() or dane.max() > 1 or dane.min() < -1:
        raise ValueError("Wartości poza zakresem")
    if dane[..., :4].min() < 0 or dane[..., 6:].min() < 0:
        raise ValueError("Tylko XY normalnej mogą mieć znak ujemny")
    normy = np.linalg.norm(dane[..., 4:7], axis=2, keepdims=True)
    if normy.min() < 1e-6:
        raise ValueError("Brak normalnej")
    dane[..., 4:7] /= normy
    dane[..., 7] **= 4
    poziomy = []
    while True:
        poziomy.append(pakuj(dane))
        if dane.shape[:2] == (1, 1):
            break
        dane = srednia(dane)
    with Path(sciezka).open("wb") as plik:
        plik.write(struct.pack("<4sHHf", b"KPB1", w, h, krok))
        for blok in poziomy:
            plik.write(struct.pack("<I", len(blok)))
            plik.write(hashlib.sha256(blok).digest())
        plik.writelines(poziomy)


def probka(sciezka):
    """Wzorzec do testu zgodności z czytnikiem gry."""
    dane = np.zeros((2, 4, 9))
    dane[:, 1::2, 0] = 1
    dane[:, 2:, 3] = 1
    dane[:, ::2, 4] = -.6
    dane[:, 1::2, 4] = .6
    dane[..., 6:] = [.8, .4, 1]
    zapisz(sciezka, dane, 1/256)


if __name__ == "__main__":
    import sys

    probka(sys.argv[1])
