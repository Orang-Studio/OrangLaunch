using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Net.Http;
using System.IO;
using System.Text.Json;
using System.Diagnostics;
namespace OrangLauncher
{
    public class ProjectVersion
    {
        public string? Name { get; set; }
        public string? VersionNumber { get; set; }
        public string? GameVersions { get; set; }
        public string? Loaders { get; set; }
        public string? DatePublished { get; set; }
        public string? Changelog { get; set; }
        public string? DownloadUrl { get; set; }
        public string? FileName { get; set; }
        public string? VersionId { get; set; }
        public Managers.ModrinthVersionFile? File { get; set; }
    }
    public partial class ModDetailsWindow : Window
    {
        private readonly string _projectId;
        private readonly string _projectType;
        private readonly string _installPath;
        private readonly string _gameVersion;
        private readonly string _modLoader;
        private readonly string _source;
        private string _projectSlug;
        private string? _projectBody;
        private readonly List<ProjectVersion> _versions = [];
        public ModDetailsWindow(string projectId, string title, string description, string? iconUrl, string projectType,
            string installPath = "", string gameVersion = "", string modLoader = "", string source = "modrinth")
        {
            InitializeComponent();
            OlChrome.Apply(this);
            Managers.WebView2Helper.Prepare(AboutWebView);
            _projectId = projectId;
            _projectSlug = projectId;
            _projectType = projectType;
            _installPath = installPath;
            _gameVersion = gameVersion;
            _modLoader = modLoader;
            _source = string.IsNullOrWhiteSpace(source) ? "modrinth" : source.ToLowerInvariant();
            TitleText.Text = title;
            DescText.Text = description;
            LoadIconAsync(iconUrl);
            LoadProjectDetailsAsync();
            LoadVersionsAsync();
        }
        private async void LoadIconAsync(string? iconUrl)
        {
            if (string.IsNullOrEmpty(iconUrl)) return;
            try
            {
                using var client = new HttpClient(Managers.WebHandler.Create());
                client.DefaultRequestHeaders.Add("User-Agent", "OrangLauncher/1.0 (github.com/Orang-Studio/OrangLaunch)");
                var data = await client.GetByteArrayAsync(iconUrl);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = new MemoryStream(data);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                IconImage.Source = bitmap;
            }
            catch { }
        }
        private async void LoadProjectDetailsAsync()
        {
            try
            {
                if (_source == "horizon")
                {
                    var hProj = await Managers.HorizonClient.GetProjectAsync(_projectId);
                    if (hProj != null)
                    {
                        _projectSlug = hProj.Id;
                        var sb = new System.Text.StringBuilder();
                        if (!string.IsNullOrWhiteSpace(hProj.Description)) sb.AppendLine(hProj.Description);
                        else if (!string.IsNullOrWhiteSpace(hProj.Summary)) sb.AppendLine(hProj.Summary);
                        if (hProj.Authors.Count > 0) sb.AppendLine($"\n**Authors:** {string.Join(", ", hProj.Authors)}");
                        if (!string.IsNullOrWhiteSpace(hProj.License)) sb.AppendLine($"\n**License:** {hProj.License}");
                        if (!string.IsNullOrWhiteSpace(hProj.Source)) sb.AppendLine($"\n**Source:** [{hProj.Source}]({hProj.Source})");
                        var caps = hProj.Versions.FirstOrDefault()?.Capabilities;
                        if (caps is { Count: > 0 }) sb.AppendLine($"\n**Capabilities:** `{string.Join("`, `", caps)}`");
                        _projectBody = sb.ToString();
                        await RenderMarkdownAsync(_projectBody);
                    }
                    return;
                }
                if (_source == "curseforge")
                {
                    _projectSlug = (await Managers.CurseForgeClient.GetProjectAsync(_projectId))?.Slug ?? _projectId;
                    await RenderMarkdownAsync(await Managers.CurseForgeClient.GetDescriptionAsync(_projectId), true);
                    return;
                }
                using var client = new HttpClient();
                client.DefaultRequestHeaders.Add("User-Agent", "OrangLauncher/1.0 (github.com/Orang-Studio/OrangLaunch)");
                var response = await client.GetStringAsync($"https://api.modrinth.com/v2/project/{_projectId}");
                var project = JsonDocument.Parse(response);
                if (project.RootElement.TryGetProperty("body", out var body))
                {
                    _projectBody = body.GetString();
                    await RenderMarkdownAsync(_projectBody ?? "");
                }
                if (project.RootElement.TryGetProperty("slug", out var slug))
                {
                    _projectSlug = slug.GetString() ?? _projectId;
                }
            }
            catch (Exception ex)
            {
                AboutTextBlock.Text = Managers.LocalizationManager.T("MODDET_LOAD_FAILED", "Failed to load project details: {error}", ("error", ex.Message));
                AboutScrollViewer.Visibility = Visibility.Visible;
                AboutWebView.Visibility = Visibility.Collapsed;
            }
        }
        private async Task RenderMarkdownAsync(string markdown, bool isHtml = false)
        {
            try
            {
                await AboutWebView.EnsureCoreWebView2Async();
                var html = $@"<!DOCTYPE html>
<html>
<head>
    <meta charset='UTF-8'>
    <style>
        * {{ box-sizing: border-box; }}
        body {{ 
            font-family: 'Segoe UI', Tahoma, Geneva, Verdana, sans-serif;
            background-color: #0a0a0a;
            color: #e8e8e8;
            padding: 20px;
            margin: 0;
            line-height: 1.6;
            font-size: 14px;
        }}
        h1, h2, h3, h4, h5, h6 {{ 
            color: #ffffff;
            margin-top: 1.5em;
            margin-bottom: 0.5em;
            border-bottom: 1px solid #2a2a2a;
            padding-bottom: 0.3em;
        }}
        h1 {{ font-size: 1.8em; }}
        h2 {{ font-size: 1.5em; }}
        h3 {{ font-size: 1.3em; }}
        p {{ margin: 0.8em 0; }}
        a {{ color: #ff8c00; text-decoration: none; }}
        a:hover {{ text-decoration: underline; }}
        code {{ 
            background-color: #1a1a1a;
            padding: 2px 6px;
            border-radius: 4px;
            font-family: 'Consolas', monospace;
            font-size: 0.9em;
        }}
        pre {{ 
            background-color: #1a1a1a;
            padding: 15px;
            border-radius: 6px;
            overflow-x: auto;
        }}
        pre code {{ padding: 0; background: none; }}
        img {{ 
            max-width: 100%;
            height: auto;
            border-radius: 6px;
            margin: 10px 0;
        }}
        ul, ol {{ padding-left: 25px; margin: 0.8em 0; }}
        li {{ margin: 0.3em 0; }}
        blockquote {{ 
            border-left: 4px solid #ff8c00;
            margin: 1em 0;
            padding: 0.5em 1em;
            background-color: #1a1a1a;
            border-radius: 0 6px 6px 0;
        }}
        hr {{ border: none; border-top: 1px solid #2a2a2a; margin: 1.5em 0; }}
        table {{ border-collapse: collapse; width: 100%; margin: 1em 0; }}
        th, td {{ border: 1px solid #2a2a2a; padding: 8px 12px; text-align: left; }}
        th {{ background-color: #1a1a1a; }}
        details {{ margin: 0.5em 0; }}
        summary {{ cursor: pointer; font-weight: bold; }}
    </style>
</head>
<body>
{(isHtml ? markdown : ConvertMarkdownToHtml(markdown))}
</body>
</html>";
                AboutWebView.NavigateToString(html);
                AboutWebView.Visibility = Visibility.Visible;
                AboutScrollViewer.Visibility = Visibility.Collapsed;
            }
            catch
            {
                AboutTextBlock.Text = StripMarkdown(markdown);
                AboutScrollViewer.Visibility = Visibility.Visible;
                AboutWebView.Visibility = Visibility.Collapsed;
            }
        }
        private static string ConvertMarkdownToHtml(string markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return "";
            var html = markdown;
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^######\s+(.+)$", "<h6>$1</h6>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^#####\s+(.+)$", "<h5>$1</h5>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^####\s+(.+)$", "<h4>$1</h4>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^###\s+(.+)$", "<h3>$1</h3>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^##\s+(.+)$", "<h2>$1</h2>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"#\s+(.+)$", "<h1>$1</h1>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"!\[([^\]]*)\]\(([^)]+)\)", "<img src=\"$2\" alt=\"$1\" />");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"\[([^\]]+)\]\(([^)]+)\)", "<a href=\"$2\" target=\"_blank\">$1</a>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"\*\*\*(.+?)\*\*\*", "<strong><em>$1</em></strong>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"\*(.+?)\*", "<em>$1</em>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"__(.+?)__", "<strong>$1</strong>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"_(.+?)_", "<em>$1</em>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"`([^`]+)`", "<code>$1</code>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"```(\w*)\n([\s\S]*?)```", "<pre><code>$2</code></pre>");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^>\s+(.+)$", "<blockquote>$1</blockquote>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^---+$", "<hr/>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^\*\*\*+$", "<hr/>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^[\*\-]\s+(.+)$", "<li>$1</li>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"^\d+\.\s+(.+)$", "<li>$1</li>", System.Text.RegularExpressions.RegexOptions.Multiline);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"(<li>.*?</li>\n?)+", m => "<ul>" + m.Value + "</ul>");
            var lines = html.Split('\n');
            var result = new System.Text.StringBuilder();
            bool inParagraph = false;
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    if (inParagraph)
                    {result.Append("</p>");inParagraph = false;}
                    result.AppendLine();
                }
                else if (trimmed.StartsWith("<h") || trimmed.StartsWith("<ul") || trimmed.StartsWith("<ol") || 
                         trimmed.StartsWith("<pre") || trimmed.StartsWith("<blockquote") || trimmed.StartsWith("<hr"))
                {
                    if (inParagraph)
                    {result.Append("</p>"); inParagraph = false;}
                    result.AppendLine(line);
                }
                else
                {
                    if (!inParagraph)
                    {result.Append("<p>");inParagraph = true;}
                    result.Append(line + " ");
                }
            }
            if (inParagraph) result.Append("</p>");
            return result.ToString();
        }
        private async void LoadVersionsAsync()
        {
            try
            {
                if (_source == "horizon")
                {
                    var hProj = await Managers.HorizonClient.GetProjectAsync(_projectId);
                    _versions.Clear();
                    if (hProj != null)
                    {
                        foreach (var hv in hProj.Versions)
                        {
                            _versions.Add(new ProjectVersion
                            {
                                Name = $"{hProj.Name} {hv.Version}",
                                VersionNumber = hv.Version,
                                GameVersions = string.IsNullOrWhiteSpace(hv.Game) ? Managers.HorizonClient.DefaultGameVersion : hv.Game,
                                Loaders = "horizon",
                                DatePublished = hv.Published,
                                Changelog = hv.Changelog,
                                VersionId = hv.Version,
                                DownloadUrl = hv.File.Url,
                                FileName = !string.IsNullOrWhiteSpace(hv.File.Name) ? hv.File.Name : $"{hProj.Id}.hmod"
                            });
                        }
                    }
                    VersionsListBox.ItemsSource = _versions;
                    if (_versions.Count > 0) ShowChangelog(_versions[0], switchTab: false);
                    return;
                }
                var target = _modLoader.ToLowerInvariant();
                if (target is "vanilla" or "none") target = "";
                var versions = _source == "curseforge"
                    ? await Managers.CurseForgeClient.GetFilesAsync(_projectId, _gameVersion, target)
                    : await Managers.ModrinthClient.GetVersionsAsync(_projectId, _gameVersion, target);
                _versions.Clear();
                foreach (var v in versions)
                    _versions.Add(new ProjectVersion
                    {
                        Name = v.Name,
                        VersionNumber = v.VersionNumber,
                        GameVersions = string.Join(", ", v.GameVersions.Count > 3 ? v.GameVersions.GetRange(0, 3).Concat([$"+{v.GameVersions.Count - 3} more"]) : v.GameVersions),
                        Loaders = string.Join(", ", v.Loaders),
                        DatePublished = v.DatePublished.ToString("MMM dd, yyyy"),
                        Changelog = v.Changelog,
                        VersionId = v.Id,
                        DownloadUrl = v.PrimaryFile?.Url,
                        FileName = v.PrimaryFile?.Filename,
                        File = v.PrimaryFile
                    });
                VersionsListBox.ItemsSource = _versions;
                if (_versions.Count > 0) ShowChangelog(_versions[0], switchTab: false);
            }
            catch (Exception ex)
            {
                OlMessageBox.Show(Managers.LocalizationManager.T("MODDET_VERSIONS_FAILED", "Failed to load versions: {error}", ("error", ex.Message)), Managers.LocalizationManager.GetString("ERROR", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        private void ShowChangelog(ProjectVersion version, bool switchTab)
        {
            ChangelogVersionText.Text = Managers.LocalizationManager.T("MODDET_VERSION", "Version {version}", ("version", version.VersionNumber));
            ChangelogDateText.Text = version.DatePublished;
            ChangelogTextBlock.Text = string.IsNullOrWhiteSpace(version.Changelog)
                ? Managers.LocalizationManager.GetString("MODDET_NO_CHANGELOG", "No changelog available.")
                : StripMarkdown(version.Changelog);
            if (switchTab) DetailsTabControl.SelectedIndex = 2;
        }
        private async void VersionsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (VersionsListBox.SelectedItem is not ProjectVersion version) return;
            if (_source == "curseforge" && version.Changelog == null)
            {
                try { version.Changelog = StripMarkdown(await Managers.CurseForgeClient.GetChangelogAsync(_projectId, version.VersionId ?? "")); }
                catch { }
                if (!ReferenceEquals(VersionsListBox.SelectedItem, version)) return;
            }
            ShowChangelog(version, switchTab: true);
        }
        internal static string StripMarkdown(string markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return "";
            var t = markdown.Replace("\r\n", "\n");
            string R(string input, string pat, string rep,
                System.Text.RegularExpressions.RegexOptions o = System.Text.RegularExpressions.RegexOptions.None) =>
                System.Text.RegularExpressions.Regex.Replace(input, pat, rep, o);
            const System.Text.RegularExpressions.RegexOptions M = System.Text.RegularExpressions.RegexOptions.Multiline;
            const System.Text.RegularExpressions.RegexOptions I = System.Text.RegularExpressions.RegexOptions.IgnoreCase;
            t = R(t, @"\[!\[[^\]]*\]\([^)]*\)\]\([^)]*\)", "");
            t = R(t, @"!\[[^\]]*\]\([^)]*\)", "");
            t = R(t, @"\[([^\]]+)\]\(([^)]+)\)", "$1");
            t = R(t, @"<img[^>]*>", "", I);
            t = R(t, @"<br\s*/?>", "\n", I);
            t = R(t, @"<[^>]+>", "");
            t = R(t, @"^#{1,6}\s*(.+)$", "$1", M);
            t = R(t, @"^>\s?", "", M);
            t = R(t, @"^[-*_]{3,}\s*$", "───", M);
            t = t.Replace("***", "").Replace("**", "").Replace("`", "");
            t = R(t, @"\n{3,}", "\n\n");
            return t.Trim();
        }
        private string PageUrl() => _source switch
        {
            "horizon" => $"https://playhorizon.dev/mods/{_projectSlug}",
            "curseforge" => Managers.CurseForgeClient.PageUrl(_projectType, _projectSlug),
            _ => $"https://modrinth.com/{_projectType}/{_projectSlug}"
        };
        private void CopyLinkButton_Click(object sender, RoutedEventArgs e)
        {
            var url = PageUrl();
            UiKit.SetClipboardText(url);
            CopyLinkButton.Content = Managers.LocalizationManager.GetString("MODDET_COPIED", "Copied!");
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            timer.Tick += (s, args) =>
            {
                CopyLinkButton.Content = Managers.LocalizationManager.GetString("MODDET_COPY_LINK", "Copy Link");
                timer.Stop();
            };
            timer.Start();
        }
        private void OpenInBrowserButton_Click(object sender, RoutedEventArgs e)
        {
            var url = PageUrl();
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }
        private async void InstallVersionButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ProjectVersion version)
            {
                if (string.IsNullOrEmpty(version.DownloadUrl) || string.IsNullOrEmpty(version.FileName))
                {
                    OlMessageBox.Show(Managers.LocalizationManager.GetString("MODDET_NO_DOWNLOAD", "No download available for this version."), Managers.LocalizationManager.GetString("ERROR", "Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                btn.IsEnabled = false;
                btn.Content = "...";
                try
                {
                    string basePath;
                    if (!string.IsNullOrEmpty(_installPath))
                    {
                        basePath = _installPath;
                    }
                    else
                    { basePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft", _source == "horizon" ? "horizon-mods" : "mods"); }
                    if (_source == "horizon")
                    {
                        var mcDir = Directory.GetParent(basePath)?.FullName;
                        var savedPath = await Managers.HorizonClient.InstallProjectAsync(_projectId, basePath, mcDir, version.VersionNumber);
                        OlMessageBox.Show(Managers.LocalizationManager.T("MODDET_INSTALLED", "Installed {file} successfully!", ("file", Path.GetFileName(savedPath))), Managers.LocalizationManager.GetString("CONTENT_INSTALLED", "Installed"), MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else if (_projectType == "modpack")
                    {
                        var pack = await Managers.ModrinthClient.DownloadAsync(version.File!, Path.Combine(Path.GetTempPath(), "OrangLauncher", "modpacks"));
                        var importer = new Managers.ModpackImporter();
                        var (ok, message, _) = await Task.Run(() => _source == "curseforge" ? importer.ImportCurseForgeAsync(pack) : importer.ImportMrPackAsync(pack));
                        if (!ok) throw new InvalidOperationException(message);
                        OlMessageBox.Show(message, Managers.LocalizationManager.GetString("CONTENT_INSTALLED", "Installed"), MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        await Managers.ModrinthClient.DownloadAsync(version.File!, basePath);
                        OlMessageBox.Show(Managers.LocalizationManager.T("MODDET_INSTALLED", "Installed {file} successfully!", ("file", version.FileName)), Managers.LocalizationManager.GetString("CONTENT_INSTALLED", "Installed"), MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    OlMessageBox.Show(Managers.LocalizationManager.T("CONTENT_INSTALL_FAILED", "Install failed: {error}", ("error", ex.Message)), Managers.LocalizationManager.GetString("ERROR", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    btn.Content = Managers.LocalizationManager.GetString("CONTENT_INSTALL", "Install");
                    btn.IsEnabled = true;
                }
            }
        }
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}