using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using RustPlusDesk.Services.LocalMap3D;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    /// <summary>
    /// Independent fallback when the private parser/viewer is absent. It deliberately asks
    /// the user for the file; unlike the full parser it cannot verify the server's monuments.
    /// </summary>
    private async Task OpenLocalTerrainPreviewAsync(int selectionVersion)
    {
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = Helpers.Loc.Text("LocalTerrainPick", "Select the current server's Rust .map file"),
            Filter = "Rust map files (*.map)|*.map",
            InitialDirectory = RustPlusDesk.Services.Map3DLocalBuildService.GetPreferredMapPickerDirectory(),
            CheckFileExists = true,
            Multiselect = false
        };
        if (picker.ShowDialog(this) != true) return;
        string path = picker.FileName;
        AppendLog("[3D Map] Loading a user-selected map in the local terrain preview (the server match is not verified).");
        var terrain = await Task.Run(() => LocalTerrainParser.Read(path));
        if (selectionVersion != _mapSelectionVersion) return;

        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("RustPlusDesk.LocalMap3D.viewer.html")
            ?? throw new InvalidOperationException("The local 3D viewer is missing from this build.");
        using var reader = new StreamReader(resource);
        var html = (await reader.ReadToEndAsync())
            .Replace("__SIZE__", terrain.Size.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("__RESOLUTION__", terrain.Resolution.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("__MONUMENTS__", JsonSerializer.Serialize(terrain.Monuments.Select(m => new[] { m.X, m.Y, m.Z })))
            .Replace("__PATHS__", JsonSerializer.Serialize(terrain.Paths.Select(p => new
            {
                kind = p.Kind,
                points = p.Points.Select(point => new[] { point.X, point.Y, point.Z })
            })))
            .Replace("__BIOMES__", terrain.BiomeWeights is null ? "" : Convert.ToBase64String(terrain.BiomeWeights))
            .Replace("__WATER__", terrain.WaterHeights is null ? "" : Convert.ToBase64String(terrain.WaterHeights))
            .Replace("__HEIGHTS__", Convert.ToBase64String(terrain.Heights));

        // NavigateToString is limited to 2 MB. Avoid an opaque WebView2 error on oversized maps.
        if (html.Length > 1_900_000) throw new InvalidDataException("Map preview is too large for WebView2.");

        var profile = _vm.Selected;
        var view = new WebView2();
        var window = new Window
        {
            Title = Helpers.Loc.Text("LocalTerrainTitle", "3D terrain preview (local)"),
            Width = 1100,
            Height = 760,
            MinWidth = 480,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Content = view
        };
        bool pageReady = false;
        var playerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        playerTimer.Tick += (_, _) =>
        {
            if (!pageReady || !window.IsVisible || view.CoreWebView2 is null) return;
            // Coordinates only: no names, IDs, credentials or avatars leave the app. A matching
            // size is necessary but not sufficient to prove that the selected file is this map.
            bool matchingContext = selectionVersion == _mapSelectionVersion &&
                ReferenceEquals(profile, _vm.Selected) && profile?.IsFullConnected == true && _worldSizeS == terrain.Size;
            var players = matchingContext
                ? TeamMembers.Where(m => m.IsOnlineAndAlive && m.X.HasValue && m.Y.HasValue &&
                    double.IsFinite(m.X.Value) && double.IsFinite(m.Y.Value) &&
                    m.X.Value >= 0 && m.Y.Value >= 0 && m.X.Value <= terrain.Size && m.Y.Value <= terrain.Size)
                  .Take(64).Select(m => new[] { m.X!.Value, m.Y!.Value }).ToArray()
                : Array.Empty<double[]>();
            try { view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "players", players })); }
            catch (InvalidOperationException) { /* WebView is closing. */ }
            catch (COMException) { playerTimer.Stop(); } // Browser process exited.
        };
        window.Closed += (_, _) => { playerTimer.Stop(); view.Dispose(); };
        try
        {
            window.Show();
            await view.EnsureCoreWebView2Async();
            if (!window.IsVisible) return;
            view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            view.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (!args.Uri.Equals("about:blank", StringComparison.OrdinalIgnoreCase)) args.Cancel = true;
            };
            view.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                pageReady = args.IsSuccess;
                if (pageReady) playerTimer.Start();
            };
            view.NavigateToString(html);
            AppendLog("[3D Map] Local terrain preview opened with approximate biomes, unnamed monuments, simplified paths and team points. The selected map is not verified against the server.");
        }
        catch
        {
            if (window.IsVisible) window.Close();
            throw;
        }
    }
}
