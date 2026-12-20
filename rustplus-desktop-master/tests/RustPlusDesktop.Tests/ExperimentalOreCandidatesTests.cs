using System;
using System.Buffers.Binary;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Services.LocalMap3D;

namespace RustPlusDesktop.Tests;

[TestClass]
public class ExperimentalOreCandidatesTests
{
    [TestMethod]
    public void FiltersTopologyAndBiomeAndOrientsNorthAtTop()
    {
        var topology = new byte[4 * 4];
        uint decor = 1u << 9;
        BinaryPrimitives.WriteUInt32LittleEndian(topology.AsSpan(0, 4), decor); // south-west
        BinaryPrimitives.WriteUInt32LittleEndian(topology.AsSpan(4, 4), decor | (1u << 1)); // cliff: blocked
        BinaryPrimitives.WriteUInt32LittleEndian(topology.AsSpan(8, 4), decor); // north-west
        BinaryPrimitives.WriteUInt32LittleEndian(topology.AsSpan(12, 4), decor); // north-east
        var biome = new byte[4 * 5];
        biome[2 * 4] = 255; // tundra south-west
        biome[1 * 4 + 1] = 255; // temperate south-east
        biome[1 * 4 + 2] = 255; // temperate north-west
        biome[3] = 255; // arid north-east, omitted by this experimental filter
        var result = ExperimentalOreCandidates.Build(new LocalTerrainParser.SpawnLayers(4500, topology, biome));
        Assert.AreEqual((byte)255, result[0]);
        Assert.AreEqual((byte)0, result[511]);
        Assert.AreEqual((byte)255, result[511 * 512]);
        Assert.AreEqual((byte)0, result[512 * 512 - 1]);
    }

    [TestMethod]
    public void RejectsMissingOrMalformedLayers()
    {
        Assert.ThrowsException<InvalidDataException>(() => ExperimentalOreCandidates.Build(
            new LocalTerrainParser.SpawnLayers(4500, new byte[17], new byte[20])));
        Assert.ThrowsException<InvalidDataException>(() => ExperimentalOreCandidates.Build(
            new LocalTerrainParser.SpawnLayers(4500, new byte[16], new byte[19])));
        Assert.ThrowsException<InvalidDataException>(() => LocalTerrainParser.ParseSpawnLayers(Array.Empty<byte>()));
    }
}
