using System;
using System.Buffers.Binary;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Services.LocalMap3D;

namespace RustPlusDesktop.Tests;

[TestClass]
public class ExperimentalSpawnFilterTests
{
    private static LocalTerrainParser.SpawnLayers Layers()
    {
        byte[] topology = new byte[16];
        uint[] cells = { 2, 1, 3, 7 }; // southern row first
        for (int i = 0; i < cells.Length; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(topology.AsSpan(i * 4, 4), cells[i]);
        byte[] biomes = new byte[4 * 5];
        for (int i = 0; i < 4; i++) biomes[4 + i] = 200; // temperate
        byte[] splats = new byte[4 * 8];
        for (int i = 0; i < 4; i++) { splats[i] = 100; splats[4 * 4 + i] = 100; splats[5 * 4 + i] = 50; }
        return new LocalTerrainParser.SpawnLayers(4500, topology, biomes, splats);
    }

    [TestMethod]
    public void CombinesTopologyBiomesAndSplatAndUsesNorthUpRows()
    {
        var rule = new ExperimentalSpawnFilter.Rule(All: 1, Any: 2, Not: 4, Biomes: 1u << 1, Splats: (1u << 4) | (1u << 5));
        var result = ExperimentalSpawnFilter.Build(Layers(), new[] { rule });
        Assert.AreEqual((byte)255, result[0]); // north-west: all checks pass
        Assert.AreEqual((byte)0, result[511]); // north-east: excluded bit
        Assert.AreEqual((byte)0, result[511 * 512]); // south-west: lacks All
        Assert.AreEqual((byte)0, result[512 * 512 - 1]); // south-east: lacks Any
    }

    [TestMethod]
    public void SplatMustBeStrictMajorityAndBiomeMustBeDominant()
    {
        var layers = Layers();
        var rule = new ExperimentalSpawnFilter.Rule(0, 0, 0, 1u << 1, 1u << 4);
        // All cells have 100 grass of 250: accepted texture does not have a majority.
        var result = ExperimentalSpawnFilter.Build(layers, new[] { rule });
        Assert.AreEqual((byte)0, result[0]);
        layers.Splat![4 * 4 + 2] = 200; // north-west now has a grass majority
        result = ExperimentalSpawnFilter.Build(layers, new[] { rule });
        Assert.AreEqual((byte)255, result[0]);
        layers.Biome[2] = 220; // arid outweighs temperate in north-west
        result = ExperimentalSpawnFilter.Build(layers, new[] { rule });
        Assert.AreEqual((byte)0, result[0]);
    }

    [TestMethod]
    public void AnyMatchingRuleIsEnough()
    {
        var restrictive = new ExperimentalSpawnFilter.Rule(1, 2, 4, 1u << 1, 1u << 4);
        var alternate = new ExperimentalSpawnFilter.Rule(2, 0, 0, 0, 0);
        var result = ExperimentalSpawnFilter.Build(Layers(), new[] { restrictive, alternate });
        Assert.AreEqual((byte)255, result[511 * 512]); // south-west passes the alternative
        Assert.AreEqual((byte)0, result[512 * 512 - 1]); // south-east passes neither
    }

    [TestMethod]
    public void MissingLayersAndUnsupportedRuleChannelsFailClosed()
    {
        var layers = Layers();
        Assert.ThrowsException<InvalidDataException>(() => ExperimentalSpawnFilter.Build(layers with { Splat = null }, new[] { new ExperimentalSpawnFilter.Rule() }));
        Assert.ThrowsException<InvalidDataException>(() => ExperimentalSpawnFilter.Build(layers, Array.Empty<ExperimentalSpawnFilter.Rule>()));
        Assert.ThrowsException<InvalidDataException>(() => ExperimentalSpawnFilter.Build(layers, new[] { new ExperimentalSpawnFilter.Rule(0, 0, 0, 1u << 7, 0) }));
        Assert.ThrowsException<InvalidDataException>(() => ExperimentalSpawnFilter.Build(layers, new[] { new ExperimentalSpawnFilter.Rule(0, 0, 0, 0, 1u << 8) }));
    }
}
