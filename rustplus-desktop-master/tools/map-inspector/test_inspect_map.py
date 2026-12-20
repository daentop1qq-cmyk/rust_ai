import os
import struct
import tempfile
import unittest

import inspect_map


def varint(number):
    out = bytearray()
    while number >= 128:
        out.append((number & 127) | 128)
        number >>= 7
    return bytes(out + bytes([number]))


def field_bytes(number, value):
    return varint(number * 8 + 2) + varint(len(value)) + value


class MapInspectorTests(unittest.TestCase):
    def write_and_inspect(self, contents):
        with tempfile.NamedTemporaryFile(delete=False) as file:
            file.write(contents)
            name = file.name
        try:
            return inspect_map.inspect(name)
        finally:
            os.unlink(name)

    def test_minimal_world(self):
        layer = field_bytes(1, b"terrain") + field_bytes(2, bytes(18))
        world = b"\x08" + varint(4500) + field_bytes(2, layer) + field_bytes(3, b"")
        result = self.write_and_inspect(struct.pack("<Iq", 10, 0) + b"\x00" + varint(len(world)) + world)
        self.assertEqual(4500, result["world_size"])
        self.assertEqual(3, result["layers"]["terrain"]["resolution"])
        self.assertEqual(1, result["prefabs"])

    def test_rejects_unsupported_version(self):
        with self.assertRaisesRegex(ValueError, "unsupported map version"):
            self.write_and_inspect(struct.pack("<I", 11))

    def test_rejects_truncated_chunk(self):
        with self.assertRaisesRegex(ValueError, "invalid or truncated"):
            self.write_and_inspect(struct.pack("<I", 9) + b"\x00\x05\x01")

    def test_rejects_truncated_field(self):
        with self.assertRaisesRegex(ValueError, "truncated field"):
            list(inspect_map.fields(memoryview(b"\x12\x05x")))


if __name__ == "__main__":
    unittest.main()
