"""Raptor 3 SN1. W Pythonie z bpy: raptor3.py folder_roboczy [--podglad]."""

import argparse
from math import cos, radians, sin
from pathlib import Path

import bpy
from mathutils import Vector

from most import bryla, zapisz
from atlas_raptora import CIEN, GRAFIT, TYTAN, atlas, kpbr, podglad
from zestaw import (
    CIEMNY, JASNY, STAL, kolnierz, okrag, pierscien, rura, tocz, ucho,
    walec, zawor,
)

NAZWA = "silnik-raptor-3"


def dysza():
    # Mały kąt przy wylocie, większy przy kolektorze.
    profil = []
    for i in range(33):
        t = i/32
        r = .65 - t*(.054 + t*(.52 - .106*t))
        profil.append((r, 1.53*t))
    assert all(a[0] > b[0] for a, b in zip(profil, profil[1:]))
    assert abs(profil[-1][0]-.182) < 1e-6
    zew = [(r+.025-.006*z/1.53, z) for r, z in profil]
    # Płaszcz i ciemniejsza wewnętrzna ściana, wspólna warga wylotu.
    sciany = zew + profil[::-1] + zew[:1]
    kolory = [GRAFIT]*len(zew) + [CIEN]*len(profil) + [GRAFIT]
    dzwon = tocz("Płaszcz", (0, 0, 0), sciany, GRAFIT, 144,
                 zamknij=False, barwy=kolory)
    dzwon["dzwon"] = len(zew)
    dzwon.data.set_sharp_from_angle(angle=.85)
    for z, r, gr in ((.006, .673, .004), (1.13, .396, .008),
                     (1.25, .379, .036), (1.54, .225, .056)):
        pierscien((0, 0, z), r, gr, GRAFIT, n=112, boki=12)
    tocz("Zwężka", (0, 0, 0), [(.187, 1.53), (.096, 1.57),
         (.11, 1.63), (.173, 1.72)], CIEN, 72, zamknij=False)


def komora():
    tocz("Komora", (0, 0, 0), [(.186, 1.5), (.143, 1.59),
         (.163, 1.66), (.218, 1.74), (.225, 1.91), (.254, 1.99),
         (.254, 2.08), (.178, 2.18), (.157, 2.4), (.178, 2.52),
         (.184, 2.7), (.157, 2.76), (.107, 2.93), (.107, 3.1)],
         CIEN, 72, faza=.005)
    for z, r, gr in ((1.66, .16, .01), (1.74, .204, .028),
                     (1.92, .257, .041), (2.445, .161, .009)):
        pierscien((0, 0, z), r, gr, GRAFIT, n=72, boki=12)
    kolnierz((0, 0, 2.055), .302, ile=26, kolor=GRAFIT)
    kolnierz((0, 0, 2.151), .258, ile=24, kolor=TYTAN)
    kolnierz((0, 0, 2.762), .239, ile=22, kolor=TYTAN)

    walec((0, 0, 2.894), .14, .083, TYTAN)
    walec((0, 0, 2.98), .129, .093, STAL)
    for x, y in okrag(6):
        zawor((.178*x, .178*y, 2.63), (x, y, 0), .052)
    for znak in (-1, 1):
        ucho((znak*.222, 0, 2.24), (0, 1, 0), .046)


def pompa():
    tocz("Pompa", (.47, 0, 2.05), [(.083, -.43), (.104, -.37),
         (.11, -.27), (.103, -.24), (.107, -.16), (.121, -.14),
         (.115, -.07), (.167, -.046), (.167, .05), (.109, .09),
         (.108, .27), (.085, .35), (.085, .52)], GRAFIT, 56, faza=.005)
    kolnierz((.47, 0, 2.054), .202, ile=16, kolor=GRAFIT)
    kolnierz((.47, 0, 2.395), .154, ile=14, kolor=TYTAN)
    walec((.47, 0, 2.542), .09, .054, CIEN)
    walec((.47, 0, 2.493), .09, .045, STAL)

    rura([(.47, 0, 1.75), (.47, 0, 1.49), (.16, 0, 1.49)],
         .083, CIEN, 32, False, 12)
    rura([(.47, 0, 2.26), (.58, -.015, 2.26), (.58, -.225, 2.26),
          (.501, -.269, 2.26), (.375, -.296, 1.89),
          (.221, -.264, 1.54), (.009, -.209, 1.54)],
         .061, GRAFIT, 32, True, 10)
    kolnierz((.58, -.135, 2.26), .094, (0, -1, 0), 16, TYTAN)
    zawor((.357, -.133, 2.246), (0, -1, 0), .061)
    rozdzielacz()
    rura([(.14, -.134, 2.63), (.38, -.161, 2.63),
          (.38, -.16, 2.26)], .016, STAL)
    rura([(.115, 0, 1.23), (.412, 0, 1.23), (.407, 0, 1.39),
          (.211, -.062, 1.78), (.207, 0, 1.96)], .018, CIEN)
    rura([(-.272, 0, 1.22), (-.293, 0, 1.51), (-.13, 0, 1.65)],
         .018, GRAFIT)
    walec((.009, -.273, 1.54), .015, .016, TYTAN, (0, -1, 0), 8)
    # Złącze kolana z korpusem i opaski na przewodzie powrotnym.
    for z, r in ((1.652, .094), (1.681, .104), (1.873, .106)):
        pierscien((.47, 0, z), r, .004, GRAFIT, n=40)
    for z in (1.287, 1.333):
        walec((.41, 0, z), .022, .017, TYTAN, n=12, faza=0)


def rozdzielacz():
    # Frezowane stopnie korpusu i gniazda przewodów pod pokrywą.
    przod = (0, -1, 0)
    for x, z, r, h in ((.185, 2.43, .068, .075),
                       (.215, 2.285, .084, .151),
                       (.288, 2.313, .053, .09)):
        blok = walec((x, -.16, z), r, h, STAL, n=4, faza=.004)
        blok.rotation_euler.z = radians(45)
        for znak in (-1, 1):
            p = (x, -.164-.707*r, z+znak*.32*h)
            walec(p, .009, .011, TYTAN, przod, 6, 0)
    for x in (.189, .224, .269, .302):
        walec((x, -.185, 2.207), .016, .075, TYTAN, n=12, faza=0)
        walec((x, -.185, 2.196), .019, .025, STAL, n=6, faza=0)
        rura([(x, -.185, 2.175), (x, -.185, 2.139),
              (x, -.086, 2.124)], .007, CIEN, 10, False, 4)
    # Skośny króciec na szczycie pompy.
    os = Vector((.21, -.47, .857)).normalized()
    p = Vector((.516, -.089, 2.365))
    walec(p, .076, .136, GRAFIT, os)
    walec(p+.064*os, .084, .023, TYTAN, os)
    walec(p+.078*os, .068, .009, CIEN, os)
    rura([(.49, -.115, 2.439), (.417, -.145, 2.429),
          (.29, -.158, 2.41), (.29, -.158, 2.34)], .013, STAL, 16)


def osprzet():
    # Blok armatury łączy króćce z kadłubem i pompą.
    for x, z, r, h in ((.215, 2.33, .122, .16), (.169, 2.44, .071, .1),
                       (.314, 2.215, .105, .17), (.26, 2.293, .087, .13)):
        obj = walec((x, -.092, z), r, h, TYTAN, n=4, faza=.006)
        obj.rotation_euler.z = radians(45)
    for x in (.146, .183, .22, .257):
        walec((x, -.18, 2.343), .014, .08, STAL, n=6, faza=0)
        walec((x, -.18, 2.331), .017, .011, CIEN, n=12, faza=0)
    for z, r in ((2.331, .166), (2.369, .164), (2.488, .176),
                 (2.52, .183), (2.699, .195), (2.735, .212)):
        walec((0, 0, z), r, .023, GRAFIT, n=40)
    for x in (-.123, .077):
        rura([(x, -.176, 1.94), (x, -.203, 1.73),
              (x, -.158, 1.654), (x, -.17, 1.533)], .011, CIEN, 12)
    rura([(.104, -.103, 2.53), (.196, -.133, 2.53),
          (.196, -.15, 2.36)], .012, CIEN, 12)
    walec((.47, 0, 2.264), .128, .06, GRAFIT)
    walec((.47, 0, 1.735), .119, .034, CIEN)


    # Nakrętki i podkładki na szpilkach, łby na korpusie pompy.
    for x, y in okrag(18):
        walec((.186*x, .186*y, 2.83), .009, .103, STAL, n=10, faza=0)
        walec((.186*x, .186*y, 2.806), .016, .02, TYTAN, n=6, faza=0)
        walec((.186*x, .186*y, 2.79), .02, .009, STAL, n=12, faza=0)
    for x, y in okrag(14):
        walec((.47+.13*x, .13*y, 2.43), .013, .045, STAL, n=6, faza=0)
    for x, y in okrag(24):
        # Wspólna oś z łbami na kołnierzu o promieniu 258 mm.
        p = (.258*.87*x, .258*.87*y, 2.211)
        walec(p, .018, .008, STAL, n=10, faza=0)
        walec((p[0], p[1], 2.223), .012, .018, TYTAN, n=6, faza=0)
    for x, y in okrag(12):
        walec((.107*x, .107*y, 3.066), .009, .011, TYTAN, (x, y, 0),
              n=8, faza=0)
    for x, y in okrag(10):
        walec((.357+.052*x, -.201, 2.246+.052*y), .008, .026, JASNY,
              (0, -1, 0), 6, 0)
    walec((.294, -.091, 2.36), .047, .186, STAL, (1, 0, 0), 6)
    walec((.144, -.102, 2.478), .047, .101, TYTAN, (1, 0, 0), 6)
    walec((.151, -.097, 2.524), .036, .13, CIEMNY, n=8)
    walec((.38, -.16, 2.352), .023, .034, JASNY, n=8)
    pierscien((0, 0, 1.292), .342, .007, TYTAN, n=88)
    pierscien((0, 0, 1.11), .405, .005, GRAFIT, n=96)
    pierscien((0, 0, 2.994), .128, .003, TYTAN, n=48)
    walec((0, 0, 2.219), .202, .079, TYTAN, n=56)
    walec((0, 0, 2.267), .181, .032, GRAFIT, n=56)
    walec((0, 0, 2.289), .176, .019, CIEMNY, n=56)


    # Szyjki pod ucha oraz gniazda śrub na pokrywach bocznych.
    walec((0, 0, 2.24), .039, .45, TYTAN, (1, 0, 0), 16)
    for x, y in okrag(6):
        os = (x, y, 0)
        walec((.234*x, .234*y, 2.63), .037, .008, CIEN, os, 24)
        walec((.241*x, .241*y, 2.63), .022, .014, TYTAN, os, 6)
        for a, b in okrag(8):
            p = (.234*x-.049*y*a, .234*y+.049*x*a, 2.63+.049*b)
            walec(p, .005, .012, STAL, os, 6, 0)
    for x, y in okrag(24):
        walec((.285*x, .285*y, 2.056), .012, .101, CIEN, n=6, faza=0)
    for z in (2.022, 2.084):
        walec((.236, 0, z), .017, .438, GRAFIT, (1, 0, 0), 12, 0)
    walec((.234, 0, 2.054), .056, .45, GRAFIT, (1, 0, 0), 8, 0)
    rura([(.088, -.112, 1.68), (.128, -.161, 1.613),
          (.158, -.165, 1.542)], .013, CIEN, 12, False)


def scena():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    dysza()
    komora()
    pompa()
    osprzet()


def celuj(obj, punkt):
    obj.location = punkt
    kierunek = Vector((0, 0, 1.55)) - obj.location
    obj.rotation_euler = kierunek.to_track_quat('-Z', 'Y').to_euler()


def softbox(p, moc, szer, wys, kolor):
    bpy.ops.object.light_add(type='AREA')
    lampa = bpy.context.object
    celuj(lampa, p)
    lampa.data.shape = 'RECTANGLE'
    lampa.data.size = szer
    lampa.data.size_y = wys
    lampa.data.energy = moc
    lampa.data.color = kolor


def studio(kat):
    scena = bpy.context.scene
    scena.world = bpy.data.worlds.new("Studio")
    tlo = scena.world.node_tree.nodes.get("Background")
    tlo.inputs[0].default_value = (.1, .115, .16, 1)
    graf = scena.world.node_tree
    promien = graf.nodes.new("ShaderNodeLightPath")
    skala = graf.nodes.new("ShaderNodeMath")
    skala.operation = "MULTIPLY_ADD"
    skala.inputs[1].default_value = 5
    skala.inputs[2].default_value = 1
    graf.links.new(promien.outputs[0], skala.inputs[0])
    graf.links.new(skala.outputs[0], tlo.inputs[1])
    softbox((-1, -3, 6), 940, 3, 2, (.91, .94, 1))
    softbox((3, 1, 3), 12, 3, 5, (.68, .82, 1))
    softbox((0, 3, 4), 550, 3, 2, (1, .94, .83))
    softbox((2, -4, 1), 10, 3, 4, (.85, .92, 1))
    bpy.ops.object.camera_add()
    scena.camera = bpy.context.object
    celuj(scena.camera, (16*sin(kat), -16*cos(kat), 1.03))
    scena.camera.data.lens = 172
    scena.render.engine = 'CYCLES'
    scena.cycles.samples = 16
    scena.cycles.use_denoising = True
    scena.render.resolution_percentage = 100
    scena.render.resolution_x = 430
    scena.render.resolution_y = 855
    scena.render.image_settings.file_format = 'JPEG'
    scena.render.image_settings.quality = 96
    return scena


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--kat", type=float, default=0)
    parser.add_argument("--podglad", action="store_true")
    args = parser.parse_args()
    scena()
    mapa = atlas()
    podglad(mapa)
    plan = studio(radians(args.kat))
    plan.render.filepath = str(args.folder / "raptor.jpg")
    if not args.podglad:
        zapisz(NAZWA, mapa=True)
        kpbr.zapisz(bryla.FOLDER / (NAZWA+".kpbr"), mapa, .004)
        bpy.ops.wm.save_as_mainfile(filepath=str(args.folder / "raptor.blend"))
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
