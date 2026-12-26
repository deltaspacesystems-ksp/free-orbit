"""Kompresja BC1: blok 4 x 4 to dwa kolory i 16 numerów z czwórki barw.

Kartę graficzną interesuje tylko rozmiar bloku, zawsze 8 bajtów. Plik jest
mniejszy, gdy bloki się powtarzają, i o to dba thinned().
"""
import os
from concurrent.futures import ThreadPoolExecutor

import numpy as np

SHARES = np.array([1, 0, 2 / 3, 1 / 3], np.float32)  # udział 1. koloru
SHIFTS = np.arange(16, dtype=np.uint32) * 2
ROWS_AT_ONCE = 128
# Tyle rdzeni zajmują wszystkie narzędzia map.
THREADS = int(os.environ.get("RDZENIE", 2))
LOOK_BACK = 16              # bloków w lewo, z których wolno brać wzór
OWN_BITS, REUSED_BITS = 34, 14      # tyle zajmuje wzór po spakowaniu


def expand(quantized):
    """Kolor 5-6-5 bitów w skali 0..255."""
    scale = np.array([255 / 31, 255 / 63, 255 / 31], np.float32)
    return quantized * scale


def quantize(color):
    scale = np.array([31 / 255, 63 / 255, 31 / 255], np.float32)
    limit = np.array([31, 63, 31], np.float32)
    return np.clip(np.rint(color * scale), 0, limit)


def best_pairs(levels):
    """Dla każdej wartości 0..255 para, której mieszanka 2:1 jest najbliżej.
    Dzięki niej jednolity ocean nie dostaje plam."""
    values = np.arange(levels) * 255 / (levels - 1)
    first, second = np.meshgrid(values, values, indexing="ij")
    mixed = (2 * first + second) / 3
    # Bliskie sobie pary są lepsze: karty różnie zaokrąglają mieszanki.
    penalty = np.abs(first - second) * 0.03
    pairs = [
        np.unravel_index(
            np.argmin(np.abs(mixed - value) + penalty), mixed.shape)
        for value in range(256)]
    return np.array(pairs, np.float32)


PAIRS = [best_pairs(32), best_pairs(64), best_pairs(32)]


def choose(blocks, first, second):
    """Najlepsze numery barw i błąd dla podanych kolorów końcowych."""
    a, b = expand(first)[:, None], expand(second)[:, None]
    palette = np.concatenate(
        [a, b, (2 * a + b) / 3, (a + 2 * b) / 3], axis=1)
    errors = ((blocks[:, :, None] - palette[:, None]) ** 2).sum(-1)
    picked = errors.argmin(-1)
    error = np.take_along_axis(errors, picked[..., None], -1).sum((1, 2))
    return picked, error


def spread_ends(blocks):
    """Kolory końcowe na osi największej zmienności bloku."""
    center = blocks.mean(1, keepdims=True)
    off = blocks - center
    spread = np.einsum("nip,niq->npq", off, off)
    axis = np.full((len(blocks), 3), 0.577, np.float32)
    for _ in range(6):
        axis = np.einsum("npq,nq->np", spread, axis)
        axis /= np.linalg.norm(axis, axis=1, keepdims=True) + 1e-9
    along = np.einsum("nip,np->ni", off, axis)
    low, high = along.min(1), along.max(1)
    inset = (high - low) / 16
    center = center[:, 0]
    return (
        quantize(center + axis * (high - inset)[:, None]),
        quantize(center + axis * (low + inset)[:, None]))


def refined_ends(blocks, picked):
    """Najmniejsze kwadraty: najlepsze końce dla wybranych już numerów."""
    share = SHARES[picked]
    rest = 1 - share
    aa, bb = (share ** 2).sum(1), (rest ** 2).sum(1)
    ab = (share * rest).sum(1)
    ax = np.einsum("ni,nip->np", share, blocks)
    bx = np.einsum("ni,nip->np", rest, blocks)
    determinant = aa * bb - ab * ab
    usable = np.where(np.abs(determinant) > 1e-4, determinant, np.inf)
    first = (ax * bb[:, None] - bx * ab[:, None]) / usable[:, None]
    second = (bx * aa[:, None] - ax * ab[:, None]) / usable[:, None]
    return quantize(first), quantize(second)


def flat_ends(blocks):
    mean = np.clip(np.rint(blocks.mean(1)), 0, 255).astype(int)
    pairs = np.stack([PAIRS[c][mean[:, c]] for c in range(3)], axis=1)
    return pairs[..., 0], pairs[..., 1]


def packed(color):
    red, green, blue = color.astype(np.uint32).T
    return red << 11 | green << 5 | blue


def bc1(image):
    """Ściana RGB 0..255 jako bajty BC1."""
    strips = [
        image[top:top + ROWS_AT_ONCE]
        for top in range(0, len(image), ROWS_AT_ONCE)]
    with ThreadPoolExecutor(THREADS) as pool:
        return b"".join(pool.map(strip_bc1, strips))


def strip_bc1(image):
    side = image.shape[1] // 4
    blocks = image.reshape(-1, 4, side, 4, 3).transpose(0, 2, 1, 3, 4)
    blocks = blocks.reshape(-1, 16, 3).astype(np.float32)
    first, second = spread_ends(blocks)
    picked, error = choose(blocks, first, second)
    for ends in (refined_ends(blocks, picked), flat_ends(blocks)):
        numbers, tried = choose(blocks, *ends)
        better = tried < error
        first[better], second[better] = ends[0][better], ends[1][better]
        picked[better], error[better] = numbers[better], tried[better]

    a, b = packed(first), packed(second)
    # Kolejność końców wybiera tryb czterech barw.
    swapped = a < b
    a[swapped], b[swapped] = b[swapped], a[swapped].copy()
    picked[swapped] ^= 1
    picked[a == b] = 0
    return joined(a, b, picked)


def joined(first, second, picked):
    bits = (picked.astype(np.uint32) << SHIFTS).sum(-1, dtype=np.uint32)
    return np.stack([first | second << 16, bits], -1).astype("<u4").tobytes()


def unpacked(ends):
    """Kolor 5-6-5 bitów z liczby."""
    return np.stack(
        [ends >> 11 & 31, ends >> 5 & 63, ends & 31], -1).astype(np.float32)


def mixed(first, second, picked):
    share = SHARES[picked][..., None]
    return expand(first)[..., None, :] * share \
        + expand(second)[..., None, :] * (1 - share)


def thinned(data, side, bit_cost):
    """Te same bloki z częściej powtarzanymi wzorami.

    Blok bierze wzór jednego z poprzednich w wierszu i dobiera do niego
    własne kolory, jeśli zysk na rozmiarze jest wart błędu. bit_cost to
    dopuszczalny błąd (suma kwadratów w skali 0..255) za zaoszczędzony bit.
    """
    words = np.frombuffer(data, "<u4").reshape(side, side, 2)
    first = unpacked(words[..., 0] & 65535)
    second = unpacked(words[..., 0] >> 16)
    picked = (words[..., 1, None] >> SHIFTS & 3).astype(np.uint8)
    rows = np.arange(side)
    for column in range(1, side):
        target = mixed(
            first[:, column], second[:, column], picked[:, column])
        start = max(0, column - LOOK_BACK)
        tried = picked[:, start:column].reshape(-1, 16)
        count = column - start
        wanted = np.repeat(target, count, 0)
        a, b = refined_ends(wanted, tried)
        cost = ((wanted - mixed(a, b, tried)) ** 2).sum((1, 2))
        # Odwrotna kolejność końców wybrałaby inny tryb kodowania.
        cost[packed(a) <= packed(b)] = np.inf
        best = cost.reshape(side, count).argmin(1) + rows * count
        better = cost[best] < bit_cost * (OWN_BITS - REUSED_BITS)
        chosen = best[better]
        picked[better, column] = tried[chosen]
        first[better, column] = a[chosen]
        second[better, column] = b[chosen]
    return joined(
        packed(first.reshape(-1, 3)), packed(second.reshape(-1, 3)),
        picked.reshape(-1, 16))
