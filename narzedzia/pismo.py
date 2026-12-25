"""Zamienia font TrueType na kontury liter dla interfejsu gry.

Karta rysuje litery wprost z konturów, więc są ostre w każdym rozmiarze.
Jednostką jest wysokość wielkiej litery; y rośnie w dół, a linia pisma to 1.

    python -I narzedzia/pismo.py JetBrainsMono-Regular.ttf \
        shaders/jetbrains-mono.glyphs

Układ pliku, little-endian: liczba znaków (int32), potem na każdy znak kod
(int32), szerokość (float32) i liczba odcinków (int32), a na końcu wszystkie
odcinki po kolei (4 x float32: początek i koniec).
"""
import math
import struct
import sys

from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.ttLib import TTFont

# Łacina z polskimi i resztą europejskich liter oraz znaki z interfejsu.
CHARACTERS = [*range(0x21, 0x7F), *range(0xA1, 0x180), *map(ord, "–—…•−≈→")]
TOLERANCE = 0.0025      # w wysokościach wielkiej litery


def flattened(start, control, end):
    """Punkty łamanej zamiast łuku, bez początku."""
    bend = math.dist(
        (start[0] + end[0], start[1] + end[1]),
        (2 * control[0], 2 * control[1]))
    steps = max(1, math.ceil(math.sqrt(bend / (4 * TOLERANCE))))
    for step in range(1, steps + 1):
        t = step / steps
        a, b, c = (1 - t) ** 2, 2 * t * (1 - t), t * t
        yield tuple(
            a * start[i] + b * control[i] + c * end[i] for i in (0, 1))


def outline(glyphs, name, place):
    """Odcinki konturu znaku; place przelicza punkt fontu na jednostki."""
    pen = DecomposingRecordingPen(glyphs)
    glyphs[name].draw(pen)
    lines, first, here = [], None, None

    def go(*points):
        nonlocal here
        for point in points:
            if point != here:
                lines.append((*here, *point))
            here = point

    for command, points in pen.value:
        points = [point and place(point) for point in points]
        if command == "moveTo":
            first = here = points[0]
        elif command == "lineTo":
            go(points[0])
        elif command == "qCurveTo":
            if points[-1] is None:
                raise ValueError(f"{name}: kontur bez punktu na krzywej")
            controls, end = points[:-1], points[-1]
            for i, control in enumerate(controls):
                last = i == len(controls) - 1
                to = end if last else tuple(
                    (control[k] + controls[i + 1][k]) / 2 for k in (0, 1))
                go(*flattened(here, control, to))
        elif command == "closePath":
            go(first)
        else:
            raise ValueError(f"{name}: nieznane polecenie {command}")
    return lines


def main(source, target):
    font = TTFont(source)
    unit = font["OS/2"].sCapHeight
    names, widths = font.getBestCmap(), font["hmtx"]
    glyphs = font.getGlyphSet()
    # Cyfry tej samej szerokości, żeby zmieniające się liczby nie skakały.
    digits = max(widths[names[ord(digit)]][0] for digit in "0123456789")

    table, lines = [], []
    for code in CHARACTERS:
        if code not in names:
            continue
        name = names[code]
        width = widths[name][0]
        advance = digits if 0x30 <= code <= 0x39 else width
        shift = (advance - width) / 2
        found = outline(
            glyphs, name,
            lambda p: ((p[0] + shift) / unit, 1 - p[1] / unit))
        table.append(struct.pack("<ifi", code, advance / unit, len(found)))
        lines += found
    with open(target, "wb") as file:
        file.write(struct.pack("<i", len(table)))
        file.writelines(table)
        file.writelines(struct.pack("<4f", *line) for line in lines)
    space = widths[names[0x20]][0] / unit
    print(f"{len(table)} znaków, {len(lines)} odcinków, spacja {space:.3f}")


if __name__ == "__main__":
    main(*sys.argv[1:])
