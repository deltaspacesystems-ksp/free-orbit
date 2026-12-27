"""Atlas Raptora. Dwa rozwinięcia dyszy i pasy wspólne dla osprzętu."""

import bpy
import numpy as np

from most import bryla, kolumna
import kpbr

GRAFIT = "#444855"
CIEN = "#292D37"
TYTAN = "#787C86"
PALETA = [GRAFIT, CIEN, TYTAN, "#525862", "#A5A6A3", "#CFCDC4"]


def rozwin(obj):
    # Zestaw buduje kolejne pierścienie z n punktów, potem denka.
    mesh = obj.data
    n = mesh.polygons[0].vertices[3]
    liczba = len(mesh.vertices) // n
    rogi = kolumna(mesh.loops, "vertex_index", 1, 'i').ravel()
    pas = (liczba-1)*n*4
    u = (rogi % n)/n
    u[:pas].reshape(-1, n, 4)[:, -1, 1:3] = 1
    v = (rogi // n)/(liczba-1)
    if "dzwon" in obj:
        # Osobne wyspy z zapasem na filtrowanie przy wylocie.
        z = kolumna(mesh.vertices, "co", 3)[rogi, 2]
        v = 8 + 304*z/1.53
        start = (obj["dzwon"]-1)*4*n
        v[start:] = 328 + 80*z[start:]/1.53
    else:
        kolor = mesh.materials[0].name.split()[1]
        if obj.name == "Pompa":
            v = 491 + 18*v
        else:
            v = 416 + PALETA.index(kolor)*12 + 3 + 6*v
        # Zapas na błąd interpolacji modyfikatora fazy przed KMDL.
        u = .000001 + .999998*u
        u[pas:] = .5
    uv = np.column_stack((u, v/512)).astype('f')
    # Żaden bok czworokąta nie może przeskoczyć przez cały atlas.
    boki = uv[:pas, 0].reshape(-1, 4)
    assert np.ptp(boki, axis=1).max() <= 1/n + 1e-6
    assert uv.min() >= 0 and uv.max() <= 1
    mesh.uv_layers.new().uv.foreach_set("vector", uv.ravel())


def wykonczenie(mapa, x, y, szum, ziarno):
    # Wnętrze po próbie. Pasy nalotu biegną z gazem, odcień tlenków
    # zmienia się w poprzek strugi. Zasięg i barwa są przybliżeniem.
    gardziel = mapa[320:416]
    smugi = szum(14, 188)
    h = (y-328)/80 + .042*smugi
    nalot = np.clip(.51-h, 0, .48)
    zloty = np.exp(-((h-.56)/.18)**2)
    blekit = np.exp(-((h-.81)/.14)**2)
    kolor = 1 + zloty[..., None]*[.41, .15, -.17]
    kolor += blekit[..., None]*[-.12, .02, .38]
    kolor *= (1-nalot+.07*smugi)[..., None]
    gardziel[..., :3] *= kolor[320:416]
    gardziel[..., 7] += .32*nalot[320:416]
    gardziel[..., 3] -= .68*nalot[320:416]
    # Cztery próbki na kanał. Już pierwszy mip ma zerową średnią
    # składowej poprzecznej, a KPBR przenosi rozrzut do szorstkości.
    kanaly = .14*np.cos(np.pi*x[320:416]/2)
    assert abs(kanaly.reshape(-1, 2).mean(axis=1)).max() < .0001
    gardziel[..., 4] += kanaly

    # Ślad toczenia, drobne przetarcia wargi i spoina pod obejmą.
    z = (y-8)*1.53/304
    rysy = szum(512, 16)
    spoina = (z-1.093)/.006 + .1*smugi
    grzbiet = np.exp(-spoina**2)
    brzeg = np.exp(-((z-.012)/.023)**2)
    tarcie = brzeg*np.clip(.34+.37*smugi+.24*ziarno, 0, 1)
    plaszcz = mapa[:320]
    plaszcz[..., :3] *= (1+.52*tarcie+.13*grzbiet)[:320, :, None]
    plaszcz[..., 5] += (.17*spoina*grzbiet+.005*rysy)[:320]
    plaszcz[..., 7] -= (.12*tarcie+.012*rysy)[:320]
    mapa[416:, :, 5] += .024*rysy[416:]
    mapa[416:, :, 7] += .036*rysy[416:]

    # Cienki, nieciągły szron przy zimnym króćcu. Lód rozprasza
    # światło, więc równocześnie maleje udział odbicia od metalu.
    pompa = mapa[488:]
    pyl = szum(180, 51)[488:] + .36*ziarno[488:]
    styk = np.exp(-((y[488:]-506)/2.3)**2)
    lod = styk*np.clip(.07+.11*pyl, 0, .35)
    pompa[..., :3] += lod[..., None]*[.46, .54, .62]
    pompa[..., 3] *= 1-lod
    pompa[..., 7] += .35*lod


def wypal():
    # Wypiek analityczny w cylindrycznych współrzędnych powierzchni.
    # Periodyczna interpolacja w poziomie nie zostawia szwu na metalu.
    rng = np.random.default_rng(301)
    y, x = np.mgrid[:512, :1024].astype('f') + .5

    def szum(h, w):
        pole = rng.standard_normal((h+1, w)).astype('f')
        a, b = x*w/1024, y*h/512
        i, j = a.astype(int), b.astype(int)
        t, s = a-i, b-j
        t, s = t*t*(3-2*t), s*s*(3-2*s)

        def poziom(k):
            return pole[k, i]*(1-t) + pole[k, (i+1) % w]*t

        return poziom(j)*(1-s) + poziom(j+1)*s

    plamy = szum(9, 23)*.048 + szum(28, 73)*.028 + szum(95, 231)*.012
    ziarno = rng.standard_normal(x.shape).astype('f')
    mapa = np.ones((*x.shape, 9), 'f')
    mapa[..., :3] = bryla.barwa(GRAFIT)
    mapa[..., 3] = .58
    mapa[..., 7] = .51
    mapa[320:416, :,:3] = bryla.barwa(CIEN)
    mapa[320:416, :, 7] = .59
    for i, kolor in enumerate(PALETA):
        pas = mapa[416+i*12:428+i*12]
        pas[..., :3] = bryla.barwa(kolor)
        pas[..., 3] = .57 if i < 2 else .78
        pas[..., 7] = .415 if i < 2 else .30
    mapa[416:440, :, :3] *= 1.32
    mapa[440:464, :, :3] *= 1.22
    mapa[488:] = mapa[416:428].repeat(2, axis=0)
    mapa[..., :3] *= (1 + plamy + .022*ziarno)[..., None]
    # Satynowa strefa obróbki pod pierścieniem i cień jego krawędzi.
    z = (y[:320]-8)*1.53/304
    pas = np.clip((z-1.28)*350, 0, 1)*np.clip((1.405-z)*350, 0, 1)
    mapa[:320, :, :3] *= (1 + .32*pas)[..., None]
    mapa[:320, :, 7] -= .061*pas
    mapa[..., 4] = .006*ziarno
    mapa[..., 5] = .009*szum(512, 92)
    mapa[..., 7] += .4*plamy + .012*ziarno
    mapa[:320, :, 8] = np.clip((312-y[:320])/38, .56, 1)
    mapa[:320, :, 8] *= 1-.34*np.exp(-((z-1.25)/.054)**2)
    mapa[320:416, :, 8] = np.clip((408-y[320:416])/100, .12, .78)
    wykonczenie(mapa, x, y, szum, ziarno)
    mapa[..., :3] = np.minimum(mapa[..., :3], 1)
    return mapa


def atlas():
    for obj in bpy.context.scene.objects:
        if obj.type == 'MESH':
            rozwin(obj)
    mapa = wypal()
    assert np.max(abs(mapa[:, 0, :3]-mapa[:, -1, :3])) < .15
    return mapa

def podglad(mapa):
    """Podłącza ten sam wypiek liniowy do materiału podglądu Cycles."""
    mat = bpy.data.materials.new("Raptor 3")
    graf = mat.node_tree
    bsdf = graf.nodes.get("Principled BSDF")

    def obraz(nazwa, dane):
        img = bpy.data.images.new(nazwa, 1024, 512, float_buffer=True)
        img.colorspace_settings.name = 'Non-Color'
        img.alpha_mode = 'CHANNEL_PACKED'
        img.pixels.foreach_set(dane.astype('f').ravel())
        img.pack()
        mapa = graf.nodes.new("ShaderNodeTexImage")
        mapa.image = img
        return mapa.outputs

    baza = obraz("Powłoka", mapa[..., :4])
    detal = mapa[..., 4:8].copy()
    detal[..., :3] = .5 + .5*detal[..., :3]
    faktura = obraz("Faktura", detal)
    normalna = graf.nodes.new("ShaderNodeNormalMap")
    graf.links.new(faktura[0], normalna.inputs["Color"])
    graf.links.new(normalna.outputs[0], bsdf.inputs["Normal"])
    graf.links.new(baza[0], bsdf.inputs["Base Color"])
    graf.links.new(baza[1], bsdf.inputs["Metallic"])
    graf.links.new(faktura[1], bsdf.inputs["Roughness"])
    for obj in bpy.context.scene.objects:
        if obj.type == 'MESH':
            obj.data.materials[0] = mat
