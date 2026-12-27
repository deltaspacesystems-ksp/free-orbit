"""Próba GPU na kopii gry: python proba_kpbr.py folder_na_kopie_modelu.

Wstaw oba wyniki do mods/core/models w osobnej kopii gry. Orlik powinien
mieć szachownicę na długim zbiorniku. Obrót sprawdza odbite wyspy UV,
zmiana odległości od 4 do 250 m sprawdza wymianę poziomów.
"""
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

import bryla
import kpbr


def proba(folder):
    nazwa = "zbiornik-orlik-dlugi.model"
    cel = Path(folder).resolve() / nazwa
    if cel.parent == bryla.FOLDER.resolve():
        raise ValueError("Potrzebna jest kopia gry")
    dane = (bryla.FOLDER / nazwa).read_bytes()
    znak, wersja, n, ile = struct.unpack_from("<4sIII", dane)
    assert znak == b"KMDL" and wersja == 2
    blok = bytearray(zlib.decompress(dane[16:]))

    def kolumna(i):
        b = np.frombuffer(blok, "u1", 4*n, 4*n*i).reshape(4, n).T.copy()
        return b.view("<i4").ravel().cumsum().astype("i4")

    x, y, z = [kolumna(i)/8192 for i in range(3)]
    # Dwie połówki walca korzystają z tej samej wyspy, bez skoku 1 -> 0.
    u = np.arctan2(np.abs(x), z)/np.pi
    v = (y-y.min())/np.ptp(y)
    metry = np.column_stack([kolumna(i) for i in (4, 5)])/4096
    uv = bryla.zakoduj_uv(metry, np.column_stack((u, v)))
    for i, pole in enumerate(uv.T, 4):
        delta = np.diff(pole, prepend=np.uint32(0)).astype("<u4")
        blok[4*n*i:4*n*(i+1)] = delta.view("u1").reshape(n, 4).T.tobytes()
    naglowek = struct.pack("<4sIII", znak, bryla.VERSION_UV, n, ile)
    cel.write_bytes(naglowek + zlib.compress(blok))

    v, u = np.mgrid[0:1024, 0:256]
    mapa = np.ones((1024, 256, 9), "f")
    mapa[..., :3] = np.where(
        ((v//64 + u//64) % 2)[..., None], [.8, .24, .05], [.02, .16, .37])
    # Linie podziału pokazują też granicę dwóch odbitych połówek.
    linie = (u % 64 == 0) | (u % 64 == 63) | (v % 64 < 2)
    mapa[linie, :3] = [.65, .68, .71]
    mapa[..., 3] = np.where(linie, .9, .18)
    mapa[..., 4] = .07*np.sin((u+.5)*np.pi/8)
    mapa[..., 5] = .04*np.sin((v+.5)*np.pi/16)
    mapa[..., 7] = np.where(linie, .24, .39)
    kpbr.zapisz(cel.with_suffix(".kpbr"), mapa, 24/1024)


if __name__ == "__main__":
    proba(sys.argv[1])
