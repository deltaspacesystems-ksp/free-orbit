"""Blender (+Z) → KMDL (+Y). Wymiary w metrach, kolory w sRGB."""

import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import bryla


def wykonczenie(obiekt, faza):
    """Fazuje ostre krawędzie i zachowuje płaskie czoła odlewów."""
    if faza:
        skos = obiekt.modifiers.new("Faza", 'BEVEL')
        skos.width = faza
        skos.segments = 2
        skos.angle_limit = 0.48
        skos.harden_normals = True
        normy = obiekt.modifiers.new("Normalne", 'WEIGHTED_NORMAL')
        normy.keep_sharp = True


def kanaly(graf, bsdf):
    # Tak jak w materials.glsl, 256 kanałów na obwodzie dyszy.
    def wezel(typ):
        return graf.nodes.new("ShaderNode" + typ)

    polacz = graf.links.new
    wsp = wezel("TexCoord")
    osie = wezel("SeparateXYZ")
    polacz(wsp.outputs["Object"], osie.inputs[0])
    kat = wezel("Math")
    kat.operation = 'ARCTAN2'
    polacz(osie.outputs[1], kat.inputs[0])
    polacz(osie.outputs[0], kat.inputs[1])
    skala = wezel("Math")
    skala.operation = 'MULTIPLY'
    skala.inputs[1].default_value = 256
    polacz(kat.outputs[0], skala.inputs[0])
    rowek = wezel("Math")
    rowek.operation = 'SINE'
    polacz(skala.outputs[0], rowek.inputs[0])
    relief = wezel("Bump")
    relief.inputs["Strength"].default_value = .38
    relief.inputs["Distance"].default_value = .001
    polacz(rowek.outputs[0], relief.inputs["Height"])
    polacz(relief.outputs[0], bsdf.inputs["Normal"])


def powierzchnia(kod, rodzaj):
    """Wspólny metal podglądu z barwą z wierzchołków."""
    nazwa = f"{rodzaj} {kod}"
    if nazwa in bpy.data.materials:
        return bpy.data.materials[nazwa]
    mat = bpy.data.materials.new(nazwa)
    graf = mat.node_tree
    bsdf = graf.nodes.get("Principled BSDF")
    kolor = graf.nodes.new("ShaderNodeVertexColor")
    kolor.layer_name = "Patyna"
    graf.links.new(kolor.outputs[0], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0 if rodzaj == bryla.GUMA else .88
    szorstkosc = .26 if rodzaj == bryla.STAL else .36
    bsdf.inputs["Roughness"].default_value = szorstkosc
    if rodzaj == bryla.DYSZA:
        kanaly(graf, bsdf)
    return mat


def element(nazwa, punkty, sciany, kolor, faza=0, rodzaj=bryla.STAL,
            odcienie=None):
    """Dodaje siatkę z jednym materiałem i opcjonalną listą barw."""
    mesh = bpy.data.meshes.new(nazwa)
    mesh.from_pydata(punkty, [], sciany, shade_flat=False)
    mesh.update()
    if rodzaj == bryla.DYSZA:
        mesh.set_sharp_from_angle(angle=.85)
    if not faza and len(sciany[-1]) > 4:
        for i in (-1, -2):
            mesh.polygons[i].use_smooth = False
        if len(sciany[-1]) == 6:
            mesh.polygons.foreach_set("use_smooth", [False]*len(sciany))
    obj = bpy.data.objects.new(nazwa, mesh)
    bpy.context.collection.objects.link(obj)
    obj["rodzaj"] = rodzaj
    mesh.materials.append(powierzchnia(kolor, rodzaj))
    dane = mesh.color_attributes.new("Patyna", 'FLOAT_COLOR', 'POINT')
    paleta = {k: (*bryla.barwa(k), 1.) for k in set(odcienie or [kolor])}
    rgba = [paleta[k] for k in odcienie or [kolor] * len(punkty)]
    dane.data.foreach_set("color", np.asarray(rgba, 'f').ravel())
    wykonczenie(obj, faza)
    return obj


def kolumna(dane, nazwa, ile, typ='f'):
    wynik = np.empty((len(dane), ile), typ)
    dane.foreach_get(nazwa, wynik.ravel())
    return wynik


def obroc(tablica):
    return tablica[:, [0, 2, 1]] * [1, 1, -1]


def rozwin(punkty, sciany, obwod):
    # Stały obwód utrzymuje ciągłość kanałów aż do gardzieli.
    x, y, z = punkty.T
    kat = np.arctan2(-z, x) / (2 * np.pi)
    szew = np.ptp(kat[sciany], axis=1) > .5
    przesun = szew[:, None] & (kat[sciany] < 0)
    return np.column_stack((kat * obwod, y)), przesun


def odczytaj(obj, mapa=False):
    mesh = obj.data
    mesh.calc_loop_triangles()
    macierz = np.array(obj.matrix_world)
    xyz = kolumna(mesh.vertices, "co", 3)
    punkty = obroc(xyz @ macierz[:3, :3].T + macierz[:3, 3])
    indeks = kolumna(mesh.loops, "vertex_index", 1, 'i').ravel()
    normy = kolumna(mesh.corner_normals, "vector", 3)
    normy = obroc(normy @ np.linalg.inv(macierz[:3, :3]))
    normy /= np.linalg.norm(normy, axis=1, keepdims=True)
    petle = kolumna(mesh.loop_triangles, "loops", 3, 'i')
    if np.linalg.det(macierz[:3, :3]) < 0:
        petle = petle[:, ::-1]
    obwod = obj.get("obwod", 1.)
    miejsca, szew = rozwin(punkty, indeks[petle], obwod)
    # Na szwie i ostrych krawędziach potrzebne są osobne wierzchołki.
    klucz = np.column_stack((indeks, normy.round(5)))
    if mapa:
        warstwa = mesh.uv_layers.active
        if not warstwa:
            raise ValueError(f"{obj.name}: brak UV")
        uv = kolumna(warstwa.uv, "vector", 2)
        klucz = np.column_stack((klucz, uv))
    dane = np.column_stack((klucz[petle.ravel()], szew.ravel()))
    _, pierwsze, odwrotne = np.unique(
        dane, axis=0, return_index=True, return_inverse=True)
    rogi = petle.ravel()[pierwsze]
    wybor = indeks[rogi]
    wynik = bryla.Bryla(punkty[wybor], normy[rogi], miejsca[wybor],
                        odwrotne.reshape(-1, 3), obj["rodzaj"])
    wynik.places[:, 0] += szew.ravel()[pierwsze] * obwod
    if mapa:
        wynik.uv = uv[rogi]
    barwy = mesh.color_attributes["Patyna"].data
    wynik.colors = kolumna(barwy, "color", 4)[wybor, :3].astype(float)
    return wynik


def polacz(czesci):
    suma = 0
    for czesc in czesci:
        czesc.faces += suma
        suma += len(czesc.points)
    wynik = czesci[0]
    for pole in vars(wynik):
        wartosci = [getattr(c, pole) for c in czesci]
        setattr(wynik, pole, np.concatenate(wartosci))
    return wynik


def zapisz(nazwa, limit=120000, mapa=False):
    """Eksportuje oznaczone obiekty po modyfikatorach. AO trafia do alfa.

    Z mapa=True każda siatka musi mieć aktywne UV we wspólnym atlasie
    0..1. Wypiekaj na tej samej geometrii i warstwie UV. Metry materiału
    mieszczą się wtedy w [-32, 32). Bez mapy powstaje nadal KMDL 2.
    """
    graf = bpy.context.evaluated_depsgraph_get()
    model = polacz([odczytaj(obj, mapa) for obj in graf.objects
                    if obj.type == 'MESH' and "rodzaj" in obj])
    if len(model.faces) > limit:
        raise ValueError(f"{len(model.faces)} trójkątów, limit {limit}")
    # Otarcia na wystających brzegach, drobne smugi po obróbce.
    x, y, z = model.points.T
    # Krawędź wypukła wystaje ponad średnią płaszczyznę sąsiadów.
    i = model.faces.ravel()
    j = np.roll(model.faces, 1, axis=1).ravel()
    delta = model.points[i] - model.points[j]
    skok = np.einsum("ij,ij->i", delta, model.normals[i])
    skok /= np.maximum(np.linalg.norm(delta, axis=1), 1e-8)
    brzeg = np.zeros(len(x))
    np.maximum.at(brzeg, i, np.clip(skok * 3, 0, 1))
    zuzycie = .96 + .09 * brzeg + .025 * np.sin(185 * y + 9 * x - 5 * z)
    model.colors = np.clip(model.colors * zuzycie[:, None], 0, 1)
    uv = vars(model).pop("uv", None)
    return bryla.zapisz(nazwa, model, uv=uv)
