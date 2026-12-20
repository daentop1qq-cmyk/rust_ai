using System;
using System.Buffers.Binary;
using System.IO;

namespace RustPlusDesk.Services.LocalMap3D;

/// <summary>
/// Experimental terrain eligibility mask, NOT actual spawns or density. This implements only
/// an old documented temperate/tundra ore filter and ignores dynamic server settings, object
/// collision, monument exclusion radius, and other ore populations (including jungle). Do not
/// display as a complete ore heatmap without an explicit warning and real-server validation.
/// Reference: https://www.rustedit.io/threads/preparing-your-map-for-auto-spawned-prefabs-trees-nodes-animals-etc.14/
/// Topology layout: https://github.com/Facepunch/Rust.World (MIT).
/// </summary>
internal static class ExperimentalOreCandidates
{
    internal const int GridSize = 512;
    // Decor, Cliffside, Clutter. The older documented filter accepts any one.
    private const uint Any = (1u << 9) | (1u << 22) | (1u << 24);
    // Cliff, Summit, Beachside, Beach, Ocean, Oceanside, Monument, Road, Roadside,
    // Swamp, River, Riverside, Lake, Lakeside, Runway, Building.
    private const uint Excluded = (1u << 1) | (1u << 2) | (1u << 3) | (1u << 4) | (1u << 7) | (1u << 8) |
        (1u << 10) | (1u << 11) | (1u << 12) | (1u << 13) | (1u << 14) | (1u << 15) |
        (1u << 16) | (1u << 17) | (1u << 20) | (1u << 21);

    internal static byte[] Build(LocalTerrainParser.SpawnLayers layers)
    {
        if (layers.WorldSize <= 0) throw new InvalidDataException("Invalid world size.");
        int topoResolution = SquareResolution(layers.Topology.Length, 4);
        int biomeResolution = 0, channels = 0;
        foreach (int candidate in new[] { 5, 4, 8 })
        {
            int side = SquareResolutionOrZero(layers.Biome.Length, candidate);
            if (side > 0) { biomeResolution = side; channels = candidate; break; }
        }
        if (channels == 0) throw new InvalidDataException("Invalid biome layer layout.");
        int biomePlane = checked(biomeResolution * biomeResolution);
        var output = new byte[GridSize * GridSize];
        for (int row = 0; row < GridSize; row++)
        for (int x = 0; x < GridSize; x++)
        {
            // Raster row zero is north; world layers row zero is south. Sample cell centres.
            int z = GridSize - 1 - row;
            int tx = (int)(((long)(2 * x + 1) * topoResolution) / (2 * GridSize));
            int tz = (int)(((long)(2 * z + 1) * topoResolution) / (2 * GridSize));
            uint topology = BinaryPrimitives.ReadUInt32LittleEndian(layers.Topology.AsSpan((tz * topoResolution + tx) * 4, 4));
            if ((topology & Any) == 0 || (topology & Excluded) != 0) continue;
            int bx = (int)(((long)(2 * x + 1) * biomeResolution) / (2 * GridSize));
            int bz = (int)(((long)(2 * z + 1) * biomeResolution) / (2 * GridSize));
            int index = bz * biomeResolution + bx, best = -1, max = 0;
            for (int c = 0; c < channels; c++)
            {
                int weight = layers.Biome[c * biomePlane + index];
                if (weight > max) { max = weight; best = c; }
            }
            if (best == 1 || best == 2) output[row * GridSize + x] = 255;
        }
        return output;
    }

    private static int SquareResolution(int length, int bytesPerCell)
    {
        int n = SquareResolutionOrZero(length, bytesPerCell);
        if (n == 0) throw new InvalidDataException("Invalid topology layer layout.");
        return n;
    }

    private static int SquareResolutionOrZero(int length, int bytesPerCell)
    {
        if (length <= 0 || length % bytesPerCell != 0) return 0;
        int n = (int)Math.Sqrt(length / bytesPerCell);
        return n >= 2 && (long)n * n * bytesPerCell == length ? n : 0;
    }
}
