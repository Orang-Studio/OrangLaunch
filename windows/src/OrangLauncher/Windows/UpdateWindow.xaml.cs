using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
namespace OrangLauncher
{
    public class UpdateItem : INotifyPropertyChanged
    {
        private bool _isSelected = true;
        public Managers.UpdateCandidate Update { get; set; } = new();
        public string FilePath => Update.LocalPath;
        public string Name => Update.ProjectTitle;
        public string CurrentVersion => Update.CurrentVersion;
        public string LatestVersion => Update.NewVersion;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
    public partial class UpdateWindow : Window
    {
        private readonly string _installPath;
        private readonly string _projectType;
        private readonly string _gameVersion;
        private readonly string _modLoader;
        private readonly ObservableCollection<UpdateItem> _updates = new();
        public UpdateWindow(string installPath, string projectType, string gameVersion, string modLoader = "")
        {
            InitializeComponent();
            OlChrome.Apply(this);
            _installPath = installPath;
            _projectType = projectType;
            _gameVersion = gameVersion;
            _modLoader = modLoader;
            Title = GetProjectTypeDisplayName();
            UpdatesListBox.ItemsSource = _updates;
            Loaded += UpdateWindow_Loaded;
        }
        private string GetProjectTypeDisplayName()
        {
            return _projectType switch
            {
                "mod" => Managers.LocalizationManager.GetString("UPDWIN_TITLE_MODS", "Update mods"),
                "resourcepack" => Managers.LocalizationManager.GetString("UPDWIN_TITLE_RP", "Update resource packs"),
                "shader" => Managers.LocalizationManager.GetString("UPDWIN_TITLE_SHADERS", "Update shaders"),
                _ => Managers.LocalizationManager.GetString("UPDWIN_TITLE", "Check for Updates")
            };
        }
        private async void UpdateWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await CheckForUpdatesAsync();
        }
        private async void RecheckButton_Click(object sender, RoutedEventArgs e)
        {
            await CheckForUpdatesAsync();
        }
        private async Task CheckForUpdatesAsync()
        {
            UpdateProgressBar.Visibility = Visibility.Visible;
            UpdateProgressBar.IsIndeterminate = true;
            _updates.Clear();
            try
            {
                if (!Directory.Exists(_installPath))
                {
                    TitleTextBlock.Text = Managers.LocalizationManager.GetString("UPDWIN_NO_FILES", "No files found");
                    return;
                }
                var loader = _projectType == "mod" ? _modLoader : "";
                var found = await Managers.ModrinthUpdater.ScanAsync(_installPath, loader, _gameVersion, _projectType == "mod" ? [".jar"] : [".zip"], null, CancellationToken.None);
                foreach (var update in found.Where(u => !u.IsDowngrade)) _updates.Add(new UpdateItem { Update = update });
                TitleTextBlock.Text = _updates.Count > 0 
                    ? Managers.LocalizationManager.T("UPDWIN_COUNT", "{count} update(s) available", ("count", _updates.Count))
                    : Managers.LocalizationManager.GetString("UPDWIN_UP_TO_DATE", "All files are up to date");
            }
            catch (Exception ex)
            {
                OlMessageBox.Show(Managers.LocalizationManager.T("UPDWIN_CHECK_FAILED", "Error checking for updates: {error}", ("error", ex.Message)), Managers.LocalizationManager.GetString("ERROR", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                UpdateProgressBar.IsIndeterminate = false;
                UpdateProgressBar.Visibility = Visibility.Collapsed;
            }
        }
        private void RemoveSelectedButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = _updates.Where(u => u.IsSelected).ToList();
            if (selected.Count == 0)
            {
                OlMessageBox.Show(Managers.LocalizationManager.GetString("QT_NOTHING_SELECTED", "Nothing selected."), Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var result = OlMessageBox.Show(Managers.LocalizationManager.T("UPDWIN_REMOVE_Q", "Remove {count} selected file(s)?", ("count", selected.Count)), Title, 
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                foreach (var item in selected)
                {
                    try
                    {
                        if (File.Exists(item.FilePath))
                            File.Delete(item.FilePath);
                        _updates.Remove(item);
                    }
                    catch (Exception ex)
                    {
                        OlMessageBox.Show(Managers.LocalizationManager.T("UPDWIN_REMOVE_FAILED", "Failed to remove {name}: {error}", ("name", item.Name), ("error", ex.Message)), Title, MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }
        private async void UpdateSelectedButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = _updates.Where(u => u.IsSelected).ToList();
            await UpdateItemsAsync(selected);
        }
        private async void UpdateAllButton_Click(object sender, RoutedEventArgs e)
        {
            await UpdateItemsAsync(_updates.ToList());
        }
        private async Task UpdateItemsAsync(List<UpdateItem> items)
        {
            if (items.Count == 0)
            {
                OlMessageBox.Show(Managers.LocalizationManager.GetString("UPDWIN_NOTHING", "No items to update"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            UpdateProgressBar.Visibility = Visibility.Visible;
            UpdateProgressBar.IsIndeterminate = false;
            UpdateProgressBar.Maximum = items.Count;
            UpdateProgressBar.Value = 0;
            int success = 0;
            int failed = 0;
            foreach (var item in items)
            {
                if ((await Managers.ModrinthUpdater.ApplyAsync(item.Update)).Ok)
                {
                    _updates.Remove(item);
                    success++;
                }
                else failed++;
                UpdateProgressBar.Value++;
            }
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            string message = Managers.LocalizationManager.T("UPDWIN_RESULT", "Updated: {count}", ("count", success));
            if (failed > 0) message += ", " + Managers.LocalizationManager.T("UPDWIN_RESULT_FAILED", "Failed: {count}", ("count", failed));
            OlMessageBox.Show(message, Managers.LocalizationManager.GetString("UPDWIN_DONE", "Update complete"), MessageBoxButton.OK, MessageBoxImage.Information);
            TitleTextBlock.Text = _updates.Count > 0 
                ? Managers.LocalizationManager.T("UPDWIN_COUNT", "{count} update(s) available", ("count", _updates.Count))
                : Managers.LocalizationManager.GetString("UPDWIN_UP_TO_DATE", "All files are up to date");
        }
    }
}