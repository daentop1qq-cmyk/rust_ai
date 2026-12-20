using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace RustPlusDesk.Services.LocalMap3D;

/// <summary>
/// Experimental filter evaluator, not a catalog of game rules and not a live spawn detector.
/// Each output cell is binary eligibility under caller-supplied rules, not probability or density.
/// Samples at cell centres; game interpolation and server-specific rules may differ.
/// Topology bit definitions and splat ordering: Facepunch Rust.World SDK (MIT).
/// </summary>
internal static class ExperimentalSpawnFilter
{
    internal const int GridSize = 512;
    private const int SplatChannels = 8;

    // Zero for Any, Biomes, or Splats means no restriction for that dimension.
    internal readonly record struct Rule(uint All, uint Any, uint Not, uint Biomes, uint Splats);

    internal static byte[] Build(LocalTerrainParser.SpawnLayers layers, IReadOnlyList<Rule> rules)
    {
        if (layers.WorldSize <= 0 || rules.Count == 0 || rules.Count > 64) throw new InvalidDataException("World size and 1 to 64 rules are required.");
        int topoRes = Resolution(layers.Topology.Length, 4);
        int biomeRes = 0, biomeChannels = 0;
        foreach (int channels in new[] { 5, 4, 8 })
        {
            int candidate = ResolutionOrZero(layers.Biome.Length, channels);
            if (candidate > 0) { biomeRes = candidate; biomeChannels = channels; break; }
        }
        if (biomeRes == 0) throw new InvalidDataException("Invalid biome layer layout.");
        byte[] splat = layers.Splat ?? throw new InvalidDataException("Map has no splat layer.");
        int splatRes = Resolution(splat.Length, SplatChannels);
        uint biomeMask = (1u << biomeChannels) - 1;
        foreach (Rule rule in rules)
        {
            if ((rule.Biomes & ~biomeMask) != 0 || (rule.Splats & ~255u) != 0)
                throw new InvalidDataException("Rule references an unavailable biome or splat channel.");
        }

        int biomePlane = checked(biomeRes * biomeRes), splatPlane = checked(splatRes * splatRes);
        var result = new byte[GridSize * GridSize];
        for (int row = 0; row < GridSize; row++)
        for (int x = 0; x < GridSize; x++)
        {
            int z = GridSize - 1 - row; // output image north-up; world arrays start south
            int topoIndex = Coordinate(z, topoRes) * topoRes + Coordinate(x, topoRes);
            uint topo = BinaryPrimitives.ReadUInt32LittleEndian(layers.Topology.AsSpan(topoIndex * 4, 4));
            int biomeIndex = Coordinate(z, biomeRes) * biomeRes + Coordinate(x, biomeRes);
            int dominant = -1, greatest = 0;
            for (int c = 0; c < biomeChannels; c++)
            {
                int weight = layers.Biome[c * biomePlane + biomeIndex];
                if (weight > greatest) { dominant = c; greatest = weight; }
            }
            int splatIndex = Coordinate(z, splatRes) * splatRes + Coordinate(x, splatRes);
            int total = 0;
            for (int c = 0; c < SplatChannels; c++) total += splat[c * splatPlane + splatIndex];
            foreach (Rule rule in rules)
            {
                if ((topo & rule.All) != rule.All || (rule.Any != 0 && (topo & rule.Any) == 0) || (topo & rule.Not) != 0) continue;
                if (rule.Biomes != 0 && (dominant < 0 || (rule.Biomes & (1u << dominant)) == 0)) continue;
                if (rule.Splats != 0)
                {
                    int accepted = 0;
                    for (int c = 0; c < SplatChannels; c++)
                        if ((rule.Splats & (1u << c)) != 0) accepted += splat[c * splatPlane + splatIndex];
                    if (total == 0 || accepted * 2 <= total) continue;
                }
                result[row * GridSize + x] = 255;
                break;
            }
        }
        return result;
    }

    private static int Coordinate(int cell, int resolution) => (int)((long)(cell * 2 + 1) * resolution / (2 * GridSize));

    private static int Resolution(int length, int channels)
    {
        int n = ResolutionOrZero(length, channels);
        return n > 0 ? n : throw new InvalidDataException("Invalid terrain filter layer layout.");
    }

    private static int ResolutionOrZero(int length, int channels)
    {
        if (length <= 0 || length % channels != 0) return 0;
        int n = (int)Math.Sqrt(length / channels);
        return n >= 2 && (long)n * n * channels == length ? n : 0;
    }
}
