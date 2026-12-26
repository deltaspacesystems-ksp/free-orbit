"""Zapis map gry (.color, .height, .lights, .clouds), wersja 2.

Plik to nagłówek, spis kawałków i same kawałki, każdy spakowany osobno
Brotli. Gra czyta więc tylko te, których potrzebuje.

  nagłówek  KMAP, wersja u8, rodzaj u8, rozmiar u16, najniższa wartość f32,
            krok f32, najmniejsza i największa liczba u16, kawałków u32
  spis      dla każdego kawałka: długość u32, SHA-256
  obrazy    poziomy od najdokładniejszego, w każdym sześć ścian;
            w kawałku najpierw końce wszystkich bloków, potem ich wzory
  liczby    ściany pocięte na kafle TILE, potem to samo pomniejszone do
            BASE; w kaflu różnice między sąsiadami, najpierw młodsze bajty

Mapę z wersji 1 zamienia: kmap.py stara nowa
"""
import argparse
import hashlib
import struct
import zlib
from concurrent.futures import ProcessPoolExecutor

import brotli
import numpy as np

from bc1 import THREADS, thinned

VERSION = 2
COLOR, HEIGHT, LIGHTS, CLOUDS = 1, 2, 3, 4      # jak MapKind
FACES = 6
TILE, BASE = 512, 256               # jak w SurfaceMap.cs
BLOCK_FIELDS = {COLOR: (4, 4), CLOUDS: (2, 6, 4, 4)}    # bajty w bloku
BIT_COST = 60                       # patrz thinned()


def compress(data):
    return brotli.compress(data, quality=11, lgwin=24)


def image_chunk(kind, data):
    """Bloki jednej ściany; podobne części obok siebie lepiej się pakują."""
    fields = BLOCK_FIELDS[kind]
    side = int((len(data) // sum(fields)) ** 0.5)
    if kind == COLOR:
        data = thinned(data, side, BIT_COST)
    blocks = np.frombuffer(data, np.uint8).reshape(side * side, -1)
    edges = np.cumsum(fields)[:-1]
    return compress(b"".join(
        part.tobytes() for part in np.split(blocks, edges, axis=1)))


def number_chunk(tile):
    """Różnice względem lewo + góra - skos; na zboczach prawie same zera."""
    grid = tile.astype(np.int32)
    grid[:, 1:] -= grid[:, :-1].copy()
    grid[1:] -= grid[:-1].copy()
    small = grid.astype(np.int16)
    folded = ((small << 1) ^ (small >> 15)).astype("<u2")
    return compress(
        (folded & 255).astype(np.uint8).tobytes()
        + (folded >> 8).astype(np.uint8).tobytes())


def shrunk(face, size):
    """Średnie z kwadratów 2 x 2, tak samo jak AddLevels w SurfaceMap.cs."""
    face = face.astype(np.uint32)
    while len(face) > size:
        face = (face[::2, ::2] + face[1::2, ::2]
                + face[::2, 1::2] + face[1::2, 1::2] + 2) // 4
    return face.astype(np.uint16)


def tiles(face):
    side = min(TILE, len(face))
    for top in range(0, len(face), side):
        for left in range(0, len(face), side):
            yield face[top:top + side, left:left + side]


def number_tiles(faces, size):
    yield from (tile for face in faces for tile in tiles(face))
    if size > BASE:
        yield from (shrunk(face, BASE) for face in faces)


def write(path, kind, size, low, step, parts):
    """parts: kolejne ściany; bajty bloków albo tablice liczb 0..65535."""
    least = most = 0
    with ProcessPoolExecutor(THREADS) as pool:
        if kind in BLOCK_FIELDS:
            waiting = [pool.submit(image_chunk, kind, p) for p in parts]
        else:
            faces = [np.asarray(part).astype(np.uint16) for part in parts]
            if any(face.ndim != 2 for face in faces):
                raise ValueError(f"{path}: to obraz, a nie wysokości")
            least = min(int(face.min()) for face in faces)
            most = max(int(face.max()) for face in faces)
            waiting = [
                pool.submit(number_chunk, tile)
                for tile in number_tiles(faces, size)]
        chunks = [task.result() for task in waiting]
    with open(path, "wb") as file:
        file.write(struct.pack(
            "<4sBBHffHHI", b"KMAP", VERSION, kind, size, low, step,
            least, most, len(chunks)))
        for chunk in chunks:
            file.write(struct.pack("<I", len(chunk)))
            file.write(hashlib.sha256(chunk).digest())
        for chunk in chunks:
            file.write(chunk)
        print(f"{path}: {file.tell() / 1e6:.1f} MB")


def old_parts(kind, size, data):
    if kind in BLOCK_FIELDS:
        while size >= 4:
            bytes_needed = size * size // 16 * sum(BLOCK_FIELDS[kind])
            for _ in range(FACES):
                yield data.read(bytes_needed)
            size //= 2
        return
    for _ in range(FACES):
        low, high = np.frombuffer(
            data.read(size * size * 2), np.uint8).reshape(2, size, size)
        folded = low.astype(np.int32) | high.astype(np.int32) << 8
        change = (folded >> 1) ^ -(folded & 1)
        yield change.cumsum(1).cumsum(0) & 65535


class Unpacker:
    """Rozpakowuje zlib po kawałku."""

    def __init__(self, file):
        self.file, self.zlib, self.left = file, zlib.decompressobj(), b""

    def read(self, count):
        parts, missing = [], count
        while missing:
            if not self.left:
                self.left = self.zlib.decompress(
                    self.zlib.unconsumed_tail or self.file.read(1 << 20),
                    1 << 24)
                if not self.left and self.zlib.eof:
                    raise EOFError("mapa jest ucięta")
            parts.append(self.left[:missing])
            self.left = self.left[missing:]
            missing -= len(parts[-1])
        return b"".join(parts)


def repack(old, new):
    with open(old, "rb") as file:
        name, version, kind, size, low, step = struct.unpack(
            "<4sBBHff", file.read(16))
        if (name, version) != (b"KMAP", 1):
            raise ValueError(f"{old}: to nie jest mapa w wersji 1")
        write(new, kind, size, low, step,
              old_parts(kind, size, Unpacker(file)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(
        description=__doc__,
        formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("stara")
    parser.add_argument("nowa")
    options = parser.parse_args()
    repack(options.stara, options.nowa)
