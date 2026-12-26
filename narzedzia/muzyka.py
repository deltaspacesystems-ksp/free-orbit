"""Pakuje utwór do formatu gry (.music). Potrzebuje ffmpeg.

  muzyka.py utwor.mp3 wynik.music "Tytuł" "Autor" "Licencja"

Dźwięk jest pocięty na zachodzące okna i zamieniony na częstotliwości (MDCT).
W każdym paśmie liczby są zaokrąglane tak grubo, żeby błąd chował się pod
dźwiękiem, a resztę robi Brotli. Gra czyta to klasą Track.

Układ, little-endian:
  FMUS, wersja u8, częstotliwość próbek u32, liczba okien u32, okien
  w kawałku u16, potem trzy napisy (długość u16 i UTF-8) i kawałki.
  Kawałek: długość u32 i Brotli z: numery kroków u8 [kanał][okno][pasmo],
  a po nich liczby i8 [kanał][częstotliwość][okno]. Kanały to środek i bok.
"""
import struct
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor

import brotli
import numpy as np

VERSION, RATE = 1, 44100
HOP, FRAMES = 1024, 64          # jak w Track.cs
# Granice pasm w numerach częstotliwości, jak w Track.cs.
EDGES = [0, 4, 8, 12, 16, 20, 26, 32, 40, 50, 62, 78, 98, 124, 156, 196, 246,
         308, 386, 482, 600, 744, 880]
STEP_ZERO = 60                  # krok 1,0 ma ten numer; 4 numery to 2 razy


def spectrum(signal):
    """MDCT z oknem sinusowym: wiersz na okno."""
    count = -(-len(signal) // HOP) + 1
    padded = np.zeros((count + 1) * HOP)
    padded[HOP:HOP + len(signal)] = signal
    windows = np.lib.stride_tricks.sliding_window_view(
        padded, 2 * HOP)[::HOP]
    n, k = np.arange(2 * HOP), np.arange(HOP)
    shape = np.sin(np.pi / (2 * HOP) * (n + 0.5))
    turned = np.fft.fft(
        windows * shape * np.exp(-1j * np.pi * n / (2 * HOP)), axis=1)
    first = 0.5 + HOP / 2
    return np.real(
        turned[:, :HOP] * np.exp(-1j * np.pi * first * (k + 0.5) / HOP)) \
        * np.sqrt(2 / HOP)


def quantized(lines, side):
    """Numery kroków i zaokrąglone liczby."""
    steps = np.zeros((len(lines), len(EDGES) - 1), np.uint8)
    numbers = np.zeros((len(lines), HOP), np.int8)
    for band, (low, high) in enumerate(zip(EDGES, EDGES[1:])):
        part = lines[:, low:high]
        loud = np.sqrt((part ** 2).mean(1))
        # Niskie tony ucho słyszy dokładniej, a bardzo ciche wcale.
        margin = np.interp(band, [0, 8, 21], [28, 22, 13]) - 3 * side
        quiet = 1.2 if high < 300 else np.interp(high, [300, 880], [1.2, 5])
        step = np.maximum(
            loud * 10 ** (-margin / 20) * np.sqrt(12), quiet)
        step = np.maximum(step, np.abs(part).max(1) / 126)
        number = np.clip(np.ceil(4 * np.log2(step)) + STEP_ZERO, 0, 255)
        steps[:, band] = number
        real = 2 ** ((number - STEP_ZERO) / 4)
        ratio = part / real[:, None]
        # Zaokrąglenie lekko w stronę zera: mniej szumu i mniejszy plik.
        numbers[:, low:high] = np.sign(ratio) * np.floor(
            np.abs(ratio) + 0.42)
    return steps, numbers


def main(source, result, *names):
    raw = subprocess.run(
        ["ffmpeg", "-v", "error", "-i", source, "-f", "s16le", "-ac", "2",
         "-ar", str(RATE), "-"], capture_output=True, check=True).stdout
    sound = np.frombuffer(raw, "<i2").reshape(-1, 2).astype(np.float64)
    middle, side = sound.sum(1) / 2, (sound[:, 0] - sound[:, 1]) / 2
    channels = [quantized(spectrum(middle), 0), quantized(spectrum(side), 1)]
    count = len(channels[0][0])

    def chunk(first):
        rows = slice(first, first + FRAMES)
        return brotli.compress(
            b"".join(steps[rows].tobytes() for steps, _ in channels)
            + b"".join(
                numbers[rows, :EDGES[-1]].T.tobytes()
                for _, numbers in channels), quality=11, lgwin=22)

    with ThreadPoolExecutor() as pool:
        chunks = list(pool.map(chunk, range(0, count, FRAMES)))
    with open(result, "wb") as file:
        file.write(b"FMUS" + struct.pack(
            "<BIIH", VERSION, RATE, count, FRAMES))
        for name in names:
            text = name.encode("utf8")
            file.write(struct.pack("<H", len(text)) + text)
        for data in chunks:
            file.write(struct.pack("<I", len(data)) + data)
        size = file.tell()
    seconds = len(sound) / RATE
    print(f"{names[0]}: {seconds:.0f} s, {size / 1e6:.1f} MB, "
          f"{size * 8 / seconds / 1000:.0f} kb/s")


if __name__ == "__main__":
    main(*sys.argv[1:])
