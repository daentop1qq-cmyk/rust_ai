using System;
using System.IO;
using System.Text;
using LZ4;
using RustPlusDesk.Services.LocalMap3D;

namespace RustPlusDesktop.Tests;

[TestClass]
public class LocalTerrainParserTests
{
    private static byte[] Varint(int value)
    {
        using var output = new MemoryStream();
        do { byte b = (byte)(value & 127); value >>= 7; output.WriteByte((byte)(b | (value > 0 ? 128 : 0))); } while (value > 0);
        return output.ToArray();
    }

    private static byte[] Field(int number, byte[] value)
    {
        using var output = new MemoryStream();
        output.WriteByte((byte)(number * 8 + 2));
        output.Write(Varint(value.Length));
        output.Write(value);
        return output.ToArray();
    }

    private static byte[] World()
    {
        using var layer = new MemoryStream();
        layer.Write(Field(1, Encoding.UTF8.GetBytes("terrain")));
        layer.Write(Field(2, new byte[] { 1, 0, 2, 0, 3, 0, 4, 0 }));
        using var world = new MemoryStream();
        world.WriteByte(8);
        world.Write(Varint(4500));
        world.Write(Field(2, layer.ToArray()));
        return world.ToArray();
    }

    [TestMethod]
    public void ReadsSpawnInputLayersIndependentlyOfTerrain()
    {
        byte[] Layer(string name, byte[] data)
        {
            using var layer = new MemoryStream();
            layer.Write(Field(1, Encoding.UTF8.GetBytes(name)));
            layer.Write(Field(2, data));
            return Field(2, layer.ToArray());
        }
        using var world = new MemoryStream();
        world.WriteByte(8); world.Write(Varint(4500));
        world.Write(Layer("topology", new byte[16]));
        world.Write(Layer("biome", new byte[20]));
        world.Write(Layer("splat", new byte[32]));
        var inputs = LocalTerrainParser.ParseSpawnLayers(world.ToArray());
        Assert.AreEqual(4500, inputs.WorldSize);
        Assert.AreEqual(16, inputs.Topology.Length);
        Assert.AreEqual(20, inputs.Biome.Length);
        Assert.AreEqual(32, inputs.Splat!.Length);
    }

    [TestMethod]
    public void LocalViewerNavigationAllowsOnlyTheInMemoryDocument()
    {
        Assert.IsTrue(LocalViewerNavigationPolicy.IsDocument(LocalViewerNavigationPolicy.DocumentUrl));
        Assert.IsFalse(LocalViewerNavigationPolicy.IsDocument("about:blank"));
        Assert.IsFalse(LocalViewerNavigationPolicy.IsDocument("https://local-terrain.invalid/viewer.html?other=1"));
        Assert.IsFalse(LocalViewerNavigationPolicy.IsDocument("https://local-terrain.invalid.evil.example/viewer.html"));
        Assert.IsFalse(LocalViewerNavigationPolicy.IsDocument(null));
    }

    [TestMethod]
    public void SamplesBiomePlanesWithoutMixingCoordinatesOrChannels()
    {
        var biome = new byte[2 * 2 * 5];
        biome[0] = 160;             // arid at top-left
        biome[3] = 90;              // arid at bottom-right
        biome[4 * 4 + 3] = 200;    // jungle at bottom-right
        var sampled = LocalTerrainParser.SampleBiomeWeights(biome)!;
        int last = (193 * 193 - 1) * 5;
        Assert.AreEqual(160, sampled[0]);
        Assert.AreEqual(90, sampled[last]);
        Assert.AreEqual(200, sampled[last + 4]);
        Assert.AreEqual(0, sampled[4]);
    }

    [TestMethod]
    public void RejectsInvalidBiomeLayout()
    {
        Assert.IsNull(LocalTerrainParser.SampleBiomeWeights(new byte[19]));
    }

    [TestMethod]
    public void ReadsAndResamplesTerrain()
    {
        var terrain = LocalTerrainParser.ParseWorld(World());
        Assert.AreEqual(4500, terrain.Size);
        Assert.AreEqual(193, terrain.Resolution);
        Assert.AreEqual(1, terrain.Heights[0]);
        Assert.AreEqual(4, terrain.Heights[^2]);
    }

    [TestMethod]
    public void ReadsMonumentPositionWithoutTreatingOtherPrefabsAsMonuments()
    {
        using var position = new MemoryStream();
        position.WriteByte(13); position.Write(BitConverter.GetBytes(120f));
        position.WriteByte(21); position.Write(BitConverter.GetBytes(30f));
        position.WriteByte(29); position.Write(BitConverter.GetBytes(-20f));
        using var prefab = new MemoryStream();
        prefab.Write(Field(1, Encoding.UTF8.GetBytes("Monument")));
        prefab.WriteByte(16); prefab.Write(Varint(77));
        prefab.Write(Field(3, position.ToArray()));
        using var world = new MemoryStream();
        world.Write(World());
        world.Write(Field(3, prefab.ToArray()));
        world.Write(Field(3, Field(1, Encoding.UTF8.GetBytes("Decor"))));

        var result = LocalTerrainParser.ParseWorld(world.ToArray());
        Assert.AreEqual(1, result.Monuments.Count);
        Assert.AreEqual(77U, result.Monuments[0].Id);
        Assert.AreEqual(120f, result.Monuments[0].X);
        Assert.AreEqual(-20f, result.Monuments[0].Z);
    }

    [TestMethod]
    public void ReadsNamedPathsAndIgnoresUnknownPathTypes()
    {
        static byte[] Vector(float x, float y, float z)
        {
            using var vector = new MemoryStream();
            vector.WriteByte(13); vector.Write(BitConverter.GetBytes(x));
            vector.WriteByte(21); vector.Write(BitConverter.GetBytes(y));
            vector.WriteByte(29); vector.Write(BitConverter.GetBytes(z));
            return vector.ToArray();
        }
        static byte[] PathData(string name)
        {
            using var path = new MemoryStream();
            path.Write(Field(1, Encoding.UTF8.GetBytes(name)));
            path.Write(Field(15, Vector(1, 2, 3)));
            path.Write(Field(15, Vector(4, 5, 6)));
            return path.ToArray();
        }
        using var world = new MemoryStream();
        world.Write(World());
        world.Write(Field(4, PathData("Road 0")));
        world.Write(Field(4, PathData("Unknown 0")));

        var result = LocalTerrainParser.ParseWorld(world.ToArray());
        Assert.AreEqual(1, result.Paths.Count);
        Assert.AreEqual("Road", result.Paths[0].Kind);
        Assert.AreEqual(2, result.Paths[0].Points.Count);
        Assert.AreEqual(6f, result.Paths[0].Points[1].Z);
    }

    [TestMethod]
    public void ReadsCompressedMapFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var file = File.Create(path))
            {
                using (var header = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true))
                { header.Write((uint)10); header.Write((long)0); }
                using var compressed = new LZ4Stream(file, LZ4StreamMode.Compress);
                compressed.Write(World());
            }
            Assert.AreEqual(4500, LocalTerrainParser.Read(path).Size);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void RejectsTruncatedFieldsAndMissingTerrain()
    {
        Assert.ThrowsException<InvalidDataException>(() => LocalTerrainParser.ParseWorld(new byte[] { 18, 10, 1 }));
        Assert.ThrowsException<InvalidDataException>(() => LocalTerrainParser.ParseWorld(new byte[] { 8, 1 }));
    }
}
