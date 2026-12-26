"""Robi z fontu Inter mały plik dla interfejsu gry.

    python -I narzedzia/pismo.py InterVariable.ttf shaders/inter.ttf

Zostaje jedna grubość i europejska łacina. Cyfry dostają równą szerokość,
bo inaczej liczby w locie skakałyby na boki przy każdej zmianie.
"""
import sys

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

LETTERS = [*range(0x20, 0x7F), *range(0xA0, 0x180), *map(ord, "–—…•−≈→")]


def tabular_digits(font):
    """Podmiana cyfr na te o równej szerokości, z funkcji tnum fontu."""
    table = font["GSUB"].table
    lookups = {
        number
        for record in table.FeatureList.FeatureRecord
        if record.FeatureTag == "tnum"
        for number in record.Feature.LookupListIndex}
    swaps = {}
    for number in lookups:
        for part in table.LookupList.Lookup[number].SubTable:
            swaps.update(getattr(part, "ExtSubTable", part).mapping)
    return swaps


def main(source, target):
    font = TTFont(source)
    axes = {axis.axisTag: axis.defaultValue for axis in font["fvar"].axes}
    font = instancer.instantiateVariableFont(font, axes | {"wght": 440})
    swaps = tabular_digits(font)
    for table in font["cmap"].tables:
        for digit in map(ord, "0123456789"):
            if digit in table.cmap:
                table.cmap[digit] = swaps.get(
                    table.cmap[digit], table.cmap[digit])
    options = subset.Options(layout_features=[], hinting=False)
    cutter = subset.Subsetter(options)
    cutter.populate(unicodes=LETTERS)
    cutter.subset(font)
    font.save(target)


main(*sys.argv[1:])
