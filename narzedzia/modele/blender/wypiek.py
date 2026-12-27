"""Wypiek Cycles na gotowe UV. Jednostką sceny jest metr.

Wywołaj wypiecz w trybie obiektowym. Materiały źródeł jak w most.py,
z jednym Principled BSDF podłączonym bezpośrednio do wyjścia.
Cel musi mieć rozłączne wyspy UV w kwadracie 0..1, z odstępem
co najmniej dwóch marginesów. Kierunek +Y normalnej to rosnące V.
"""

from contextlib import ExitStack, contextmanager

import bpy
import numpy as np

from most import kolumna
import kpbr


@contextmanager
def kopia(obj):
    nowy = obj.copy()
    nowy.hide_render = False
    nowy.data = obj.data.copy()
    bpy.context.collection.objects.link(nowy)
    siatka = nowy.data
    try:
        yield nowy
    finally:
        bpy.data.objects.remove(nowy, do_unlink=True)
        bpy.data.meshes.remove(siatka)


def wejscie(graf, skad, dokad):
    if skad.is_linked:
        graf.links.new(skad.links[0].from_socket, dokad)
    else:
        dokad.default_value = skad.default_value


def ustaw(mat, zasieg=None, bsdf=None):
    graf = mat.node_tree
    wyjscie = graf.get_output_node('CYCLES').inputs['Surface']
    if bsdf is None:
        bsdf = wyjscie.links[0].from_node
    if bsdf.type != 'BSDF_PRINCIPLED':
        raise ValueError(f"{mat.name}: wymagany Principled BSDF")
    emisja = graf.nodes.new('ShaderNodeEmission')
    if zasieg is None:
        wejscie(graf, bsdf.inputs['Base Color'], emisja.inputs[0])
    else:
        rgb = graf.nodes.new('ShaderNodeCombineColor')
        wejscie(graf, bsdf.inputs['Metallic'], rgb.inputs[0])
        wejscie(graf, bsdf.inputs['Roughness'], rgb.inputs[1])
        ao = graf.nodes.new('ShaderNodeAmbientOcclusion')
        ao.inputs['Distance'].default_value = zasieg
        ao.samples = 16
        graf.links.new(ao.outputs['AO'], rgb.inputs[2])
        graf.links.new(rgb.outputs[0], emisja.inputs[0])
    graf.links.new(emisja.outputs[0], wyjscie)
    return bsdf


def przebieg(obraz, rodzaj, zapas, margines):
    wynik = bpy.ops.object.bake(
        type=rodzaj, use_selected_to_active=True, use_clear=True,
        cage_extrusion=zapas, max_ray_distance=2*zapas,
        margin=margines, margin_type='EXTEND', normal_space='TANGENT',
        normal_r='POS_X', normal_g='POS_Y', normal_b='POS_Z')
    if 'FINISHED' not in wynik:
        raise RuntimeError(f"Błąd wypieku {rodzaj}")
    w, h = obraz.size
    dane = np.empty((h, w, 4), 'f')
    obraz.pixels.foreach_get(dane.ravel())
    return dane[..., :3].clip(0, 1)


def material(stos, wzor=None):
    mat = wzor.copy() if wzor else bpy.data.materials.new("Odbiorca")
    stos.callback(bpy.data.materials.remove, mat, do_unlink=True)
    return mat


def przygotuj(stos, cel, zrodla, obraz):
    odbiorca = stos.enter_context(kopia(cel))
    odbiorca.data.uv_layers.active.active_render = True
    odbiorca.data.materials.clear()
    mat = material(stos)
    odbiorca.data.materials.append(mat)
    wezly = mat.node_tree.nodes
    tekstura = wezly.new('ShaderNodeTexImage')
    tekstura.image = obraz
    wezly.active = tekstura
    odbiorca.select_set(True)
    bpy.context.view_layer.objects.active = odbiorca
    kopie = {}
    for obj in zrodla:
        dawca = stos.enter_context(kopia(obj))
        dawca.select_set(True)
        if not dawca.material_slots:
            raise ValueError(f"{obj.name}: brak materiału")
        for slot in dawca.material_slots:
            wzor = slot.material
            if not wzor or not wzor.node_tree:
                raise ValueError(f"{obj.name}: pusty materiał")
            if wzor not in kopie:
                kopie[wzor] = material(stos, wzor)
            slot.material = kopie[wzor]
    return kopie.values()


def wypiecz(plik, cel, zrodla, rozmiar, krok, zapas, ao=.05, margines=8):
    """Zapisuje KPBR. Krok teksela, zasięg promieni ±zapas i AO w m."""
    w, h = rozmiar
    if any(b < 1 or b > 1024 or b & (b-1) for b in (w, h)):
        raise ValueError("Boki muszą być potęgami 2 do 1024")
    if not zrodla or cel in zrodla or min(zapas, ao, krok) <= 0:
        raise ValueError("Sprawdź źródła i odległości")
    if not cel.data.uv_layers.active:
        raise ValueError("Brak UV celu")
    uv = kolumna(cel.data.uv_layers.active.uv, "vector", 2)
    if not len(uv) or not np.all((uv >= 0) & (uv <= 1)):
        raise ValueError("UV poza kwadratem 0..1")
    scena = bpy.context.scene
    warstwa = bpy.context.view_layer
    with ExitStack() as stos:
        stos.callback(setattr, warstwa.objects, 'active',
                      warstwa.objects.active)
        for obj in bpy.context.selected_objects:
            stos.callback(obj.select_set, True)
            obj.select_set(False)
        stos.callback(setattr, scena.render, 'engine', scena.render.engine)
        stos.callback(setattr, scena.cycles, 'samples', scena.cycles.samples)
        scena.render.engine = 'CYCLES'
        scena.cycles.samples = 1
        obraz = bpy.data.images.new("Wypiek", w, h, float_buffer=True,
                                    is_data=True, alpha=True)
        stos.callback(bpy.data.images.remove, obraz, do_unlink=True)
        # Duplikat w tym samym miejscu zaciemni?by po?ow? pr?bek AO.
        for obj in scena.objects:
            if not obj.hide_render:
                stos.callback(setattr, obj, 'hide_render', False)
                obj.hide_render = True
        materialy = przygotuj(stos, cel, zrodla, obraz)
        mapa = np.empty((h, w, 9), 'f')
        n = przebieg(obraz, 'NORMAL', zapas, margines)*2-1
        n[..., 2] = np.maximum(0, n[..., 2])
        n[np.linalg.norm(n, axis=2) < 1e-5] = (0, 0, 1)
        mapa[..., 4:7] = n
        wezly = [(mat, ustaw(mat)) for mat in materialy]
        mapa[..., :3] = przebieg(obraz, 'EMIT', zapas, margines)
        for mat, bsdf in wezly:
            ustaw(mat, ao, bsdf)
        scena.cycles.samples = 8
        mapa[..., [3, 7, 8]] = przebieg(obraz, 'EMIT', zapas, margines)
        kpbr.zapisz(plik, mapa, krok)
