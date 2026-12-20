using RustPlusDesk.Services;

namespace RustPlusDesktop.Tests;

[TestClass]
public class SteamLibraryDiscoveryTests
{
    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FindsLibrariesInModernAndLegacySteamVdf(bool modern)
    {
        var root = Path.Combine(Path.GetTempPath(), "rustplus-steam-test-" + Guid.NewGuid());
        var steam = Path.Combine(root, "steam");
        var library = Path.Combine(root, "other-drive", "SteamLibrary");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        Directory.CreateDirectory(library);
        try
        {
            var escaped = library.Replace("\\", "\\\\");
            var entry = modern ? $"\"1\" {{ \"path\" \"{escaped}\" }}" : $"\"1\" \"{escaped}\"";
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                $"\"libraryfolders\" {{ {entry} }}");

            var found = Map3DLocalBuildService.EnumerateSteamLibraries(steam).ToList();
            CollectionAssert.Contains(found, steam);
            CollectionAssert.Contains(found, library);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
