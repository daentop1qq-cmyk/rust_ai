using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LZ4;

namespace RustPlusDesk.Services.LocalMap3D;

/// <summary>
/// Reads the terrain layer from a Rust v9/v10 map. LZ4Net stream framing and world field
/// layout are also documented by the MIT-licensed RustMapViewer project (DezLife).
/// The preview also reads generic monument positions and simplified map paths, without
/// resolving prefab names or models. It does not generate gameplay positions or heatmaps.
/// </summary>
internal static class LocalTerrainParser
{
    private const int MaxWorldBytes = 512 * 1024 * 1024;
    internal const int PreviewResolution = 193;
    internal sealed record Monument(uint Id, float X, float Y, float Z);
    internal readonly record struct Point(float X, float Y, float Z);
    internal sealed record MapPath(string Kind, IReadOnlyList<Point> Points);
    internal sealed record Terrain(int Size, int Resolution, byte[] Heights, byte[]? WaterHeights, byte[]? BiomeWeights,
        IReadOnlyList<Monument> Monuments, IReadOnlyList<MapPath> Paths);

    internal static Terrain Read(string path)
    {
        using var output = ReadWorld(path);
        return ParseWorld(output.GetBuffer().AsSpan(0, checked((int)output.Length)));
    }

    private static MemoryStream ReadWorld(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > MaxWorldBytes) throw new InvalidDataException("Map file is too large.");
        using var reader = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        var version = reader.ReadUInt32();
        if (version != 9 && version != 10) throw new InvalidDataException($"Unsupported Rust map version: {version}.");
        if (version == 10) reader.ReadInt64();
        var output = new MemoryStream();
        try
        {
            while (file.Position < file.Length)
            {
                ulong flags = ReadStreamVarint(reader);
                ulong rawLength = ReadStreamVarint(reader);
                if ((flags & ~3UL) != 0 || rawLength > 16 * 1024 * 1024 || rawLength > (ulong)(MaxWorldBytes - output.Length))
                    throw new InvalidDataException("Invalid or oversized map compression chunk.");
                bool isCompressed = (flags & 1) != 0;
                ulong compressedLength = isCompressed ? ReadStreamVarint(reader) : rawLength;
                if (compressedLength > rawLength || compressedLength > (ulong)(file.Length - file.Position))
                    throw new InvalidDataException("Truncated map compression chunk.");
                byte[] input = reader.ReadBytes((int)compressedLength);
                if (input.Length != (int)compressedLength) throw new InvalidDataException("Truncated map compression chunk.");
                if (!isCompressed) output.Write(input, 0, input.Length);
                else
                {
                    byte[] decoded = new byte[(int)rawLength];
                    int written = LZ4Codec.Decode(input, 0, input.Length, decoded, 0, decoded.Length, true);
                    if (written != decoded.Length) throw new InvalidDataException("Invalid map compression chunk.");
                    output.Write(decoded, 0, written);
                }
            }
            return output;
        }
        catch { output.Dispose(); throw; }
    }

    internal sealed record SpawnLayers(int WorldSize, byte[] Topology, byte[] Biome, byte[]? Splat = null);

    /// <summary>Read filter inputs separately; missing or corrupt input must not produce a blank result.</summary>
    internal static SpawnLayers ReadSpawnLayers(string path)
    {
        using var output = ReadWorld(path);
        return ParseSpawnLayers(output.GetBuffer().AsSpan(0, checked((int)output.Length)));
    }

    internal static SpawnLayers ParseSpawnLayers(ReadOnlySpan<byte> data)
    {
        int size = 0;
        byte[]? topology = null, biome = null, splat = null;
        var world = new ProtoReader(data);
        while (world.Next(out int field, out int wire))
        {
            if (field == 1 && wire == 0) size = checked((int)world.Varint());
            else if (field == 2 && wire == 2)
            {
                var layer = new ProtoReader(world.Bytes());
                string? name = null;
                ReadOnlySpan<byte> payload = default;
                while (layer.Next(out int key, out int type))
                {
                    if (key == 1 && type == 2) name = Encoding.UTF8.GetString(layer.Bytes());
                    else if (key == 2 && type == 2) payload = layer.Bytes();
                    else layer.Skip(type);
                }
                if (string.Equals(name, "topology", StringComparison.OrdinalIgnoreCase)) topology = payload.ToArray();
                if (string.Equals(name, "biome", StringComparison.OrdinalIgnoreCase)) biome = payload.ToArray();
                if (string.Equals(name, "splat", StringComparison.OrdinalIgnoreCase)) splat = payload.ToArray();
            }
            else world.Skip(wire);
        }
        if (size <= 0 || topology is null || biome is null)
            throw new InvalidDataException("Map needs a world size, topology and biome layers.");
        return new SpawnLayers(size, topology, biome, splat);
    }

    private static ulong ReadStreamVarint(BinaryReader reader)
    {
        ulong result = 0;
        for (int shift = 0; shift < 70; shift += 7)
        {
            byte b = reader.ReadByte();
            if (shift == 63 && b > 1) throw new InvalidDataException("Varint overflow.");
            result |= (ulong)(b & 127) << shift;
            if ((b & 128) == 0) return result;
        }
        throw new InvalidDataException("Varint overflow.");
    }

    internal static Terrain ParseWorld(ReadOnlySpan<byte> data)
    {
        int size = 0;
        byte[]? terrain = null, height = null, water = null, biome = null;
        var monuments = new List<Monument>();
        var paths = new List<MapPath>();
        int remainingPathNodes = 14000;
        var world = new ProtoReader(data);
        while (world.Next(out int field, out int wire))
        {
            if (field == 1 && wire == 0) size = checked((int)world.Varint());
            else if (field == 2 && wire == 2)
            {
                var layer = new ProtoReader(world.Bytes());
                string? name = null;
                ReadOnlySpan<byte> payload = default;
                while (layer.Next(out int key, out int type))
                {
                    if (key == 1 && type == 2) name = Encoding.UTF8.GetString(layer.Bytes());
                    else if (key == 2 && type == 2) payload = layer.Bytes();
                    else layer.Skip(type);
                }
                if (string.Equals(name, "terrain", StringComparison.OrdinalIgnoreCase)) terrain = payload.ToArray();
                if (string.Equals(name, "height", StringComparison.OrdinalIgnoreCase)) height = payload.ToArray();
                if (string.Equals(name, "water", StringComparison.OrdinalIgnoreCase)) water = payload.ToArray();
                if (string.Equals(name, "biome", StringComparison.OrdinalIgnoreCase)) biome = payload.ToArray();
            }
            else if (field == 3 && wire == 2)
            {
                var monument = ReadMonument(world.Bytes());
                if (monument != null && monuments.Count < 4000) monuments.Add(monument);
            }
            else if (field == 4 && wire == 2)
            {
                var path = ReadPath(world.Bytes(), remainingPathNodes);
                if (path != null && path.Points.Count > 1 && paths.Count < 500)
                {
                    paths.Add(path);
                    remainingPathNodes -= path.Points.Count;
                }
            }
            else world.Skip(wire);
        }
        terrain ??= height;
        if (size <= 0 || terrain is null || terrain.Length == 0 || terrain.Length % 2 != 0)
            throw new InvalidDataException("The map has no valid terrain layer.");
        int resolution = (int)Math.Sqrt(terrain.Length / 2);
        if (resolution < 2 || (long)resolution * resolution * 2 != terrain.Length)
            throw new InvalidDataException("Invalid terrain resolution.");

        byte[] sampled = SampleLayer(terrain, resolution);
        byte[]? sampledWater = null;
        if (water is { Length: > 0 } && water.Length % 2 == 0)
        {
            int waterResolution = (int)Math.Sqrt(water.Length / 2);
            if (waterResolution >= 2 && (long)waterResolution * waterResolution * 2 == water.Length)
                sampledWater = SampleLayer(water, waterResolution);
        }
        return new Terrain(size, PreviewResolution, sampled, sampledWater,
            biome is null ? null : SampleBiomeWeights(biome), monuments, paths);
    }

    // The game stores one plane of bytes per biome: arid, temperate, tundra, arctic,
    // jungle. Preserve weights so the viewer can blend transitions, not invent resources.
    internal static byte[]? SampleBiomeWeights(byte[] data)
    {
        int channels = 0, resolution = 0;
        foreach (int candidate in new[] { 5, 4, 8 })
        {
            int side = (int)Math.Sqrt(data.Length / (double)candidate);
            if (side >= 2 && (long)side * side * candidate == data.Length)
            {
                channels = candidate;
                resolution = side;
                break;
            }
        }
        if (channels == 0) return null;

        var result = new byte[PreviewResolution * PreviewResolution * 5];
        int plane = resolution * resolution;
        for (int z = 0; z < PreviewResolution; z++)
        for (int x = 0; x < PreviewResolution; x++)
        {
            int sourceX = (int)((long)x * (resolution - 1) / (PreviewResolution - 1));
            int sourceZ = (int)((long)z * (resolution - 1) / (PreviewResolution - 1));
            int source = sourceZ * resolution + sourceX;
            int target = (z * PreviewResolution + x) * 5;
            for (int channel = 0; channel < Math.Min(channels, 5); channel++)
                result[target + channel] = data[channel * plane + source];
        }
        return result;
    }

    private static byte[] SampleLayer(byte[] source, int resolution)
    {
        var sampled = new byte[PreviewResolution * PreviewResolution * 2];
        for (int y = 0; y < PreviewResolution; y++)
        for (int x = 0; x < PreviewResolution; x++)
        {
            int sourceX = (int)((long)x * (resolution - 1) / (PreviewResolution - 1));
            int sourceY = (int)((long)y * (resolution - 1) / (PreviewResolution - 1));
            int sourceOffset = (sourceY * resolution + sourceX) * 2;
            int target = (y * PreviewResolution + x) * 2;
            sampled[target] = source[sourceOffset];
            sampled[target + 1] = source[sourceOffset + 1];
        }
        return sampled;
    }

    private static Monument? ReadMonument(ReadOnlySpan<byte> data)
    {
        string? category = null;
        uint id = 0;
        float x = 0, y = 0, z = 0;
        bool hasPosition = false;
        var prefab = new ProtoReader(data);
        while (prefab.Next(out int field, out int wire))
        {
            if (field == 1 && wire == 2) category = Encoding.UTF8.GetString(prefab.Bytes());
            else if (field == 2 && wire == 0) id = checked((uint)prefab.Varint());
            else if (field == 3 && wire == 2)
            {
                var point = ReadPoint(prefab.Bytes());
                x = point.X; y = point.Y; z = point.Z;
                hasPosition = true;
            }
            else prefab.Skip(wire);
        }
        return string.Equals(category, "Monument", StringComparison.OrdinalIgnoreCase) && hasPosition &&
               float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z)
            ? new Monument(id, x, y, z) : null;
    }

    private static MapPath? ReadPath(ReadOnlySpan<byte> data, int remainingNodes)
    {
        string? name = null;
        var points = new List<Point>();
        var path = new ProtoReader(data);
        while (path.Next(out int field, out int wire))
        {
            if (field == 1 && wire == 2) name = Encoding.UTF8.GetString(path.Bytes());
            else if (field == 15 && wire == 2)
            {
                var point = ReadPoint(path.Bytes());
                if (points.Count < remainingNodes && float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z))
                    points.Add(point);
            }
            else path.Skip(wire);
        }
        var kind = PathKind(name);
        return kind == null ? null : new MapPath(kind, points);
    }

    private static string? PathKind(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (string kind in new[] { "Road", "Rail", "River", "Powerline" })
            if (name.Equals(kind, StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith(kind + " ", StringComparison.OrdinalIgnoreCase))
                return kind;
        return null;
    }

    private static Point ReadPoint(ReadOnlySpan<byte> data)
    {
        float x = 0, y = 0, z = 0;
        var vector = new ProtoReader(data);
        while (vector.Next(out int axis, out int wire))
        {
            if (axis is >= 1 and <= 3 && wire == 5)
            {
                float value = vector.Float();
                if (axis == 1) x = value;
                else if (axis == 2) y = value;
                else z = value;
            }
            else vector.Skip(wire);
        }
        return new Point(x, y, z);
    }

    private ref struct ProtoReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;
        public ProtoReader(ReadOnlySpan<byte> data) { _data = data; _position = 0; }
        public bool Next(out int field, out int wire)
        {
            field = wire = 0;
            if (_position == _data.Length) return false;
            var tag = Varint();
            if ((tag >> 3) is 0 or > 536870911) throw new InvalidDataException("Invalid protobuf field.");
            field = (int)(tag >> 3);
            wire = (int)(tag & 7);
            return true;
        }
        public ulong Varint()
        {
            ulong result = 0;
            for (int shift = 0; shift < 70; shift += 7)
            {
                if (_position >= _data.Length) throw new InvalidDataException("Truncated varint.");
                byte b = _data[_position++];
                if (shift == 63 && b > 1) throw new InvalidDataException("Varint overflow.");
                result |= (ulong)(b & 127) << shift;
                if ((b & 128) == 0) return result;
            }
            throw new InvalidDataException("Varint overflow.");
        }
        public float Float()
        {
            if (_data.Length - _position < 4) throw new InvalidDataException("Truncated float.");
            float value = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(_position, 4)));
            _position += 4;
            return value;
        }
        public ReadOnlySpan<byte> Bytes()
        {
            ulong length = Varint();
            if (length > (ulong)(_data.Length - _position)) throw new InvalidDataException("Truncated field.");
            var result = _data.Slice(_position, (int)length);
            _position += (int)length;
            return result;
        }
        public void Skip(int wire)
        {
            if (wire == 0) { Varint(); return; }
            if (wire == 2) { Bytes(); return; }
            int size = wire == 1 ? 8 : wire == 5 ? 4 : throw new InvalidDataException("Unsupported protobuf wire type.");
            if (size > _data.Length - _position) throw new InvalidDataException("Truncated field.");
            _position += size;
        }
    }
}
