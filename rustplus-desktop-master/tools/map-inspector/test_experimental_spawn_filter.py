import struct
import unittest

from experimental_spawn_filter import FilterError, rasterize


def layers():
    topology = struct.pack('<4I', 2, 1, 3, 7)
    biome = bytearray(20)
    biome[4:8] = bytes([200] * 4)
    splat = bytearray(32)
    for i in range(4):
        splat[i] = 100
        splat[16 + i] = 100
        splat[20 + i] = 50
    return {'topology': topology, 'biome': biome, 'splat': splat}


class ExperimentalSpawnFilterTests(unittest.TestCase):
    def test_topology_biome_splat_north_up(self):
        rule = {'all': 1, 'any': 2, 'not': 4, 'biomes': 2, 'splats': 48}
        self.assertEqual(bytes([255, 0, 0, 0]), rasterize(layers(), [rule], 2))

    def test_strict_majority_and_biome(self):
        source = layers()
        rule = {'biomes': 2, 'splats': 16}
        self.assertEqual(bytes(4), rasterize(source, [rule], 2))
        source['splat'][18] = 200
        self.assertEqual(bytes([255, 0, 0, 0]), rasterize(source, [rule], 2))
        source['biome'][2] = 220
        self.assertEqual(bytes(4), rasterize(source, [rule], 2))

    def test_alternate_rules(self):
        rules = [{'all': 1, 'any': 2, 'not': 4, 'biomes': 2, 'splats': 16}, {'all': 2}]
        self.assertEqual(bytes([255, 255, 255, 0]), rasterize(layers(), rules, 2))

    def test_invalid_rules_and_layers(self):
        for rules in ([], [{'biomes': 128}], [{'splats': 256}], [{'any': True}], [{'typo': 1}]):
            with self.assertRaises(FilterError):
                rasterize(layers(), rules, 2)
        source = layers()
        source['splat'] = b'x'
        with self.assertRaises(FilterError):
            rasterize(source, [{}], 2)


if __name__ == '__main__':
    unittest.main()
