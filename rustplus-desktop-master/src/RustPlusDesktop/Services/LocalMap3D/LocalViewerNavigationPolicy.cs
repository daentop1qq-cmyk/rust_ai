using System;

namespace RustPlusDesk.Services.LocalMap3D;

/// <summary>Only the in-memory local viewer document is navigable; no network origin is trusted.</summary>
internal static class LocalViewerNavigationPolicy
{
    internal const string DocumentUrl = "https://local-terrain.invalid/viewer.html";

    internal static bool IsDocument(string? uri) =>
        string.Equals(uri, DocumentUrl, StringComparison.OrdinalIgnoreCase);
}
