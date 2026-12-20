#!/usr/bin/env python3
"""Evaluate explicitly supplied experimental filter rules on Rust .map layers.

Output is a binary *eligibility mask*, not observed spawns, probabilities or density.
No Rust resource rules are included. Requires lz4, like inspect_map.py.
"""
import argparse
import json
import math
import os
import struct
import sys

import inspect_map


class FilterError(ValueError):
    pass


def _resolution(data, channels):
    if not data or len(data) % channels:
        raise FilterError('invalid layer length')
    side = math.isqrt(len(data) // channels)
    if side < 2 or side * side * channels != len(data):
        raise FilterError('invalid layer dimensions')
    return side


def load_layers(path):
    with open(path, 'rb') as file:
        data = file.read(inspect_map.MAX_WORLD_BYTES + 1)
    if len(data) > inspect_map.MAX_WORLD_BYTES:
        raise FilterError('map file too large')
    if len(data) < 4:
        raise FilterError('truncated map header')
    version = struct.unpack_from('<I', data)[0]
    if version not in (9, 10):
        raise FilterError('unsupported map version')
    offset = 12 if version == 10 else 4
    if len(data) < offset:
        raise FilterError('truncated map header')
    world = inspect_map.decompress_world(data, offset)
    layers, size = {}, 0
    for number, wire, value in inspect_map.fields(memoryview(world)):
        if (number, wire) == (1, 0):
            size = value
        elif (number, wire) == (2, 2):
            name, payload = None, None
            for key, kind, part in inspect_map.fields(value):
                if (key, kind) == (1, 2):
                    name = bytes(part).decode('utf-8')
                elif (key, kind) == (2, 2):
                    payload = part
            if name in ('topology', 'biome', 'splat') and payload is not None:
                layers[name] = payload
    if not size or any(key not in layers for key in ('topology', 'biome', 'splat')):
        raise FilterError('map must contain size, topology, biome and splat')
    return size, layers


def rasterize(layers, rules, grid_size=512):
    """Rule masks: all, any, not, biomes and splats; alternatives are ORed.

    Unrestricted any/biomes/splats use 0. Topology is little-endian uint32;
    biomes and splats are planar byte weights. Output row zero is north.
    """
    if not isinstance(grid_size, int) or not 1 <= grid_size <= 2048:
        raise FilterError('invalid grid size')
    if not isinstance(rules, list) or not 1 <= len(rules) <= 64:
        raise FilterError('expected 1 to 64 rules')
    topo, biome, splat = (layers.get(name) for name in ('topology', 'biome', 'splat'))
    tr = _resolution(topo, 4)
    sr = _resolution(splat, 8)
    br, bc = 0, 0
    for count in (5, 4, 8):
        try:
            br, bc = _resolution(biome, count), count
            break
        except FilterError:
            continue
    if not bc:
        raise FilterError('invalid biome layout')
    parsed = []
    keys = ('all', 'any', 'not', 'biomes', 'splats')
    for rule in rules:
        if not isinstance(rule, dict) or set(rule) - set(keys):
            raise FilterError('invalid rule keys')
        values = []
        for key in keys:
            value = rule.get(key, 0)
            if type(value) is not int or value < 0 or value > 0xffffffff:
                raise FilterError('rule masks must be unsigned 32-bit integers')
            values.append(value)
        if values[3] & ~((1 << bc) - 1) or values[4] & ~255:
            raise FilterError('rule references an unavailable channel')
        parsed.append(tuple(values))

    bp, sp = br * br, sr * sr
    result = bytearray(grid_size * grid_size)
    for row in range(grid_size):
        z = grid_size - 1 - row
        tz, bz, sz = ((2 * z + 1) * r // (2 * grid_size) for r in (tr, br, sr))
        for x in range(grid_size):
            tx, bx, sx = ((2 * x + 1) * r // (2 * grid_size) for r in (tr, br, sr))
            topology = struct.unpack_from('<I', topo, (tz * tr + tx) * 4)[0]
            bi, si = bz * br + bx, sz * sr + sx
            weights = [biome[c * bp + bi] for c in range(bc)]
            best = weights.index(max(weights)) if max(weights) else -1
            values = [splat[c * sp + si] for c in range(8)]
            total = sum(values)
            for all_, any_, not_, biomes, splats in parsed:
                if topology & all_ != all_ or (any_ and not topology & any_) or topology & not_:
                    continue
                if biomes and (best < 0 or not biomes & (1 << best)):
                    continue
                accepted = sum(values[c] for c in range(8) if splats & (1 << c))
                if splats and (not total or accepted * 2 <= total):
                    continue
                result[row * grid_size + x] = 255
                break
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('map', help='Rust .map file')
    parser.add_argument('rules', help='JSON array of explicitly supplied rule masks')
    parser.add_argument('output', help='output PGM image (overwritten if it already exists)')
    args = parser.parse_args()
    try:
        output = os.path.realpath(args.output)
        if output in (os.path.realpath(args.map), os.path.realpath(args.rules)):
            raise FilterError('output must not overwrite an input')
        if os.path.getsize(args.rules) > 1024 * 1024:
            raise FilterError('rules file too large')
        with open(args.rules, encoding='utf-8') as file:
            rules = json.load(file)
        size, layers = load_layers(args.map)
        result = rasterize(layers, rules)
        with open(args.output, 'wb') as file:
            file.write(b'P5\n512 512\n255\n')
            file.write(result)
        print(json.dumps({'world_size': size, 'grid': 512, 'eligible_cells': result.count(255),
                          'meaning': 'experimental rule eligibility, not observed spawns or density'}))
    except (OSError, ValueError, UnicodeError, struct.error) as exc:
        print(f'Filter evaluation failed: {exc}', file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    sys.exit(main())
