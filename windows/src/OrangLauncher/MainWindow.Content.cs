using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using OrangLauncher.Managers;
using OrangLauncher.Models;

namespace OrangLauncher
{
    public record ContentFilterOption(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    public class ContentItemVm : INotifyPropertyChanged
    {
        public string Title { get; set; } = "";
        public string Author { get; set; } = "";
        public string Description { get; set; } = "";
        public string Meta { get; set; } = "";
        public string Slug { get; set; } = "";
        public string ProjectType { get; set; } = "";
        public string Source { get; set; } = "modrinth";
        public string? IconUrl { get; set; }
        public string DetailsLabel { get; set; } = "Details";
        public Visibility DetailsVisibility => Visibility.Visible;
        private string _installLabel = "Install";
        public string InstallLabel { get => _installLabel; set { _installLabel = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InstallLabel))); } }
        private System.Windows.Media.ImageSource? _icon;
        public System.Windows.Media.ImageSource? Icon { get => _icon; set { _icon = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public partial class MainWindow
    {
        private const int ContentPageSize = 20;
        private string _contentType = "mod";
        private string _contentSource = "modrinth";
        private int _contentOffset;
        private long _contentTotal;
        private bool _contentInitialized;
        private List<MinecraftInstance> _contentInstances = new();
        private readonly ObservableCollection<ContentItemVm> _contentItems = new();
        private DetectedGameSetup? _contentDefaultSetup;
        private bool _suppressContentSearch;
        private int _contentSearchToken;
        private const string InstanceFilter = "instance";
        private readonly Dictionary<string, List<ContentFilterOption>> _contentCategories = new();

        private (string? Version, string? Loader) GetContentTargetSetup(MinecraftInstance? instance)
        {
            if (instance != null)
            {
                var gameVersion = InstalledVersionDetector.ResolveGameVersion(
                    instance.InstalledVersionName ?? instance.Version,
                    instance.MinecraftDir, PlatformPaths.GetMinecraftDir());
                return (gameVersion, NormalizedLoader(instance));
            }
            _contentDefaultSetup ??= InstalledVersionDetector.Detect(PlatformPaths.GetMinecraftDir());
            var loader = _contentDefaultSetup.Loader;
            if (loader is not ("fabric" or "forge" or "quilt" or "neoforge")) loader = null;
            return (_contentDefaultSetup.GameVersion, loader);
        }

        private void ApplyNewUiLocalization()
        {
            try
            {
                ContentTabHeaderText.Text = LocalizationManager.GetString("CONTENT_TAB", "Content");
                ContentTabMods.Content = LocalizationManager.GetString("CONTENT_MODS", "Mods");
                ContentTabResourcePacks.Content = LocalizationManager.GetString("CONTENT_RESOURCE_PACKS", "Resource Packs");
                ContentTabDataPacks.Content = LocalizationManager.GetString("CONTENT_DATA_PACKS", "Data Packs");
                ContentTabShaders.Content = LocalizationManager.GetString("CONTENT_SHADERS", "Shaders");
                ContentTabModpacks.Content = LocalizationManager.GetString("CONTENT_MODPACKS", "Modpacks");
                ContentSourceLabel.Text = LocalizationManager.GetString("CONTENT_MARKETPLACE", "Marketplace:");
                if (ContentSourceComboBox.Items.Count > 1)
                { ((ComboBoxItem)ContentSourceComboBox.Items[0]).Content = LocalizationManager.GetString("CONTENT_SOURCE_MODRINTH", "Modrinth"); ((ComboBoxItem)ContentSourceComboBox.Items[1]).Content = LocalizationManager.GetString("CONTENT_SOURCE_HORIZON", "Horizon Marketplace"); }
                ContentSearchButton.Content = LocalizationManager.GetString("CONTENT_SEARCH", "Search");
                if (ContentSortComboBox.Items.Count > 3)
                {
                    ((ComboBoxItem)ContentSortComboBox.Items[0]).Content = LocalizationManager.GetString("CONTENT_SORT_RELEVANCE", "Relevance");
                    ((ComboBoxItem)ContentSortComboBox.Items[1]).Content = LocalizationManager.GetString("CONTENT_SORT_DOWNLOADS", "Downloads");
                    ((ComboBoxItem)ContentSortComboBox.Items[2]).Content = LocalizationManager.GetString("CONTENT_SORT_NEWEST", "Newest");
                    ((ComboBoxItem)ContentSortComboBox.Items[3]).Content = LocalizationManager.GetString("CONTENT_SORT_UPDATED", "Recently Updated");
                    ((ComboBoxItem)ContentSortComboBox.Items[4]).Content = LocalizationManager.GetString("QT_SORT_FOLLOWS", "Follows");
                }
                ContentVersionLabel.Text = LocalizationManager.GetString("QT_FILTER_VERSION", "Game version") + ":";
                ContentLoaderLabel.Text = LocalizationManager.GetString("QT_FILTER_LOADER", "Loader") + ":";
                ContentKindLabel.Text = LocalizationManager.GetString("QT_HORIZON_KIND_FILTER", "Mod type") + ":";
                ContentCategoryLabel.Text = LocalizationManager.GetString("QT_FILTER_CATEGORY", "Category") + ":";
                if (_contentInitialized) FillContentFilters();
                ContentPrevButton.Content = LocalizationManager.GetString("CONTENT_PREV", "Previous");
                ContentNextButton.Content = LocalizationManager.GetString("CONTENT_NEXT", "Next");
                SkinBodyViewer.ToolTip = LocalizationManager.GetString("SKIN_DRAG_HINT", "Drag to rotate");
                if (ProfilePerformanceTierComboBox.Items.Count > 3)
                {
                    ((ComboBoxItem)ProfilePerformanceTierComboBox.Items[0]).Content = LocalizationManager.GetString("PERF_TIER_AUTO", "Auto (Detect)");
                    ((ComboBoxItem)ProfilePerformanceTierComboBox.Items[1]).Content = LocalizationManager.GetString("PERF_TIER_LOW", "Low (Conservative)");
                    ((ComboBoxItem)ProfilePerformanceTierComboBox.Items[2]).Content = LocalizationManager.GetString("PERF_TIER_MID", "Mid (Balanced)");
                    ((ComboBoxItem)ProfilePerformanceTierComboBox.Items[3]).Content = LocalizationManager.GetString("PERF_TIER_HIGH", "High (Aggressive)");
                }
                if (NewsBrowserComboBox.Items.Count > 2)
                    ((ComboBoxItem)NewsBrowserComboBox.Items[2]).Content = LocalizationManager.GetString("SETTINGS_BROWSER_NATIVE", "Native renderer");
            }
            catch { }
        }

        private void InitContentPage()
        {
            if (_contentInitialized)
            {
                RefreshContentInstances();
                return;
            }
            _contentInitialized = true;
            ContentResultsList.ItemsSource = _contentItems;
            RefreshContentInstances();
            ResetContentFilters();
            _ = RunContentSearchAsync();
            _ = LoadContentVersionsAsync();
        }

        private static ContentFilterOption AnyFilter => new("", LocalizationManager.GetString("QT_FILTER_ANY", "Any"));

        private static string FilterValue(ComboBox combo) => (combo.SelectedItem as ContentFilterOption)?.Value ?? "";

        private void FillFilter(ComboBox combo, IEnumerable<ContentFilterOption> options, string? pick = null)
        {
            var value = pick ?? FilterValue(combo);
            var list = options.ToList();
            var prev = _suppressContentSearch;
            _suppressContentSearch = true;
            try
            {
                combo.ItemsSource = list;
                combo.SelectedIndex = Math.Max(0, list.FindIndex(o => o.Value == value));
            }
            finally { _suppressContentSearch = prev; }
        }

        private void FillContentFilters(string? pick = null)
        {
            var (version, loader) = GetContentTargetSetup(GetContentTargetInstance());
            ContentFilterOption Instance(string? value) => new(InstanceFilter, LocalizationManager.T("QT_FILTER_INSTANCE", "Instance ({value})", ("value", value ?? "-")));
            FillFilter(ContentVersionComboBox, new[] { AnyFilter, Instance(version) }
                .Concat(VersionService.Cached.Where(v => v.Type == "release" && v.Id != HorizonClient.DefaultGameVersion).Select(v => new ContentFilterOption(v.Id, v.Id))), pick);
            FillFilter(ContentLoaderComboBox, new[]
            {
                AnyFilter, Instance(loader ?? "vanilla"),
                new ContentFilterOption("fabric", "Fabric"), new ContentFilterOption("forge", "Forge"),
                new ContentFilterOption("neoforge", "NeoForge"), new ContentFilterOption("quilt", "Quilt")
            }, pick);
            FillFilter(ContentKindComboBox, new[]
            {
                AnyFilter,
                new ContentFilterOption("mod", LocalizationManager.GetString("QT_HORIZON_KIND_CONTENT", "Content & WASM")),
                new ContentFilterOption("native-mod", LocalizationManager.GetString("QT_HORIZON_KIND_NATIVE", "Native"))
            });
            bool horizon = _contentSource == "horizon";
            ContentVersionPanel.Visibility = horizon ? Visibility.Collapsed : Visibility.Visible;
            ContentLoaderPanel.Visibility = !horizon && _contentType is "mod" or "modpack" ? Visibility.Visible : Visibility.Collapsed;
            ContentKindPanel.Visibility = horizon && _contentType == "mod" ? Visibility.Visible : Visibility.Collapsed;
            _ = FillContentCategoriesAsync();
        }

        private void ResetContentFilters() => FillContentFilters(_contentType == "modpack" ? "" : InstanceFilter);

        private async Task FillContentCategoriesAsync()
        {
            var key = $"{_contentSource}/{_contentType}";
            if (!_contentCategories.TryGetValue(key, out var categories))
            {
                FillFilter(ContentCategoryComboBox, new[] { AnyFilter }, "");
                try
                {
                    if (_contentSource == "curseforge")
                        categories = (await CurseForgeClient.GetCategoriesAsync(_contentType)).Select(c => new ContentFilterOption(c.Id, c.Name)).ToList();
                    else
                        categories = (_contentSource == "horizon"
                            ? await HorizonClient.GetCategoriesAsync(_contentType)
                            : await ModrinthClient.GetCategoriesAsync(_contentType)).Select(c => new ContentFilterOption(c, CategoryLabel(c))).ToList();
                }
                catch { return; }
                _contentCategories[key] = categories;
                if (key != $"{_contentSource}/{_contentType}") return;
            }
            FillFilter(ContentCategoryComboBox, new[] { AnyFilter }.Concat(categories));
        }

        private static string CategoryLabel(string name)
        {
            var text = name.Replace('-', ' ').Replace('_', ' ');
            return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
        }

        private async Task LoadContentVersionsAsync()
        {
            await VersionService.GetVersionsAsync();
            FillContentFilters();
        }

        private string? ContentVersionFilter(string? targetVersion)
        {
            var value = FilterValue(ContentVersionComboBox);
            return value == InstanceFilter ? targetVersion : value.Length > 0 ? value : null;
        }

        private string? ContentLoaderFilter(string? targetLoader)
        {
            if (_contentType is not ("mod" or "modpack")) return null;
            var value = FilterValue(ContentLoaderComboBox);
            return value == InstanceFilter ? targetLoader : value.Length > 0 ? value : null;
        }

        private void RefreshContentInstances()
        {
            var prevTargetId = GetContentTargetInstance()?.InstanceId ?? SelectedInstance()?.InstanceId;
            _contentDefaultSetup = null;
            _contentInstances = InstanceManager.Instance.GetInstances()
                .Where(i => LauncherSettings.RustMinecraftEnabled || !i.IsHorizon)
                .ToList();
            var (defaultVersion, defaultLoader) = GetContentTargetSetup(null);
            var defaultName = LocalizationManager.GetString("CONTENT_DEFAULT_TARGET", "Default (.minecraft)");
            if (defaultVersion != null) defaultName += $" ({defaultLoader ?? "vanilla"} {defaultVersion})";
            var names = new List<string> { defaultName };
            names.AddRange(_contentInstances.Select(i => $"{i.Name} ({i.ModLoader} {i.Version})"));
            ContentInstanceComboBox.ItemsSource = names;
            var matchIdx = prevTargetId == null ? -1 : _contentInstances.FindIndex(i => i.InstanceId == prevTargetId);
            ContentInstanceComboBox.SelectedIndex = matchIdx >= 0 ? matchIdx + 1 : 0;
            if (ContentSourceComboBox.Items.Count > 1 && ContentSourceComboBox.Items[1] is ComboBoxItem horizonMarketItem)
                horizonMarketItem.Visibility = LauncherSettings.RustMinecraftEnabled ? Visibility.Visible : Visibility.Collapsed;
            if (ContentSourceComboBox.Items.Count > 2 && ContentSourceComboBox.Items[2] is ComboBoxItem curseForgeItem)
                curseForgeItem.Visibility = CurseForgeClient.CanDownload ? Visibility.Visible : Visibility.Collapsed;
            if (_contentInitialized) FillContentFilters();
        }

        private MinecraftInstance? GetContentTargetInstance()
        {
            int idx = ContentInstanceComboBox.SelectedIndex - 1;
            return idx >= 0 && idx < _contentInstances.Count ? _contentInstances[idx] : null;
        }

        private static string? NormalizedLoader(MinecraftInstance? instance)
        {
            var l = instance?.ModLoader?.ToLowerInvariant();
            return l is "fabric" or "forge" or "quilt" or "neoforge" ? l : null;
        }

        private static bool IsVanillaInstance(MinecraftInstance? instance)
        {
            var l = instance?.ModLoader?.ToLowerInvariant() ?? "vanilla";
            return l is "vanilla" or "none" or "";
        }

        private void ContentTabButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not string tag) return;
            _contentType = tag;
            _contentOffset = 0;
            ResetContentFilters();
            _ = RunContentSearchAsync();
        }

        private void ContentSearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { _contentOffset = 0; _ = RunContentSearchAsync(); }
        }

        private void ContentSearchButton_Click(object sender, RoutedEventArgs e) { _contentOffset = 0; _ = RunContentSearchAsync(); }

        private void ContentFilter_Changed(object sender, RoutedEventArgs e)
        {
            if (!_contentInitialized) return;
            if (_suppressContentSearch) return;
            if (ReferenceEquals(sender, ContentInstanceComboBox))
            {
                var inst = GetContentTargetInstance();
                if (inst is { IsHorizon: true } && _contentSource != "horizon")
                    SetContentSource("horizon", false);
                FillContentFilters();
            }
            _contentOffset = 0;
            _ = RunContentSearchAsync();
        }

        private void ContentSource_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ContentSourceComboBox.SelectedItem is ComboBoxItem item && item.Tag is string src)
                _contentSource = src;
            if (!_contentInitialized || _suppressContentSearch) return;
            _contentOffset = 0;
            FillContentFilters();
            _ = RunContentSearchAsync();
        }
        public void SetContentSource(string source, bool triggerSearch = true)
        {
            _contentSource = source.ToLowerInvariant() is "horizon" or "curseforge" ? source.ToLowerInvariant() : "modrinth";
            var prev = _suppressContentSearch;
            _suppressContentSearch = true;
            try
            {
                for (int i = 0; i < ContentSourceComboBox.Items.Count; i++)
                {
                    if (ContentSourceComboBox.Items[i] is ComboBoxItem item &&
                        string.Equals(item.Tag as string, _contentSource, StringComparison.OrdinalIgnoreCase))
                    { ContentSourceComboBox.SelectedIndex = i; break; }
                }
            }
            finally { _suppressContentSearch = prev; }
            if (_contentInitialized) FillContentFilters();
            if (triggerSearch && _contentInitialized && !_suppressContentSearch)
            {
                _contentOffset = 0;
                _ = RunContentSearchAsync();
            }
        }

        private void ContentPrevButton_Click(object sender, RoutedEventArgs e)
        {
            _contentOffset = Math.Max(0, _contentOffset - ContentPageSize);
            _ = RunContentSearchAsync();
        }

        private void ContentNextButton_Click(object sender, RoutedEventArgs e)
        {
            _contentOffset += ContentPageSize;
            _ = RunContentSearchAsync();
        }

        private async Task RunContentSearchAsync()
        {
            var token = ++_contentSearchToken;
            _contentItems.Clear();
            var instance = GetContentTargetInstance();
            var sort = (ContentSortComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "relevance";
            if (_contentSource == "horizon")
            {
                try
                {
                    ContentInfoText.Text = LocalizationManager.GetString("CONTENT_SEARCHING_HORIZON", "Searching Horizon Marketplace...");
                    var (hits, total) = await HorizonClient.SearchAsync(ContentSearchBox.Text, _contentType, sort, _contentOffset, ContentPageSize,
                        category: FilterValue(ContentCategoryComboBox), kind: _contentType == "mod" ? FilterValue(ContentKindComboBox) : "");
                    var ratings = await HorizonClient.GetRatingsAsync();
                    if (token != _contentSearchToken) return;
                    _contentTotal = total;
                    foreach (var hit in hits)
                    {
                        var authorStr = hit.Authors.Count > 0 ? string.Join(", ", hit.Authors.Take(2)) : (hit.Owners.FirstOrDefault() ?? "");
                        var ratingPart = ratings.TryGetValue(hit.Id, out var r) && r.Count > 0 ? $"  |  {r.Average:F1}/5 ({r.Count})" : "";
                        var catPart = hit.Categories.Count > 0 ? $"  |  {string.Join(", ", hit.Categories.Take(4))}" : (hit.Tags.Count > 0 ? $"  |  {string.Join(", ", hit.Tags.Take(4))}" : "");
                        var vm = new ContentItemVm
                        {
                            Title = hit.Name,
                            Author = string.IsNullOrEmpty(authorStr) ? "" : LocalizationManager.T("CONTENT_BY", "by {author}", ("author", authorStr)),
                            Description = string.IsNullOrWhiteSpace(hit.Summary) ? hit.Description : hit.Summary,
                            Meta = $"{LocalizationManager.T("CONTENT_DOWNLOADS", "{count} downloads", ("count", hit.Downloads.ToString("N0")))}{ratingPart}{catPart}",
                            Slug = hit.Id,
                            ProjectType = _contentType,
                            Source = "horizon",
                            IconUrl = hit.Icon,
                            DetailsLabel = LocalizationManager.GetString("CONTENT_DETAILS", "Details"),
                            InstallLabel = LocalizationManager.GetString("CONTENT_INSTALL", "Install")
                        };
                        _contentItems.Add(vm);
                        _ = LoadContentIconAsync(vm, hit.Icon);
                    }
                    ContentInfoText.Text = total == 0
                        ? LocalizationManager.GetString("CONTENT_NO_RESULTS", "No results.")
                        : LocalizationManager.T("CONTENT_RESULTS", "{count} results", ("count", total.ToString("N0"))) + $" (Horizon {HorizonClient.DefaultGameVersion})";
                }
                catch (Exception ex)
                { if (token == _contentSearchToken) ContentInfoText.Text = $"{LocalizationManager.GetString("CONTENT_SEARCH_FAILED", "Search failed:")} {ex.Message}"; }
                UpdateContentPaging();
                return;
            }
            if (_contentType == "mod" && instance != null && IsVanillaInstance(instance))
            {
                ContentInfoText.Text = LocalizationManager.GetString("CONTENT_VANILLA_BLOCKED", "This profile is vanilla - mods need Fabric/Forge/Quilt/NeoForge or the OptiFine loader.");
                _contentTotal = 0;
                UpdateContentPaging();
                return;
            }
            try
            {
                ContentInfoText.Text = _contentSource == "curseforge"
                    ? LocalizationManager.GetString("CONTENT_SEARCHING_CURSEFORGE", "Searching CurseForge...")
                    : LocalizationManager.GetString("CONTENT_SEARCHING", "Searching Modrinth...");
                var (targetVersion, targetLoader) = GetContentTargetSetup(instance);
                var mcVersion = ContentVersionFilter(targetVersion);
                var loader = ContentLoaderFilter(targetLoader);
                var category = FilterValue(ContentCategoryComboBox);
                var source = _contentSource;
                var result = source == "curseforge"
                    ? await CurseForgeClient.SearchAsync(ContentSearchBox.Text, _contentType, mcVersion, loader, sort, _contentOffset, ContentPageSize, category)
                    : await ModrinthClient.SearchAsync(ContentSearchBox.Text, _contentType, mcVersion, loader, sort, _contentOffset, ContentPageSize, category);
                if (token != _contentSearchToken) return;
                _contentTotal = result.TotalHits;
                foreach (var hit in result.Hits)
                {
                    var vm = new ContentItemVm
                    {
                        Title = hit.Title,
                        Author = string.IsNullOrEmpty(hit.Author) ? "" : LocalizationManager.T("CONTENT_BY", "by {author}", ("author", hit.Author)),
                        Description = hit.Description,
                        Meta = $"{LocalizationManager.T("CONTENT_DOWNLOADS", "{count} downloads", ("count", hit.Downloads.ToString("N0")))}  |  {string.Join(", ", hit.Categories.Take(4))}",
                        Slug = source == "curseforge" || string.IsNullOrEmpty(hit.Slug) ? hit.ProjectId : hit.Slug,
                        ProjectType = _contentType,
                        Source = source,
                        IconUrl = hit.IconUrl,
                        DetailsLabel = LocalizationManager.GetString("CONTENT_DETAILS", "Details"),
                        InstallLabel = LocalizationManager.GetString("CONTENT_INSTALL", "Install")
                    };
                    _contentItems.Add(vm);
                    _ = LoadContentIconAsync(vm, hit.IconUrl);
                }
                ContentInfoText.Text = result.TotalHits == 0
                    ? LocalizationManager.GetString("CONTENT_NO_RESULTS", "No results.")
                    : LocalizationManager.T("CONTENT_RESULTS", "{count} results", ("count", result.TotalHits.ToString("N0"))) + (mcVersion != null ? $" ({mcVersion}{(loader != null ? $", {loader}" : "")})" : "");
            }
            catch (Exception ex)
            {
                if (token != _contentSearchToken) return;
                ContentInfoText.Text = $"{LocalizationManager.GetString("CONTENT_SEARCH_FAILED", "Search failed:")} {ex.Message}";
            }
            UpdateContentPaging();
        }

        private async Task LoadContentIconAsync(ContentItemVm vm, string? iconUrl)
        {
            var bytes = await ModrinthClient.GetIconAsync(iconUrl);
            if (bytes == null) return;
            var decoded = Rendering.SkinTextureLoader.DecodeToBgra(bytes);
            if (decoded == null) return;
            var (bgra, w, h) = decoded.Value;
            await Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    var wb = new WriteableBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
                    wb.WritePixels(new Int32Rect(0, 0, w, h), bgra, w * 4, 0);
                    wb.Freeze();
                    vm.Icon = wb;
                }
                catch { }
            });
        }

        private void UpdateContentPaging()
        {
            ContentPrevButton.IsEnabled = _contentOffset > 0;
            ContentNextButton.IsEnabled = _contentOffset + ContentPageSize < _contentTotal;
            ContentPageText.Text = LocalizationManager.T("QT_PAGE", "Page {page} / {pages}",
                ("page", _contentOffset / ContentPageSize + 1), ("pages", Math.Max(1, (_contentTotal + ContentPageSize - 1) / ContentPageSize)));
        }


        private void RefreshInstancesAfterModpackInstall()
        {
            _suppressContentSearch = true;
            try
            {
                RefreshContentInstances();
                LoadGameProfiles();
            }
            catch { }
            finally { _suppressContentSearch = false; }
        }
        private void ContentDetailsButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not ContentItemVm vm) return;
            try
            {
                var instance = GetContentTargetInstance() ?? SelectedInstance();
                var (targetVersion, targetLoader) = GetContentTargetSetup(instance);
                string baseDir = instance?.MinecraftDir ?? PlatformPaths.GetMinecraftDir();
                bool isHorizon = vm.Source == "horizon" || instance is { IsHorizon: true };
                string installPath = vm.ProjectType switch
                {
                    "mod" => instance?.ModsDir ?? Path.Combine(baseDir, isHorizon ? "horizon-mods" : "mods"),
                    "resourcepack" => instance?.ResourcePacksDir ?? Path.Combine(baseDir, "resourcepacks"),
                    "shader" => instance?.ShaderPacksDir ?? Path.Combine(baseDir, "shaderpacks"),
                    "modpack" => "",
                    _ => Path.Combine(baseDir, "datapacks")
                };
                var win = new ModDetailsWindow(vm.Slug, vm.Title, vm.Description, vm.IconUrl, vm.ProjectType,
                    installPath, targetVersion ?? "", vm.ProjectType == "mod" ? targetLoader ?? "" : "", vm.Source)
                { Owner = this };
                win.ShowDialog();
                LoadMods();
                LoadResourcePacks();
                LoadShaderPacks();
            }
            catch (Exception ex)
            { ContentInfoText.Text = $"{LocalizationManager.GetString("CONTENT_DETAILS_FAILED", "Could not open details:")} {ex.Message}"; }
        }
        private async Task InstallHorizonModpackAsync(ContentItemVm vm)
        {
            ContentInfoText.Text = LocalizationManager.T("CONTENT_DOWNLOADING_PACK", "Downloading modpack {title}...", ("title", vm.Title));
            var tempDir = Path.Combine(Path.GetTempPath(), "OrangLauncher", "modpacks");
            var hpack = await HorizonClient.InstallProjectAsync(vm.Slug, tempDir);
            if (string.IsNullOrEmpty(hpack) || !File.Exists(hpack))
            {
                vm.InstallLabel = LocalizationManager.GetString("CONTENT_NO_FILE", "No file");
                ContentInfoText.Text = LocalizationManager.T("CONTENT_NO_MRPACK", "No {ext} file found for {title}.", ("ext", ".hpack"), ("title", vm.Title));
                return;
            }
            ContentInfoText.Text = LocalizationManager.T("CONTENT_INSTALLING_PACK", "Installing modpack {title}...", ("title", vm.Title));
            var importer = new ModpackImporter();
            importer.Log += AppendLog;
            var (success, message, _) = await Task.Run(() => importer.ImportHPackAsync(hpack));
            vm.InstallLabel = success
                ? LocalizationManager.GetString("CONTENT_INSTALLED", "Installed")
                : LocalizationManager.GetString("CONTENT_FAILED", "Failed");
            if (success) RefreshInstancesAfterModpackInstall();
            ContentInfoText.Text = message;
        }

        private async Task InstallModpackAsync(ContentItemVm vm)
        {
            ContentInfoText.Text = LocalizationManager.T("CONTENT_DOWNLOADING_PACK", "Downloading modpack {title}...", ("title", vm.Title));
            var tempDir = Path.Combine(Path.GetTempPath(), "OrangLauncher", "modpacks");
            var instance = GetContentTargetInstance();
            var (targetVersion, targetLoader) = GetContentTargetSetup(instance);
            var (version, loader) = (ContentVersionFilter(targetVersion), ContentLoaderFilter(targetLoader));
            bool curseForge = vm.Source == "curseforge";
            var pack = curseForge
                ? await CurseForgeClient.InstallAsync(vm.Slug, tempDir, version, loader)
                : await ModrinthClient.InstallAsync(vm.Slug, tempDir, version, loader);
            var ext = curseForge ? ".zip" : ".mrpack";
            if (pack == null || !pack.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
            {
                vm.InstallLabel = LocalizationManager.GetString("CONTENT_NO_FILE", "No file");
                ContentInfoText.Text = LocalizationManager.T("CONTENT_NO_MRPACK", "No {ext} file found for {title}.", ("ext", ext), ("title", vm.Title));
                return;
            }
            ContentInfoText.Text = LocalizationManager.T("CONTENT_INSTALLING_PACK", "Installing modpack {title}...", ("title", vm.Title));
            var importer = new ModpackImporter();
            importer.Log += AppendLog;
            var (success, message, _) = await Task.Run(() => curseForge ? importer.ImportCurseForgeAsync(pack) : importer.ImportMrPackAsync(pack));
            vm.InstallLabel = success
                ? LocalizationManager.GetString("CONTENT_INSTALLED", "Installed")
                : LocalizationManager.GetString("CONTENT_FAILED", "Failed");
            if (success) RefreshInstancesAfterModpackInstall();
            ContentInfoText.Text = message;
        }

        private async void ContentInstallButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not ContentItemVm vm) return;
            var instance = GetContentTargetInstance() ?? SelectedInstance();
            vm.InstallLabel = "...";
            try
            {
                if (vm.Source == "horizon")
                {
                    if (vm.ProjectType == "modpack") { await InstallHorizonModpackAsync(vm); return; }
                    string hBaseDir = instance?.MinecraftDir ?? PlatformPaths.GetMinecraftDir();
                    string hDestDir = vm.ProjectType switch
                    {
                        "mod" => instance?.ModsDir ?? Path.Combine(hBaseDir, "horizon-mods"),
                        "resourcepack" => instance?.ResourcePacksDir ?? Path.Combine(hBaseDir, "resourcepacks"),
                        "shader" => instance?.ShaderPacksDir ?? Path.Combine(hBaseDir, "shaderpacks"),
                        _ => Path.Combine(hBaseDir, "datapacks")
                    };
                    var hInstalled = await HorizonClient.InstallProjectAsync(vm.Slug, hDestDir, hBaseDir);
                    vm.InstallLabel = !string.IsNullOrEmpty(hInstalled) ? LocalizationManager.GetString("CONTENT_INSTALLED", "Installed") : LocalizationManager.GetString("CONTENT_NO_FILE", "No file");
                    ContentInfoText.Text = !string.IsNullOrEmpty(hInstalled)
                        ? LocalizationManager.T("CONTENT_INSTALLED_TO", "Installed {file} to {dir}", ("file", Path.GetFileName(hInstalled)), ("dir", hDestDir))
                        : LocalizationManager.T("CONTENT_NO_COMPATIBLE", "No compatible file of {title} for {version}", ("title", vm.Title), ("version", HorizonClient.DefaultGameVersion));
                    if (!string.IsNullOrEmpty(hInstalled))
                    {
                        LoadMods();
                        LoadResourcePacks();
                        LoadShaderPacks();
                    }
                    return;
                }
                if (vm.ProjectType == "modpack") { await InstallModpackAsync(vm); return; }
                if (vm.ProjectType == "mod" && instance != null && IsVanillaInstance(instance))
                {
                    ContentInfoText.Text = LocalizationManager.GetString("CONTENT_VANILLA_BLOCKED", "Vanilla profiles cannot use mods.");
                    vm.InstallLabel = LocalizationManager.GetString("CONTENT_INSTALL", "Install");
                    return;
                }
                string baseDir = instance?.MinecraftDir ?? PlatformPaths.GetMinecraftDir();
                string destDir = vm.ProjectType switch
                {
                    "mod" => instance?.ModsDir ?? Path.Combine(baseDir, "mods"),
                    "resourcepack" => instance?.ResourcePacksDir ?? Path.Combine(baseDir, "resourcepacks"),
                    "shader" => instance?.ShaderPacksDir ?? Path.Combine(baseDir, "shaderpacks"),
                    _ => Path.Combine(baseDir, "datapacks")
                };
                var (targetVersion, targetLoader) = GetContentTargetSetup(instance);
                targetVersion = ContentVersionFilter(targetVersion);
                var loader = vm.ProjectType == "mod" ? ContentLoaderFilter(targetLoader) : null;
                var installed = vm.Source == "curseforge"
                    ? await CurseForgeClient.InstallAsync(vm.Slug, destDir, targetVersion, loader)
                    : await ModrinthClient.InstallAsync(vm.Slug, destDir, targetVersion, loader);
                vm.InstallLabel = installed != null ? LocalizationManager.GetString("CONTENT_INSTALLED", "Installed") : LocalizationManager.GetString("CONTENT_NO_FILE", "No file");
                ContentInfoText.Text = installed != null
                    ? LocalizationManager.T("CONTENT_INSTALLED_TO", "Installed {file} to {dir}", ("file", Path.GetFileName(installed)), ("dir", destDir))
                    : LocalizationManager.T("CONTENT_NO_COMPATIBLE", "No compatible file of {title} for {version}", ("title", vm.Title), ("version", (targetVersion ?? "") + (loader != null ? $" ({loader})" : "")));
                if (installed != null)
                { LoadMods(); LoadResourcePacks(); LoadShaderPacks(); }
            }
            catch (Exception ex)
            {
                vm.InstallLabel = LocalizationManager.GetString("CONTENT_FAILED", "Failed");
                ContentInfoText.Text = LocalizationManager.T("CONTENT_INSTALL_FAILED", "Install failed: {error}", ("error", ex.Message));
}   }   }   }