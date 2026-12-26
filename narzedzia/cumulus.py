"""Hoduje cumulusy w symulacji powietrza i zapisuje je dla gry.

Słońce grzeje grunt, ciepłe i wilgotne bąble idą w górę, para skrapla się,
oddaje ciepło i chmura rośnie dalej, aż zatrzyma ją cieplejsze powietrze.
Kształty biorą się więc z ruchu powietrza, a nie z rysowania.

Użycie: python cumulus.py male|duze folder [godziny]
        python cumulus.py zapisz male.npy duze.npy plik.clouds

Równania Boussinesqa z parą wodną, siatka okresowa w poziomie. Profile
startowe są zbliżone do pomiarów BOMEX (Siebesma i in. 2003,
doi 10.1175/1520-0469(2003)60<1201:ALESIS>2.0.CO;2), z silniejszym
grzaniem jak latem nad lądem. Liczy na karcie graficznej przez PyTorch.
"""

import sys
from pathlib import Path

import numpy as np
import torch
import torch.nn.functional as F

G = 9.81            # m/s2
HEAT = 1004.0       # J/(kg K), ciepło właściwe powietrza
LATENT = 2.5e6      # J/kg, ciepło skraplania
GAS = 287.0         # J/(kg K)
CARD = "cuda"

# Odmiana: krok siatki w m, liczba warstw, strumień ciepła w K m/s i pary
# w m/s, profile (wysokość m, wartość) temperatury w K i wody w g/kg.
KINDS = {
    "male": dict(
        cell=30.0, layers=112, heat=0.030, vapour=0.8e-4,
        warm=[
            (0, 298.7), (750, 298.7), (950, 299.3), (1900, 303.0),
            (2400, 308.5), (4000, 316.0)],
        water=[(0, 14.6), (750, 14.3), (950, 12.8), (1900, 9.0), (2400, 4.0),
               (4000, 2.5)]),
    "duze": dict(
        cell=40.0, layers=144, heat=0.045, vapour=1.0e-4,
        warm=[
            (0, 298.7), (750, 298.7), (950, 299.3), (3900, 312.0),
            (4600, 319.0), (6000, 326.0)],
        water=[(0, 14.8), (750, 14.5), (950, 13.0), (3900, 5.0), (4600, 2.0),
               (6000, 1.0)]),
}
SIDE = 256          # komórek w poziomie


def profile(points, heights):
    return torch.tensor(
        np.interp(heights, *zip(*points)), dtype=torch.float32, device=CARD)


class Air:
    """Pudełko powietrza; tablice mają osie [wysokość, y, x]."""

    def __init__(self, kind):
        self.kind = kind
        self.cell, layers = kind["cell"], kind["layers"]
        heights = (np.arange(layers) + 0.5) * self.cell
        shape = (layers, SIDE, SIDE)

        def column(values):
            return values.view(-1, 1, 1)

        # Ciśnienie w stałej temperaturze potencjalnej 300 K, liczonej
        # od 1000 hPa; przy gruncie jest 1015 hPa.
        exner = 1.0043 - G * torch.tensor(
            heights, dtype=torch.float32, device=CARD) / (HEAT * 300)
        self.exner = column(exner)
        self.pressure = 1.0e5 * self.exner ** (HEAT / GAS)
        self.warm = column(profile(kind["warm"], heights)).expand(
            shape).clone()
        self.water = column(profile(kind["water"], heights)).expand(
            shape).clone() * 1e-3
        self.warm_start = self.warm.clone()
        self.water_start = self.water.clone()
        # Drobny nieporządek przy gruncie, z którego rosną pierwsze bąble.
        noise = torch.randn(shape, device=CARD) * 0.15
        noise[int(800 / self.cell):] = 0
        self.warm += noise
        self.wind = torch.zeros((3, *shape), device=CARD)   # x, y, z
        # Pod samym szczytem ruch gaśnie, żeby fale się nie odbijały.
        top = layers * self.cell
        self.sponge = column(torch.tensor(
            np.clip((heights - 0.82 * top) / (0.18 * top), 0, 1) ** 2,
            dtype=torch.float32, device=CARD)) / 60
        self.waves = self.wave_numbers(layers)

    def wave_numbers(self, layers):
        def of(count, half=False):
            f = torch.fft.rfftfreq if half else torch.fft.fftfreq
            return f(count, self.cell, device=CARD) * 2 * np.pi
        # W pionie odbicie lustrzane, więc dwa razy więcej warstw.
        z, y, x = torch.meshgrid(
            of(2 * layers), of(SIDE), of(SIDE, True), indexing="ij")
        return x, y, z

    def liquid(self):
        """Woda skroplona, kg/kg, po wyrównaniu temperatury i pary."""
        liquid = torch.zeros_like(self.water)
        base = self.warm * self.exner
        for _ in range(4):
            heat = base + LATENT / HEAT * liquid
            press = 611.2 * torch.exp(
                17.67 * (heat - 273.15) / (heat - 29.65))
            most = 0.622 * press / (self.pressure - 0.378 * press)
            slope = 1 + LATENT ** 2 * most / (HEAT * 461.5 * heat ** 2)
            liquid = (liquid + (self.water - liquid - most) / slope
                      ).clamp(min=0)
        return liquid

    def advect(self, fields, step):
        """Przenosi pola z wiatrem: krok w tył, w przód i poprawka."""
        layers = fields.shape[1]
        size = torch.tensor(
            [SIDE + 8, SIDE + 8, layers + 2], device=CARD).float()
        z, y, x = torch.meshgrid(
            torch.arange(layers, device=CARD).float() + 1,
            torch.arange(SIDE, device=CARD).float() + 4,
            torch.arange(SIDE, device=CARD).float() + 4, indexing="ij")
        moved = (self.wind * step / self.cell).clamp(-3.9, 3.9)

        def sample(values, sign):
            wide = F.pad(values[None], (4, 4, 4, 4, 0, 0), mode="circular")
            wide = F.pad(wide, (0, 0, 0, 0, 1, 1), mode="replicate")
            at = torch.stack((
                x - sign * moved[0], y - sign * moved[1],
                z - sign * moved[2]), -1)
            at = (2 * at + 1) / size - 1
            return F.grid_sample(
                wide, at[None], mode="bilinear", padding_mode="border",
                align_corners=False)[0]

        there = sample(fields, 1)
        back = sample(there, -1)
        fixed = there + 0.5 * (fields - back)
        # Poprawka nie może wyjść poza sąsiadów, bo rosłyby kolce.
        around = F.pad(fields[None], (1, 1, 1, 1, 0, 0), mode="circular")
        around = F.pad(around, (0, 0, 0, 0, 1, 1), mode="replicate")
        most = sample(F.max_pool3d(around, 3, 1)[0], 1)
        least = -sample(F.max_pool3d(-around, 3, 1)[0], 1)
        return torch.minimum(torch.maximum(fixed, least), most)

    def close(self):
        """Usuwa z wiatru źródła i ujścia: powietrze się nie ściska."""
        u, v, w = self.wind
        double = torch.stack((
            torch.cat((u, u.flip(0))), torch.cat((v, v.flip(0))),
            torch.cat((w, -w.flip(0)))))
        waves = torch.fft.rfftn(double, dim=(1, 2, 3))
        x, y, z = self.waves
        squared = x * x + y * y + z * z
        squared[0, 0, 0] = 1
        push = (x * waves[0] + y * waves[1] + z * waves[2]) / squared
        waves -= torch.stack((x * push, y * push, z * push))
        # Fale na dwie, trzy komórki siatka liczy źle, więc gasną.
        waves *= torch.exp(-(squared * (self.cell / 2.4) ** 2) ** 8)
        self.wind = torch.fft.irfftn(
            waves, s=double.shape[1:], dim=(1, 2, 3))[:, :u.shape[0]]

    def stir(self, fields, step):
        """Mieszanie wirami mniejszymi niż siatka (Smagorinsky)."""
        def beside(values):
            wide = F.pad(values[None], (1, 1, 1, 1, 0, 0), mode="circular")
            return F.pad(wide, (0, 0, 0, 0, 1, 1), mode="replicate")[0]

        wide = beside(self.wind)
        shear = 0
        for axis in (1, 2, 3):
            middle = [slice(None)] + [slice(1, -1)] * 3
            ahead, back = list(middle), list(middle)
            ahead[axis], back[axis] = slice(2, None), slice(None, -2)
            shear = shear + ((wide[tuple(ahead)] - wide[tuple(back)]) ** 2).sum(0)
        viscous = 0.16 ** 2 * self.cell * torch.sqrt(shear) / 2
        # Udział sąsiadów w jednym kroku; powyżej 1/6 krok by się rozbiegł.
        part = (viscous * step / self.cell ** 2 * 1.4).clamp(max=0.12)
        wide = beside(fields)
        core = wide[:, 1:-1, 1:-1, 1:-1]
        around = (
            wide[:, 2:, 1:-1, 1:-1] + wide[:, :-2, 1:-1, 1:-1]
            + wide[:, 1:-1, 2:, 1:-1] + wide[:, 1:-1, :-2, 1:-1]
            + wide[:, 1:-1, 1:-1, 2:] + wide[:, 1:-1, 1:-1, :-2])
        return core + part * (around - 6 * core)

    def advance(self, step):
        liquid = self.liquid()
        warm = self.warm + LATENT / HEAT / self.exner * liquid
        light = G * (
            warm / 300 + 0.61 * (self.water - liquid) - liquid)
        light -= light.mean((1, 2), keepdim=True)
        self.wind[2] += step * light
        # Grunt grzeje nierówno: gdzie już wieje w górę, tam mocniej.
        near = self.kind["heat"] * step / self.cell
        self.warm[0] += near
        self.water[0] += self.kind["vapour"] * step / self.cell
        rough = torch.sqrt((self.wind[:2, 0] ** 2).sum(0) + 0.01)
        self.wind[:2, 0] *= 1 / (1 + 0.01 * rough * step / self.cell)
        self.close()
        moved = self.advect(self.stir(
            torch.cat((self.wind, self.warm[None], self.water[None])),
            step), step)
        self.wind, self.warm, self.water = moved[:3], moved[3], moved[4]
        fade = 1 / (1 + self.sponge * step)
        self.wind *= fade
        # Średnia pogoda w pudełku wraca do pogody okolicy: w naturze
        # robi to powietrze opadające między chmurami. Bez tego wilgoć
        # zbiera się i po godzinie wszystko zakrywa mgła.
        for now, start in ((self.warm, self.warm_start),
                           (self.water, self.water_start)):
            now += step / 900 * (start - now.mean((1, 2), keepdim=True))


def grow(name, folder, hours):
    torch.manual_seed(7)
    air = Air(KINDS[name])
    time, shot = 0.0, 0
    with torch.no_grad():
        while time < hours * 3600:
            fastest = air.wind.abs().max().item()
            step = min(1.6 * air.cell / max(fastest, 1.0), 6.0)
            air.advance(step)
            time += step
            if time < 3600 or time < 3600 + 600 * shot:
                continue
            shot += 1
            liquid = air.liquid()
            above = liquid > 1e-5
            levels = above.any(2).any(1).nonzero().flatten()
            print(
                f"{time / 60:5.0f} min, wiatr {fastest:4.1f} m/s, zakryte "
                f"{above.any(0).float().mean().item():.0%}, "
                f"od {levels.min().item() * air.cell:.0f} "
                f"do {levels.max().item() * air.cell:.0f} m"
                if len(levels) else f"{time / 60:5.0f} min, czyste niebo",
                flush=True)
            np.save(
                Path(folder) / f"{name}-{shot:02d}.npy",
                (liquid * 1e6).clamp(max=65000).cpu().numpy()
                .astype(np.uint16))


# --- plik dla gry

HIGH = 96           # warstw w pliku
SPECK = 0.02e9      # m3, mniejsze strzępy znikają
REACH = 300.0       # m, najdalsza zapisana odległość od brzegu chmury
EDGE = 1e-5 * 1e6   # mg/kg, od tylu wody zaczyna się chmura


def cut(kind, liquid):
    """Zostawia warstwę od podstawy chmur w górę."""
    covered = (liquid > EDGE).mean((1, 2))
    # Podstawa jest tam, gdzie chmur jest już co najmniej połowa tego, co
    # w najbardziej zachmurzonej warstwie; niżej wiszą tylko strzępy.
    base = int(np.argmax(covered > 0.5 * covered.max()))
    print(f"podstawa {base * kind['cell']:.0f} m, szczyt "
          f"{np.nonzero(covered)[0].max() * kind['cell']:.0f} m")
    piece = liquid[base:base + HIGH]
    return np.pad(piece, ((0, HIGH - len(piece)), (0, 0), (0, 0)))


def distance(liquid, cell):
    """Odległość od brzegu chmury, m; dodatnia w środku."""
    from scipy.ndimage import distance_transform_edt, zoom, gaussian_filter
    edge = int(REACH / cell) + 2
    wide = np.pad(liquid, ((edge, edge), (0, 0), (0, 0)))
    # Pod podstawą chmura ciągnie się dalej; płasko ucina ją dopiero gra.
    wide[:edge] = liquid[0]
    wide = np.pad(wide, ((0, 0), (edge, edge), (edge, edge)), mode="wrap")
    wide = gaussian_filter(np.sqrt(wide.astype(np.float32)), 0.6)
    fine = zoom(wide, 2, order=1, grid_mode=True, mode="nearest")
    solid = fine > np.sqrt(EDGE)
    del fine
    away = distance_transform_edt(solid).astype(np.float32)
    away -= distance_transform_edt(~solid).astype(np.float32)
    away = away.reshape(
        *(v for n in wide.shape for v in (n, 2))).mean((1, 3, 5)) * cell / 2
    return without_specks(away[edge:-edge, edge:-edge, edge:-edge], cell)


def without_specks(away, cell):
    """Usuwa oderwane strzępy. Gra przesuwa brzeg chmur, żeby zakryły więcej
    nieba, i z każdego strzępa wyrastała osobna gładka kula."""
    from scipy.ndimage import distance_transform_edt, label
    edge = int(REACH / cell) + 2
    beside = ((0, 0), (edge, edge), (edge, edge))
    wide = np.pad(away, beside, mode="wrap")
    inside = wide > 0
    parts, _ = label(inside)
    kept = (np.bincount(parts.ravel()) * cell ** 3 >= SPECK)[parts] & inside
    # Najbliższa chmura jest strzępem: licz odległość od następnej.
    nearest = distance_transform_edt(
        ~inside, return_distances=False, return_indices=True)
    lost = ~kept[tuple(nearest)]
    further = 0.5 - distance_transform_edt(~kept).astype(np.float32)
    wide = np.where(lost, further * cell, wide)
    return wide[:, edge:-edge, edge:-edge]


def sky_light(away, cell):
    """Jaka część światła nieba dochodzi do każdego miejsca, 0..1."""
    water = torch.tensor(
        np.clip(away / 60, 0, 1), dtype=torch.float32, device=CARD)
    layers = water.shape[0]
    total = torch.zeros_like(water)
    weights = 0.0
    z, y, x = torch.meshgrid(
        torch.arange(layers, device=CARD).float(),
        torch.arange(SIDE, device=CARD).float(),
        torch.arange(SIDE, device=CARD).float(), indexing="ij")
    for i in range(40):
        high = np.sqrt((i + 0.5) / 40)
        turn = i * 2.39996
        flat = np.sqrt(1 - high * high)
        way = (flat * np.cos(turn), flat * np.sin(turn), high)
        depth = torch.zeros_like(water)
        at, step = 0.5, 1.0
        while at < 60:
            seen = F.grid_sample(water[None, None], torch.stack((
                (2 * ((x + way[0] * at) % SIDE) + 1) / SIDE - 1,
                (2 * ((y + way[1] * at) % SIDE) + 1) / SIDE - 1,
                (2 * (z + way[2] * at) + 1) / layers - 1), -1)[None],
                padding_mode="zeros", align_corners=False)[0, 0]
            depth += seen * step * cell
            at += step
            step *= 1.35
        # Światło błądzi w chmurze, więc gaśnie wolniej niż wykładniczo.
        total += 0.6 * torch.exp(-depth / 70) + 0.4 * torch.exp(-depth / 400)
        weights += 1
    return (total / weights).cpu().numpy()


def write(small, large, path):
    """Małe chmury w kanałach r i g, duże w b i a: odległość i niebo."""
    import struct
    import zlib
    channels = []
    for name, file in (("male", small), ("duze", large)):
        kind = KINDS[name]
        away = distance(cut(kind, np.load(file)), kind["cell"])
        for lift in (-120, -60, 0, 60, 120, 180, 240):
            print(f"{name}: brzeg o {lift:+} m, zakryte "
                  f"{(away.max(0) > -lift).mean():.0%}")
        channels += [
            np.clip(0.5 + away / (2 * REACH), 0, 1),
            np.clip(sky_light(away, kind["cell"]), 0, 1)]
    texels = (np.stack(channels, -1) * 255 + 0.5).astype(np.uint8)
    # Kanały osobno i różnice między sąsiadami pakują się dużo ciaśniej.
    planes = texels.transpose(3, 0, 1, 2)
    planes = np.diff(planes, axis=3, prepend=np.uint8(0))
    packed = zlib.compress(planes.tobytes(), 9)
    Path(path).write_bytes(
        b"FCLD" + struct.pack("<BHH", 1, SIDE, HIGH) + packed)
    print(f"{path}: {len(packed) / 1e6:.1f} MB")


if __name__ == "__main__":
    what = sys.argv[1]
    if what == "zapisz":
        with torch.no_grad():
            write(*sys.argv[2:5])
        sys.exit()
    grow(what, sys.argv[2], float(sys.argv[3]) if len(sys.argv) > 3 else 3)
