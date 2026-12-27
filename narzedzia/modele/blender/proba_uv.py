"""Próba eksportu dwóch wysp UV. Argument to katalog roboczy na N."""

import struct
import sys
import zlib
from pathlib import Path

import bpy
import numpy as np

import most
from most import bryla


def odczytaj(plik):
    dane = plik.read_bytes()
    assert struct.unpack_from("<4sIII", dane) == (b"KMDL", 3, 6, 6)
    blok = np.frombuffer(zlib.decompress(dane[16:]), "u1")
    roznice = blok.reshape(9, 4, 6).transpose(0, 2, 1).copy()
    slowa = roznice.view("<u4").reshape(9, 6).cumsum(1, dtype="<u4")
    osie = slowa[4:6].T
    metry = (osie.view("<i4") >> 14) / 4096
    uv = (osie & 16383) / 16383
    return metry, uv[slowa[8]]


def proba(folder):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bryla.FOLDER = folder
    punkty = [(1, 0, -1), (2, 0, -1), (2, 0, 1), (1, 0, 1)]
    obj = most.element("Szew", punkty, [(0, 1, 2), (0, 2, 3)], "#999999")
    assert len(most.odczytaj(obj).points) == 4
    wzor = np.array([(0, 0), (.46, 0), (.46, 1),
                     (.54, 0), (1, 1), (.54, 1)], "f")
    obj.data.uv_layers.new().uv.foreach_set("vector", wzor.ravel())
    model = most.zapisz("szew", mapa=True)
    metry, uv = odczytaj(folder / "szew.model")
    assert np.array_equal(metry, model.places)
    blad = np.abs(uv - wzor).max() * 1024
    assert blad < .032
    print(f"Szew OK, maksymalny błąd {blad:.5f} teksela dla 1024")
    for miejsce, mapa in [(32, 0), (-33, 1), (0, np.nan), (0, 1.01)]:
        try:
            bryla.zakoduj_uv(np.array([miejsce]), np.array([mapa]))
        except ValueError:
            continue
        raise AssertionError((miejsce, mapa))


if __name__ == "__main__":
    proba(Path(sys.argv[1]))
