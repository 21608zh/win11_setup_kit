using Microsoft.Win32;
using SetupKit.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SetupKit.App;

public partial class GameWindow : Window
{
    readonly GameLibrary store;
    readonly bool graphics;
    readonly CancellationTokenSource cancel = new();
    GameProfile[] items = [];
    GameProfile? current;
    string? previous;
    bool multiple;

#pragma warning disable WPF0001
    public GameWindow(Window owner, GameLibrary store, Entry entry, Func<CancellationToken, ComputerInfo> detect)
    {
        Owner = owner;
        this.store = store;
        graphics = entry.Id == Guide.Gpu;
        InitializeComponent();
        foreach (var key in L.InterfaceKeys) Resources[key] = L.Get(key);
        Title = entry.Title;
        Language = owner.Language;
        ThemeMode = owner.ThemeMode;
        GraphicsPanel.Visibility = graphics ? Visibility.Visible : Visibility.Collapsed;
        WindowPanel.Visibility = graphics ? Visibility.Collapsed : Visibility.Visible;
        try
        {
            items = store.Read();
            Library.ItemsSource = items;
            if (items.Length > 0) Library.SelectedIndex = items.Length - 1;
        }
        catch
        {
            ErrorText.Text = L.Get("Game.ReadFailed");
            SaveButton.IsEnabled = false;
            return;
        }
        if (graphics)
        {
            AdapterStatus.Text = L.Get("Setup.Detecting");
            Loaded += async (_, _) =>
            {
                ComputerInfo? info = null;
                try { info = await Task.Run(() => detect(cancel.Token), cancel.Token); }
                catch (Exception) { /* Unknown hardware must not trigger a GPU recommendation. */ }
                if (cancel.IsCancellationRequested) return;
                multiple = info?.ActiveGpuCount > 1;
                Preference.Visibility = multiple ? Visibility.Visible : Visibility.Collapsed;
                AdapterStatus.Text = GameProfile.GpuAdvice(info?.ActiveGpuCount);
                Names.Text = info == null ? "" : string.Join("   ·   ", info.Graphics);
                UpdatePath();
            };
        }
        Closed += (_, _) => cancel.Cancel();
    }

#pragma warning restore WPF0001
    void UpdatePath()
    {
        bool found = current?.Exists == true;
        Location.Text = current == null ? "" : found ? current.File : L.Get("Game.Missing") + "  " + current.File;
        Relink.Visibility = !found && current != null ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsEnabled = found && (!graphics || multiple);
    }

    void SelectGame(object sender, SelectionChangedEventArgs e)
    {
        if (Library.SelectedItem is not GameProfile item) return;
        current = item;
        previous = item.File;
        Preference.SelectedIndex = (int)item.Gpu;
        ExceptionPicker.SelectedIndex = (int)item.Windowed;
        Before.Text = item.Before;
        After.Text = item.After;
        ErrorText.Text = "";
        UpdatePath();
    }

    void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "EXE|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        var path = dialog.FileName;
        if (!GameProfile.LocalExe(path)) { ErrorText.Text = L.Get("Game.Missing"); return; }
        var match = items.FirstOrDefault(p => p.File.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (sender == Relink && current != null && match == null)
        {
            current = current with { File = path };
            Library.SelectedIndex = -1;
            UpdatePath();
            return;
        }
        if (match == null)
        {
            match = new(path);
            items = [.. items, match];
            Library.ItemsSource = items;
        }
        Library.SelectedItem = match;
        UpdatePath();
    }

    void Save(object sender, RoutedEventArgs e)
    {
        UpdatePath();
        if (!SaveButton.IsEnabled || current == null) return;
        try
        {
            store.Save(graphics ? current with { Gpu = (GraphicsChoice)Preference.SelectedIndex } :
                current with { Windowed = (WindowChoice)ExceptionPicker.SelectedIndex, Before = Before.Text, After = After.Text }, previous);
            DialogResult = true;
        }
        catch { ErrorText.Text = L.Get("Game.SaveFailed"); }
    }
}
