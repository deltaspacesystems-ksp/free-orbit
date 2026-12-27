"""Próba na własnym reliefie. Argument: katalog roboczy na N."""

import struct
import sys
import zlib
from pathlib import Path

import bpy
import numpy as np

from most import element
from wypiek import wypiecz


def profil(x, y):
    r = np.hypot(x, y)
    kat = np.arctan2(y, x)
    pas = np.exp(-((r-.7)/.028)**2)
    luk = np.exp(-((r-.49-.09*np.cos(5*kat))/.035)**2)
    kopula = np.exp(-(r/.24)**2)
    z = .012*pas + .015*luk + .065*kopula
    # Drobne rowki sprawdzaj?, czy normalne przetrwaj? kwantyzacj?.
    z += .00024*np.sin(270*r + .3*np.sin(9*kat))*np.minimum(1, r*5)
    return z


def medalion(bok):
    y, x = np.mgrid[-1:1:complex(bok), -1:1:complex(bok)]
    r = np.hypot(x, y)
    z = profil(x, y)
    punkty = np.stack((x, y, z), axis=2).reshape(-1, 3)*.1
    i = np.arange(bok*bok).reshape(bok, bok)[:-1, :-1].ravel()
    sciany = np.stack((i, i+1, i+bok+1, i+bok), axis=1)
    obj = element("Relief", punkty.tolist(), sciany.tolist(), '#697987')
    pasmo = np.clip(np.minimum(r-.29, .68-r)*90+.5, 0, 1)
    stal = np.array([.15, .20, .25, 1])
    braz = np.array([.52, .23, .065, 1])
    barwy = stal + (braz-stal)*pasmo[..., None]
    dane = obj.data.color_attributes['Patyna'].data
    dane.foreach_set("color", barwy.astype('f').ravel())
    graf = obj.active_material.node_tree
    bsdf = graf.nodes.get('Principled BSDF')
    rozdziel = graf.nodes.new('ShaderNodeSeparateColor')
    graf.links.new(bsdf.inputs[0].links[0].from_socket, rozdziel.inputs[0])
    graf.links.new(rozdziel.outputs[0], bsdf.inputs['Roughness'])
    return obj


def odczytaj(plik):
    dane = plik.read_bytes()
    _, w, h, krok, ile = struct.unpack_from('<4sHHfI', dane)
    start = 12 + 36*max(w, h).bit_length()
    blok = zlib.decompress(dane[start:start+ile])
    pix = np.frombuffer(blok, 'u1').reshape(2, h, w, 4)
    return np.cumsum(pix, axis=2, dtype='u1')/255


def sprawdz_normalne(detal):
    # Niezale?nie od siatki, r??nice centralne w ?rodkach tekseli.
    bok = len(detal)
    y, x = (np.indices((bok, bok))+.5)*2/bok-1
    dy, dx = np.gradient(profil(x, y), 2/bok)
    wzor = np.stack((-dx, -dy, np.ones_like(x)), axis=2)
    wzor /= np.linalg.norm(wzor, axis=2, keepdims=True)
    xy = detal[..., :2]*2-1
    z = np.sqrt(np.maximum(0, 1-(xy**2).sum(axis=2)))
    cosinus = (xy*wzor[..., :2]).sum(axis=2) + z*wzor[..., 2]
    blad = np.degrees(np.arccos(cosinus.clip(-1, 1)))
    p95 = np.percentile(blad, 95)
    print(f"B??d normalnej w stopniach, ?rednia {blad.mean():.3f}, "
          f"P95 {p95:.3f}")
    assert p95 < 2


def proba(folder):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.mesh.primitive_plane_add(size=.2)
    cel = bpy.context.object
    wzor = medalion(385)
    plik = folder / 'proba.kpbr'
    wypiecz(plik, cel, [wzor], (512, 512), .2/512, .009)
    kolor, detal = odczytaj(plik)
    assert len(bpy.data.objects) == 2
    assert bpy.context.object == cel and not wzor.hide_render
    assert not cel.data.materials and not wzor.select_get()
    assert detal[256, 460:500, 0].std() > .009
    assert np.all(np.abs(kolor[..., 3]-.88) < .01)
    assert abs(detal[256, 390, 2]-.52) < .01
    assert abs(detal[256, 256, 2]-.15) < .01
    assert detal[..., 3].mean() > .97
    assert kolor[256, 390, 0] > kolor[256, 256, 0] + .1
    assert detal[256, 292, 0] > .55 and detal[292, 256, 1] > .55
    assert detal[256, 220, 0] < .45 and detal[220, 256, 1] < .45
    sprawdz_normalne(detal)
    print("OK KPBR")


if __name__ == '__main__':
    proba(Path(sys.argv[1]))
