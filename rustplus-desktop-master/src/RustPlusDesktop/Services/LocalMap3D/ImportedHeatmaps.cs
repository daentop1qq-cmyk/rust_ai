using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace RustPlusDesk.Services.LocalMap3D;

/// <summary>Imports already-generated grids; no spawn positions are inferred or generated.</summary>
internal sealed class ImportedHeatmaps
{
    internal const long MaxFileBytes = 128L * 1024 * 1024;
    private const int MaxCategories = 64;
    private const int MaxFineResolution = 2048;
    private const int MaxEncodedFineLength = 6 * 1024 * 1024;
    private readonly Dictionary<string, byte[]> _grids;
    private readonly Dictionary<string, string> _fineLayers;
    private readonly int _fineResolution;
    internal int? WorldSize { get; }
    internal int Count { get; }

    private ImportedHeatmaps(int? size, Dictionary<string, byte[]> grids, Dictionary<string, string> fineLayers, int fineResolution)
    {
        WorldSize = size;
        _grids = grids;
        _fineLayers = fineLayers;
        _fineResolution = fineResolution;
        var names = new HashSet<string>(grids.Keys, StringComparer.Ordinal);
        names.UnionWith(fineLayers.Keys);
        Count = names.Count;
    }

    /// <summary>Decodes one fine layer on demand. A corrupt fine layer falls back to a valid 512 grid.</summary>
    internal (byte[] Data, int Size)? ReadLayer(string category)
    {
        if (_fineLayers.TryGetValue(category, out var encoded))
        {
            try
            {
                byte[] compressed = Convert.FromBase64String(encoded);
                using var input = new MemoryStream(compressed, writable: false);
                using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                var data = new byte[_fineResolution * _fineResolution];
                int offset = 0;
                while (offset < data.Length)
                {
                    int count = deflate.Read(data, offset, data.Length - offset);
                    if (count == 0) break;
                    offset += count;
                }
                if (offset == data.Length && deflate.ReadByte() == -1) return (data, _fineResolution);
            }
            catch (FormatException) { }
            catch (InvalidDataException) { }
            catch (IOException) { }
        }
        return _grids.TryGetValue(category, out var grid) ? (grid, 512) : null;
    }

    internal static ImportedHeatmaps Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxFileBytes) throw new InvalidDataException("Файл больше 128 МБ.");
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 64 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Ожидается объект map_data.json.");
        int? size = root.TryGetProperty("size", out var sizeElement) && sizeElement.ValueKind == JsonValueKind.Number && sizeElement.TryGetInt32(out int value) && value > 0 ? value : null;
        int fineResolution = root.TryGetProperty("cellLayerResolution", out var resolution) && resolution.ValueKind == JsonValueKind.Number && resolution.TryGetInt32(out int n) && n is > 0 and <= MaxFineResolution ? n : 0;
        var grids = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var fine = new Dictionary<string, string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        bool CanAdd(string name)
        {
            if (name.Length is < 1 or > 48) return false;
            foreach (char c in name) if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return false;
            if (names.Contains(name)) return true;
            if (names.Count >= MaxCategories) return false;
            names.Add(name);
            return true;
        }
        if (root.TryGetProperty("heatmaps", out var maps) && maps.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in maps.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String) continue;
                string? encoded = property.Value.GetString();
                if (encoded is null || encoded.Length != 349528) continue;
                try
                {
                    var data = Convert.FromBase64String(encoded);
                    if (data.Length == 512 * 512 && CanAdd(property.Name)) grids[property.Name] = data;
                }
                catch (FormatException) { }
            }
        }
        if (fineResolution > 0 && root.TryGetProperty("cellHeatmapsB64", out var fineMaps) && fineMaps.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in fineMaps.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String) continue;
                string? encoded = property.Value.GetString();
                if (encoded is { Length: > 0 and <= MaxEncodedFineLength } && CanAdd(property.Name)) fine[property.Name] = encoded;
            }
        }
        var result = new ImportedHeatmaps(size, grids, fine, fineResolution);
        if (result.Count == 0) throw new InvalidDataException("В файле нет поддерживаемых готовых тепловых карт.");
        return result;
    }
}
