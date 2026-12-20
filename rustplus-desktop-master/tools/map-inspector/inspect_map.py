#!/usr/bin/env python3
"""Inspect Rust .map v9/v10 files; this is not the desktop's 3D MapParser.

Requires Python 3 and the `lz4` package. Files are read only. The chunk format is
LZ4Net's block stream; the world-data field layout is documented in the MIT-licensed
RustMapViewer project: https://github.com/DezLife/RustMapViewer
"""
import argparse
import json
import math
import struct
import sys

MAX_WORLD_BYTES = 512 * 1024 * 1024
MAX_CHUNK_BYTES = 16 * 1024 * 1024


def read_varint(data, pos):
    value = 0
    for shift in range(0, 70, 7):
        if pos >= len(data):
            raise ValueError("truncated varint")
        b = data[pos]
        pos += 1
        if shift == 63 and b > 1:
            raise ValueError("varint overflow")
        value |= (b & 127) << shift
        if b < 128:
            return value, pos
    raise ValueError("varint too long")


def fields(data):
    pos = 0
    while pos < len(data):
        tag, pos = read_varint(data, pos)
        number, wire = tag >> 3, tag & 7
        if number == 0:
            raise ValueError("invalid protobuf field")
        if wire == 0:
            value, pos = read_varint(data, pos)
        elif wire == 2:
            length, pos = read_varint(data, pos)
            if length > len(data) - pos:
                raise ValueError("truncated field")
            value = data[pos:pos + length]
            pos += length
        elif wire in (1, 5):
            length = 8 if wire == 1 else 4
            if length > len(data) - pos:
                raise ValueError("truncated fixed-size field")
            value = data[pos:pos + length]
            pos += length
        else:
            raise ValueError(f"unsupported protobuf wire type {wire}")
        yield number, wire, value


def decompress_world(data, pos):
    try:
        import lz4.block
    except ImportError as ex:
        raise ValueError("install the Python package lz4: python -m pip install lz4") from ex
    world = bytearray()
    while pos < len(data):
        flags, pos = read_varint(data, pos)
        raw_size, pos = read_varint(data, pos)
        if flags & ~3:
            raise ValueError("unsupported LZ4 stream flags")
        if raw_size > MAX_CHUNK_BYTES or raw_size > MAX_WORLD_BYTES - len(world):
            raise ValueError("map exceeds decompression safety limits")
        compressed = flags & 1
        size = raw_size
        if compressed:
            size, pos = read_varint(data, pos)
        if size > raw_size or size > len(data) - pos:
            raise ValueError("invalid or truncated LZ4 chunk")
        chunk = data[pos:pos + size]
        pos += size
        try:
            decoded = lz4.block.decompress(chunk, uncompressed_size=raw_size) if compressed else chunk
        except lz4.block.LZ4BlockError as ex:
            raise ValueError("invalid LZ4 chunk") from ex
        if len(decoded) != raw_size:
            raise ValueError("unexpected decompressed chunk size")
        world.extend(decoded)
    return world


def inspect(path):
    with open(path, "rb") as file:
        data = file.read(MAX_WORLD_BYTES + 1)
    if len(data) > MAX_WORLD_BYTES:
        raise ValueError("map file is too large")
    if len(data) < 4:
        raise ValueError("truncated map header")
    version = struct.unpack_from("<I", data)[0]
    if version not in (9, 10):
        raise ValueError(f"unsupported map version {version}")
    offset = 12 if version == 10 else 4
    if len(data) < offset:
        raise ValueError("truncated map header")
    data = decompress_world(data, offset)
    result = {"version": version, "world_size": None, "layers": {}, "prefabs": 0, "paths": 0}
    for number, wire, value in fields(memoryview(data)):
        if number == 1 and wire == 0:
            result["world_size"] = value
        elif number == 2 and wire == 2:
            name, length = None, None
            for field, field_wire, field_value in fields(value):
                if field == 1 and field_wire == 2:
                    name = bytes(field_value).decode("utf-8")
                elif field == 2 and field_wire == 2:
                    length = len(field_value)
            if name is not None and length is not None:
                layer = {"bytes": length}
                resolution = math.isqrt(length // 2)
                if name.lower() in ("terrain", "height", "water") and resolution * resolution * 2 == length:
                    layer["resolution"] = resolution
                result["layers"][name] = layer
        elif number == 3 and wire == 2:
            result["prefabs"] += 1
        elif number == 4 and wire == 2:
            result["paths"] += 1
    if not result["world_size"] or not result["layers"]:
        raise ValueError("world size or map layers missing")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("map", help="path to a Rust .map file")
    args = parser.parse_args()
    try:
        print(json.dumps(inspect(args.map), indent=2, ensure_ascii=False))
    except (OSError, ValueError, UnicodeError) as ex:
        print(f"Map inspection failed: {ex}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
