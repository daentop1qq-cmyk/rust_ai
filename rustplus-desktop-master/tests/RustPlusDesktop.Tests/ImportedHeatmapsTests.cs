using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Services.LocalMap3D;

namespace RustPlusDesktop.Tests;

[TestClass]
public class ImportedHeatmapsTests
{
    [TestMethod]
    public void ReadsOnlyValidPrepared512Grids()
    {
        string path = Path.GetTempFileName();
        try
        {
            var layer = new byte[512 * 512];
            layer[123] = 97;
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                size = 4500,
                heatmaps = new System.Collections.Generic.Dictionary<string, string>
                {
                    ["ores"] = Convert.ToBase64String(layer),
                    ["bad"] = "not base64",
                    ["../bad"] = Convert.ToBase64String(layer)
                }
            }));
            var source = ImportedHeatmaps.Read(path);
            Assert.AreEqual(4500, source.WorldSize);
            Assert.AreEqual(1, source.Count);
            var loaded = source.ReadLayer("ores");
            Assert.IsTrue(loaded.HasValue);
            Assert.AreEqual(512, loaded.Value.Size);
            Assert.AreEqual((byte)97, loaded.Value.Data[123]);
            Assert.IsFalse(source.ReadLayer("bad").HasValue);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void RejectsFilesWithoutPrecomputedGrids()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"size\":4500,\"heatmaps\":{\"ores\":\"AA==\"}}");
            Assert.ThrowsException<InvalidDataException>(() => ImportedHeatmaps.Read(path));
        }
        finally { File.Delete(path); }
    }
    private static string Deflate(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
            deflate.Write(raw, 0, raw.Length);
        return Convert.ToBase64String(output.ToArray());
    }

    [TestMethod]
    public void FineLayerIsPreferredAndFineOnlyFilesWork()
    {
        string path = Path.GetTempFileName();
        try
        {
            byte[] fine = new byte[16]; fine[2] = 144;
            File.WriteAllText(path, JsonSerializer.Serialize(new { size = 4500, cellLayerResolution = 4,
                cellHeatmapsB64 = new { ores = Deflate(fine) } }));
            var source = ImportedHeatmaps.Read(path);
            var layer = source.ReadLayer("ores");
            Assert.IsTrue(layer.HasValue);
            Assert.AreEqual(4, layer.Value.Size);
            Assert.AreEqual((byte)144, layer.Value.Data[2]);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void OversizedAndCorruptFineLayerFallsBackToCoarseGrid()
    {
        string path = Path.GetTempFileName();
        try
        {
            byte[] grid = new byte[512 * 512]; grid[0] = 42;
            foreach (string fine in new[] { Deflate(new byte[17]), "!!!!" })
            {
                File.WriteAllText(path, JsonSerializer.Serialize(new { cellLayerResolution = 4,
                    heatmaps = new { ores = Convert.ToBase64String(grid) }, cellHeatmapsB64 = new { ores = fine } }));
                var layer = ImportedHeatmaps.Read(path).ReadLayer("ores");
                Assert.IsTrue(layer.HasValue);
                Assert.AreEqual(512, layer.Value.Size);
                Assert.AreEqual((byte)42, layer.Value.Data[0]);
            }
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void RejectsFineResolutionsAboveTheLimit()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new { cellLayerResolution = 2049, cellHeatmapsB64 = new { ores = Deflate(new byte[16]) } }));
            Assert.ThrowsException<InvalidDataException>(() => ImportedHeatmaps.Read(path));
        }
        finally { File.Delete(path); }
    }
}
