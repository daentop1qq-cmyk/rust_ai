using System;
using System.Threading.Tasks;
using System.Windows;
using RustPlusDesk.Models;
using RustPlusDesk.Services.LocalMap3D;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    private ImportedHeatmaps? _importedHeatmaps;
    private ServerProfile? _importedHeatmapsProfile;
    private int _importedHeatmapsSelectionVersion = -1;
    private int _importedHeatmapDrawVersion;

    private bool HasImportedHeatmaps(ServerProfile profile) =>
        _importedHeatmaps != null && ReferenceEquals(profile, _importedHeatmapsProfile) &&
        _importedHeatmapsSelectionVersion == _mapSelectionVersion;

    private async Task<bool> ImportHeatmapsFor2DAsync(ServerProfile profile)
    {
        int selectionVersion = _mapSelectionVersion;
        var answer = System.Windows.MessageBox.Show(this,
            "В этой сборке пока нет генератора тепловых карт из .map. Можно открыть готовый map_data.json с готовыми сетками.\n\n" +
            "Используйте только данные этой карты: совпадение с сервером автоматически не проверяется. Выбрать файл?",
            "Готовые тепловые карты", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (answer != MessageBoxResult.Yes) return false;
        var picker = new Microsoft.Win32.OpenFileDialog { Title = "Выберите готовый map_data.json", Filter = "JSON (*.json)|*.json", CheckFileExists = true };
        if (picker.ShowDialog(this) != true) return false;
        try
        {
            var imported = await Task.Run(() => ImportedHeatmaps.Read(picker.FileName));
            if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(profile, _vm.Selected)) return false;
            if (imported.WorldSize is int size && _worldSizeS > 0 && size != _worldSizeS)
            {
                System.Windows.MessageBox.Show(this, $"Размер файла ({size}) не совпадает с размером текущей карты ({_worldSizeS}). Импорт отменён.",
                    "Тепловые карты", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            if (System.Windows.MessageBox.Show(this,
                "Даже совпадение размера не подтверждает, что это карта текущего сервера. Продолжить импорт?",
                "Совпадение карты не проверено", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
            if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(profile, _vm.Selected)) return false;
            _importedHeatmaps = imported;
            _importedHeatmapsProfile = profile;
            _importedHeatmapsSelectionVersion = selectionVersion;
            AppendLog($"[Heatmap] Imported {imported.Count} precomputed layers; server match is not verified.");
            return true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            AppendLog($"[Heatmap] Import failed: {ex.Message}");
            System.Windows.MessageBox.Show(this, "Не удалось открыть готовые тепловые карты: " + ex.Message,
                "Тепловые карты", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private async Task DrawImportedHeatmapAsync(ServerProfile profile, string category)
    {
        int drawVersion = ++_importedHeatmapDrawVersion;
        int selectionVersion = _mapSelectionVersion;
        var source = _importedHeatmaps;
        if (!HasImportedHeatmaps(profile) || source == null) return;
        bool IsCurrent() => drawVersion == _importedHeatmapDrawVersion && selectionVersion == _mapSelectionVersion &&
            ReferenceEquals(profile, _vm.Selected) && ReferenceEquals(source, _importedHeatmaps) && _currentActiveHeatmap == category;
        var layer = await Task.Run(() => source.ReadLayer(category));
        if (!IsCurrent()) return;
        if (layer is not { } heatmap)
        {
            ClearActiveHeatmap();
            _currentActiveHeatmap = null;
            UpdateBentoActiveStates();
            AppendLog($"[Heatmap] Imported layer '{category}' is missing or invalid.");
            System.Windows.MessageBox.Show(this, "В файле нет корректных данных для этой категории. Ничего не отображено.",
                "Тепловые карты", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await RenderHeatmapRasterAsync(heatmap.Data, heatmap.Size, IsCurrent);
    }
}
