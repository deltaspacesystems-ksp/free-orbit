"""Raptor 3. Uruchom w Pythonie z bpy, podając katalog roboczy.

python raptor3.py N:/free-orbit-blender/prace
Opcja --podglad pomija zapis KMDL. Kąt kamery podaje się w stopniach.
"""

import argparse
from math import cos, radians, sin
from pathlib import Path

import bpy
from mathutils import Vector

from most import bryla, zapisz
from zestaw import (
    BRAZ, CIEMNY, JASNY, STAL, czujnik, kolnierz, obejma, pierscien,
    przegub, rura, tocz, ucho, walec, wiazka, zawor,
)


def promien(z):
    # Krzywa dzwonu z łagodnym przejściem w gardziel.
    t = z / 1.53
    return .65 - .18*t - .365*t*t


def dysza():
    wysokosci = [1.53*i/26 for i in range(27)]
    profil = [(promien(z), z) for z in wysokosci]
    profil += [(.096, 1.55), (.093, 1.57), (.096, 1.59), (.108, 1.615)]
    zew = [(r+.014, z) for r, z in profil]
    barwy = ["#877369", "#A89479", "#999598", "#89909B", "#9399A1",
             "#A6A39C", "#ADA69B", "#A29A8B", "#918686", "#858390",
             "#888D99", "#9E9FA3", "#A29E98", "#A69F94", "#AFA699",
             "#A59781", "#A18F80", "#A39A92", "#9296A2", "#828999",
             "#7F7C85", "#917D70", "#A58C6F", "#8E7865", "#716464",
             "#68677A", "#656985", "#726877", "#95705B", BRAZ, BRAZ]
    sciany = zew + profil[::-1] + zew[:1]
    kolory = barwy + ["#494249"]*len(profil) + barwy[:1]
    dzwon = tocz("Płaszcz", (0, 0, 0), sciany, STAL, 144, zamknij=False,
                 rodzaj=bryla.DYSZA, barwy=kolory)
    dzwon["obwod"] = 256*.016
    for z, h, dr in ((.015, .014, .012), (.12, .005, .005),
                     (.42, .009, .009), (.81, .009, .009),
                     (1.14, .007, .01), (1.36, .006, .008)):
        pas = [(promien(z+t*h)+.013+d*dr, z+t*h)
               for t, d in ((-1, 0), (-.65, 1), (.65, 1), (1, 0))]
        tocz("Żebro", (0, 0, 0), pas, JASNY, 128, zamknij=False)


def komora():
    tocz("Komora", (0, 0, 0), [(.12, 1.61), (.147, 1.65), (.192, 1.71),
         (.211, 1.76), (.216, 1.82), (.216, 2.03), (.245, 2.09),
         (.245, 2.21), (.21, 2.32), (.168, 2.42), (.16, 2.86)],
         "#797B80", 72, faza=.005)
    for z in (1.78, 1.83, 1.88, 1.93, 1.98):
        pierscien((0, 0, z), .215, .007, STAL, n=64)
    pierscien((0, 0, 1.53), .153, .049, "#867769", n=72, boki=16)
    kolnierz((0, 0, 2.07), .292, ile=30)
    kolnierz((0, 0, 2.32), .254, ile=24, kolor=CIEMNY)
    przegub(3.1, .22)
    for znak in (-1, 1):
        ucho((0, znak*.242, 2.23), (1, 0, 0), .061)


def pompa(znak, r, z):
    x = .344*znak
    y = .055*znak
    profil = [(.43, -.38), (.57, -.36), (.65, -.31), (.71, -.22),
              (.76, -.18), (.94, -.14), (1, -.09), (1, -.01),
              (.92, .045), (.82, .074), (.8, .19), (.73, .24),
              (.61, .27), (.48, .29), (.47, .36)]
    tocz("Turbopompa", (x, y, z), [(a*r, b) for a, b in profil],
         "#92969B" if znak > 0 else "#8D847B", 48, faza=.004)
    kolnierz((x, y, z-.04), r*1.12, ile=16)
    for h, skala in ((-.23, .72), (.116, .8), (.17, .8), (.32, .48)):
        pierscien((x, y, z+h), r*skala, .008, JASNY)
    walec((x, y, z+.36), r*.62, .036, STAL, faza=.004)
    walec((x, y, z+.38), r*.44, .006, CIEMNY, faza=.001)
    zawor((x, y-r*.8, z+.12), (0, -1, 0), .063)
    rura([(x, y, z-.34), (x, y, 2.15), (.18*znak, y, 2.15)],
         .086, "#858990", 28)
    rura([(x, y, z+.22), (x, y, 2.8), (.1*znak, 0, 2.8)], .074, STAL)


def glowica():
    tocz("Rozdzielacz", (0, 0, 2.4), [(.179, -.07), (.193, .01),
         (.193, .075), (.167, .105), (.167, .22), (.184, .25),
         (.184, .3), (.16, .33)], "#797774", 56, faza=.004)
    kolnierz((0, 0, 2.66), .2, ile=18)
    for z in (2.43, 2.48, 2.56, 2.59):
        pierscien((0, 0, z), .193 if z < 2.5 else .168, .005, JASNY)
    rura([(-.33, -.1, 2.7), (-.315, -.217, 2.75),
          (-.14, -.226, 2.79), (0, -.19, 2.74), (0, -.09, 2.67)],
         .062, "#B8B8B3", 24)
    rura([(.345, .1, 2.72), (.3, .215, 2.76), (.09, .24, 2.82),
          (0, .13, 2.89)], .068, "#9FA4A7", 24)
    for znak in (-1, 1):
        x = znak*.344
        z = 2.51 if znak < 0 else 2.56
        p = (x, znak*.055, z+.385)
        pierscien(p, .074 if znak < 0 else .082, .004, JASNY)
    zawor((.014, -.17, 2.5), (0, -1, 0), .06)
    czujnik((.014, -.236, 2.5), (0, -1, 0), .019)


def kolektory():
    rura([(-.35, -.11, 2.46), (-.39, -.29, 2.46),
          (-.29, -.347, 2.27), (-.28, -.32, 1.94),
          (-.235, -.21, 1.62), (-.16, -.045, 1.53),
          (-.14, 0, 1.53)], .053, "#AEABA0", 28)
    obejma((-.285, -.3335, 2.105), .053, (.01, .027, -.33))
    rura([(.36, -.04, 2.47), (.39, -.265, 2.47), (.29, -.343, 2.32),
          (.085, -.316, 2.28), (.06, -.15, 2.24)], .077, STAL, 32)
    czujnik((0, .173, 2.54), (0, 1, 0), .032)
    wiazka([(0, .23, 2.54), (0, .267, 2.54),
            (-.217, .263, 2.49), (-.34, .18, 2.43),
            (-.344, .069, 2.43)], .012, [])
    rura([(.37, .13, 2.48), (.39, .32, 2.48), (.27, .33, 2.19),
          (.238, .258, 1.8), (.155, .09, 1.53), (.14, 0, 1.53)],
         .048, "#989592", 24)
    obejma((.38, -.166, 2.47), .077, (.03, -.225, 0))
    obejma((.254, .294, 1.995), .048, (-.032, -.072, -.39))
    czujnik((-.214, 0, 1.9), (-1, 0, 0))
    wiazka([(-.26, 0, 1.9), (-.31, 0, 1.9), (-.31, 0, 2.15),
            (-.344, -.05, 2.31)], .009,
           [((-.31, 0, 2.02), (0, 0, 1))])


def scena():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    dysza()
    komora()
    pompa(-1, .166, 2.51)
    pompa(1, .185, 2.56)
    glowica()
    kolektory()


def celuj(obj, punkt):
    obj.location = punkt
    kierunek = Vector((0, 0, 1.49)) - obj.location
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
    tlo.inputs[0].default_value = (.017, .024, .038, 1)
    softbox((-3, -3, 5), 530, 2, 5, (1, .91, .8))
    softbox((3, 1, 3), 860, 1, 5, (.68, .82, 1))
    softbox((0, 3, 4), 550, 3, 2, (1, .94, .83))
    softbox((2, -4, 1), 192, .65, 4, (.85, .92, 1))
    bpy.ops.object.camera_add()
    scena.camera = bpy.context.object
    celuj(scena.camera, (7*sin(kat), -7*cos(kat), 2.56))
    scena.camera.data.lens = 68
    scena.render.engine = 'CYCLES'
    scena.cycles.samples = 12
    scena.cycles.use_denoising = True
    scena.render.resolution_percentage = 100
    scena.render.resolution_x = 800
    scena.render.resolution_y = 800
    scena.render.image_settings.file_format = 'JPEG'
    scena.render.image_settings.quality = 96
    return scena


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--kat", type=float, default=28)
    parser.add_argument("--podglad", action="store_true")
    args = parser.parse_args()
    scena()
    plan = studio(radians(args.kat))
    plan.render.filepath = str(args.folder / "raptor.jpg")
    if not args.podglad:
        zapisz("silnik-raptor-3")
        bpy.ops.wm.save_as_mainfile(filepath=str(args.folder / "raptor.blend"))
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
