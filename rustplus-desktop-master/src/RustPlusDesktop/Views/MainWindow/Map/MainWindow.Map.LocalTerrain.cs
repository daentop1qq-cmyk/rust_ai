using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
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
        // Keep progress outside WebView's native HWND: WPF overlays cannot reliably cover it.
        var status = new TextBlock
        {
            Text = "Подготовка WebView2…",
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(30, 41, 48)),
            Padding = new Thickness(12, 8, 12, 8),
            TextWrapping = TextWrapping.Wrap
        };
        var layout = new DockPanel();
        DockPanel.SetDock(status, Dock.Top);
        layout.Children.Add(status);
        layout.Children.Add(view);
        var window = new Window
        {
            Title = Helpers.Loc.Text("LocalTerrainTitle", "3D terrain preview (local)"),
            Width = 1100,
            Height = 760,
            MinWidth = 480,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Content = layout
        };
        bool pageReady = false;
        var startupTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
        startupTimer.Tick += (_, _) =>
        {
            startupTimer.Stop();
            if (!pageReady && window.IsVisible)
            {
                status.Text = "3D-просмотр не ответил. Проверьте WebView2 Runtime и аппаратное ускорение; подробности — в журнале [3D Map].";
                AppendLog("[3D Map] Local viewer did not report ready within 25 seconds.");
            }
        };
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
        window.Closed += (_, _) => { startupTimer.Stop(); playerTimer.Stop(); view.Dispose(); };
        try
        {
            window.Show();
            startupTimer.Start();
            // Match the other map views: WebView2's default profile may sit beside the
            // executable, which can be read-only (for example under Program Files).
            string webViewDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RustPlusDesk", "WebView2");
            Directory.CreateDirectory(webViewDataFolder);
            _map3DWebViewEnvironment ??= await CoreWebView2Environment.CreateAsync(userDataFolder: webViewDataFolder);
            if (!window.IsVisible) return;
            await view.EnsureCoreWebView2Async(_map3DWebViewEnvironment);
            if (!window.IsVisible) return;
            status.Text = "Загрузка локального 3D-просмотра…";
            view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            view.CoreWebView2.WebMessageReceived += (_, args) =>
            {
                try
                {
                    using var message = JsonDocument.Parse(args.WebMessageAsJson);
                    if (!message.RootElement.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) return;
                    if (type.GetString() == "local-viewer-ready")
                    {
                        pageReady = true;
                        startupTimer.Stop();
                        status.Visibility = Visibility.Collapsed;
                        playerTimer.Start();
                        AppendLog("[3D Map] Local terrain viewer initialized. The selected map is not verified against the server.");
                    }
                    else if (type.GetString() == "local-viewer-error")
                    {
                        pageReady = false;
                        startupTimer.Stop();
                        playerTimer.Stop();
                        status.Visibility = Visibility.Visible;
                        status.Text = "Ошибка инициализации 3D-просмотра. Проверьте WebGL и аппаратное ускорение WebView2.";
                        AppendLog("[3D Map] Local viewer reported a JavaScript or WebGL initialization error.");
                    }
                }
                catch (JsonException) { /* Ignore unrelated or malformed messages. */ }
                catch (InvalidOperationException) { /* Ignore messages that are not JSON objects. */ }
            };
            view.CoreWebView2.ProcessFailed += (_, args) =>
            {
                pageReady = false;
                startupTimer.Stop();
                playerTimer.Stop();
                status.Visibility = Visibility.Visible;
                status.Text = "Процесс WebView2 завершился. Закройте окно и попробуйте снова; подробности в журнале.";
                AppendLog($"[3D Map] Local viewer process failed: {args.ProcessFailedKind}.");
            };
            view.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (!string.Equals(args.Uri, "about:blank", StringComparison.OrdinalIgnoreCase))
                {
                    args.Cancel = true;
                    AppendLog("[3D Map] Blocked unexpected local viewer navigation.");
                }
            };
            view.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess)
                {
                    pageReady = false;
                    startupTimer.Stop();
                    playerTimer.Stop();
                    status.Visibility = Visibility.Visible;
                    status.Text = "Не удалось загрузить локальную страницу 3D-просмотра. Подробности в журнале.";
                    AppendLog($"[3D Map] Local viewer navigation failed: {args.WebErrorStatus}.");
                }
            };
            view.NavigateToString(html);
            AppendLog("[3D Map] Loading local terrain viewer in WebView2.");
        }
        catch
        {
            if (window.IsVisible) window.Close();
            throw;
        }
    }
}
