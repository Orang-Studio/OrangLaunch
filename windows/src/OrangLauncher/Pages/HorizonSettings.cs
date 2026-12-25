using System.Windows;
using System.Windows.Controls;
using OrangLauncher.Managers;
using OrangLauncher.Models;
using static OrangLauncher.UiKit;
namespace OrangLauncher.Pages
{
    public class HorizonSettings
    {
        private const string GraphicsFile = "horizon-graphics.txt", ExtrasFile = "horizon-extras.txt", ModsFile = "horizon-mods.txt";
        private const string MemoryCapKey = "wasm.memory_cap_mib";
        private const int MaxMemoryCap = 4096;
        private readonly Dictionary<string, ComboBox> _choices = new();
        private readonly Dictionary<string, CheckBox> _graphicsToggles = new(), _extrasToggles = new();
        private readonly TextBox _client = TextBox(), _prepare = TextBox(), _world = TextBox("", "MyWorld"), _memoryCap = TextBox("", "4096");
        private readonly CheckBox _developer;
        public Border Graphics { get; }
        public Border Extras { get; }
        public Border Runtime { get; }
        public HorizonSettings()
        {
            Graphics = Card(T("QT_HORIZON_GFX_CARD", "Horizon Graphics (horizon-graphics.txt)"), out var body);
            var form = Form();
            string off = T("QT_HORIZON_OFF", "Off"), on = T("QT_HORIZON_ON", "On"), auto = T("QT_HORIZON_AUTO", "Auto");
            var offOnAuto = new[] { ("false", off), ("true", on), ("auto", auto) };
            var culling = new[] { ("off", off), ("sync", T("QT_HORIZON_SYNC", "Synchronous")), ("async", T("QT_HORIZON_ASYNC", "Asynchronous")) };
            Choice(form, "preset", T("QT_HORIZON_PRESET", "Graphics preset"),
                ("custom", T("QT_HORIZON_PRESET_CUSTOM", "Custom")), ("full_performance", T("QT_HORIZON_PRESET_FULL_PERF", "Full Performance")),
                ("performance", T("QT_HORIZON_PRESET_PERF", "Performance")), ("balanced", T("QT_HORIZON_PRESET_BALANCED", "Balanced")),
                ("quality", T("QT_HORIZON_PRESET_QUALITY", "Quality")), ("ultra", T("QT_HORIZON_PRESET_ULTRA", "Ultra")));
            Choice(form, "graphicsApi", T("QT_HORIZON_GFX_API", "Graphics API"), ("auto", auto), ("vulkan", "Vulkan"), ("dx12", "DirectX 12"), ("opengl", "OpenGL"));
            Choice(form, "presentMode", T("QT_HORIZON_PRESENT_MODE", "Present mode"),
                ("auto", T("QT_HORIZON_PRESENT_AUTO", "Auto (VSync)")), ("fifo", "FIFO"), ("mailbox", "Mailbox"), ("immediate", "Immediate"));
            Choice(form, "hdr", T("QT_HORIZON_HDR", "HDR"), offOnAuto);
            Choice(form, "gpuCulling", T("QT_HORIZON_GPU_CULL", "GPU culling"), offOnAuto);
            Choice(form, "entityCulling", T("QT_HORIZON_ENTITY_CULL", "Entity culling"), culling);
            Choice(form, "particleCulling", T("QT_HORIZON_PARTICLE_CULL", "Particle culling"), culling);
            Choice(form, "lodDistance", T("QT_HORIZON_LOD_DIST", "LOD distance"),
                new[] { 0, 16, 32, 64, 128, 256, 512, 1024 }.Select(n => (n.ToString(), n == 0 ? off : n.ToString())).ToArray());
            Choice(form, "workers", T("QT_HORIZON_WORKERS", "Worker threads"),
                Enumerable.Range(0, Environment.ProcessorCount + 1).Select(n => (n.ToString(), n == 0 ? auto : n.ToString())).ToArray());
            body.Children.Add(form);
            Toggle(body, _graphicsToggles, "parallelTick", T("QT_HORIZON_PARALLEL_TICK", "Parallel tick"), T("QT_HORIZON_PARALLEL_TICK_DESC", "Spread chunk ticking across worker threads."));
            Toggle(body, _graphicsToggles, "batteryMode", T("QT_HORIZON_BATTERY_MODE", "Battery mode"), T("QT_HORIZON_BATTERY_MODE_DESC", "Halves background thread pools and caps frame rate to save power."));
            Toggle(body, _graphicsToggles, "overlay", T("QT_HORIZON_PERF_OVERLAY", "Performance overlay"), T("QT_HORIZON_PERF_OVERLAY_DESC", "Shows FPS, frame/CPU/GPU times, and frame-time graph."));

            Extras = Card(T("QT_HORIZON_EXTRAS_CARD", "Horizon Extras (horizon-extras.txt)"), out body);
            Toggle(body, _extrasToggles, "dynamicLights", T("QT_HORIZON_DYNAMIC_LIGHTS", "Dynamic lights"), T("QT_HORIZON_DYNAMIC_LIGHTS_DESC", "Held torches, glowing items, and burning entities light up nearby blocks."));
            Toggle(body, _extrasToggles, "fullbright", T("QT_HORIZON_FULLBRIGHT", "Fullbright"), T("QT_HORIZON_FULLBRIGHT_DESC", "Maximum lightmap brightness in singleplayer and hosted worlds."));
            Toggle(body, _extrasToggles, "autoReconnect", T("QT_HORIZON_AUTO_RECONNECT", "Auto-reconnect"), T("QT_HORIZON_AUTO_RECONNECT_DESC", "Automatically retry after unexpected multiplayer disconnects."));
            Toggle(body, _extrasToggles, "mouseTweaks", T("QT_HORIZON_MOUSE_TWEAKS", "Mouse Tweaks controls"), T("QT_HORIZON_MOUSE_TWEAKS_DESC", "Drag and scroll-wheel item movement in inventories and chests."));
            Toggle(body, _extrasToggles, "sort", T("QT_HORIZON_INV_SORT", "Inventory sorting"), T("QT_HORIZON_INV_SORT_DESC", "Adds sort buttons to chests and inventories."));
            Toggle(body, _extrasToggles, "chatAnimation", T("QT_HORIZON_CHAT_ANIM", "Smooth chat"), T("QT_HORIZON_CHAT_ANIM_DESC", "Slide and fade in new chat lines."));
            Toggle(body, _extrasToggles, "pregen", T("QT_HORIZON_PREGEN", "Chunk pregeneration (/pregen)"), T("QT_HORIZON_PREGEN_DESC", "Enables the /pregen command in singleplayer and LAN worlds."));
            Toggle(body, _extrasToggles, "splitscreen", T("QT_HORIZON_SPLITSCREEN", "Splitscreen"), T("QT_HORIZON_SPLITSCREEN_DESC", "Allow local controllers to join singleplayer and LAN sessions."));
            Toggle(body, _extrasToggles, "ownNameTag", T("QT_HORIZON_OWN_NAMETAG", "Own name tag"), T("QT_HORIZON_OWN_NAMETAG_DESC", "Show your own name tag above your head in third person."));
            Toggle(body, _extrasToggles, "hideBlockParticles", T("QT_HORIZON_HIDE_BREAK", "Hide block-break particles"), T("QT_HORIZON_HIDE_BREAK_DESC", "Hides debris particles when mining blocks."));

            Runtime = Card(T("QT_HORIZON_RUNTIME_CARD", "Horizon Runtime"), out body);
            body.Children.Add(FormRow(T("QT_HORIZON_CUSTOM_CLIENT", "Custom horizon-client binary (optional)"), Browse(_client)));
            body.Children.Add(FormRow(T("QT_HORIZON_CUSTOM_PREPARE", "Custom horizon-prepare binary (optional)"), Browse(_prepare)));
            body.Children.Add(FormRow(T("QT_HORIZON_WASM_CAP", "WASM mod memory cap"), _memoryCap, T("QT_HORIZON_WASM_CAP_HINT", "Writes wasm.memory_cap_mib in horizon-mods.txt (max 4096 MiB).")));
            body.Children.Add(FormRow(T("QT_HORIZON_QUICK_WORLD", "Quick Play singleplayer world (optional)"), _world,
                T("QT_HORIZON_QUICK_WORLD_HINT", "Folder name inside saves/ to open directly on start (--quickPlaySingleplayer).")));
            body.Children.Add(ToggleRow(T("QT_HORIZON_DEV_SP", "Developer single-player mode"),
                T("QT_HORIZON_DEV_SP_DESC", "Passes --developer-single-player when supported by an unsigned developer build."), false, null, out _developer));
        }
        private void Choice(Grid form, string key, string label, params (string Value, string Label)[] options)
        {
            var combo = Combo(220);
            foreach (var (value, text) in options) combo.Items.Add(Item(text, value));
            _choices[key] = combo;
            FormAdd(form, label, combo);
        }
        private static void Toggle(StackPanel body, Dictionary<string, CheckBox> toggles, string key, string title, string description)
        {
            body.Children.Add(ToggleRow(title, description, false, null, out var toggle));
            toggles[key] = toggle;
        }
        private static FrameworkElement Browse(TextBox box) => BrowseRow(box, () => PickFile("", $"{Filter(("Horizon", "*.exe"))}|{AllFiles}"));
        public void Show(bool visible) => Graphics.Visibility = Extras.Visibility = Runtime.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        public void LoadGraphics(MinecraftInstance instance)
        {
            var graphics = HorizonClient.ReadKeyValues(Path.Combine(instance.MinecraftDir, GraphicsFile));
            // old builds stored a plain yes or no here
            if (graphics.TryGetValue("entityCulling", out var culling))
                graphics["entityCulling"] = culling switch { "true" => "sync", "false" => "off", _ => culling };
            foreach (var (key, combo) in _choices)
            {
                var value = graphics.TryGetValue(key, out var saved) ? saved : "";
                if (value.Length > 0 && combo.Items.OfType<ComboBoxItem>().All(i => (string)i.Tag != value)) combo.Items.Add(Item(value, value));
                combo.SelectedIndex = 0;
                if (value.Length > 0) SelectTag(combo, value);
            }
            foreach (var (key, toggle) in _graphicsToggles) toggle.IsChecked = graphics.TryGetValue(key, out var v) && v == "true";
            var extras = HorizonClient.ReadKeyValues(Path.Combine(instance.MinecraftDir, ExtrasFile));
            foreach (var (key, toggle) in _extrasToggles) toggle.IsChecked = extras.TryGetValue(key, out var v) && v == "true";
        }
        public void SaveGraphics(MinecraftInstance instance)
        {
            var graphics = _choices.ToDictionary(c => c.Key, c => SelectedTag(c.Value) as string ?? "");
            foreach (var (key, toggle) in _graphicsToggles) graphics[key] = toggle.IsChecked == true ? "true" : "false";
            HorizonClient.WriteKeyValues(Path.Combine(instance.MinecraftDir, GraphicsFile), graphics);
            HorizonClient.WriteKeyValues(Path.Combine(instance.MinecraftDir, ExtrasFile),
                _extrasToggles.ToDictionary(t => t.Key, t => t.Value.IsChecked == true ? "true" : "false"));
        }
        public void LoadRuntime(MinecraftInstance instance)
        {
            var options = instance.Options;
            _client.Text = options.HorizonClientPath;
            _prepare.Text = options.HorizonPreparePath;
            _world.Text = options.HorizonQuickWorld;
            _developer.IsChecked = options.HorizonDevSp;
            var mods = HorizonClient.ReadKeyValues(Path.Combine(instance.MinecraftDir, ModsFile));
            _memoryCap.Text = mods.TryGetValue(MemoryCapKey, out var cap) ? cap : "";
        }
        public void SaveRuntime(MinecraftInstance instance)
        {
            var options = instance.Options;
            options.HorizonClientPath = _client.Text.Trim();
            options.HorizonPreparePath = _prepare.Text.Trim();
            options.HorizonQuickWorld = _world.Text.Trim();
            options.HorizonDevSp = _developer.IsChecked == true;
            if (!int.TryParse(_memoryCap.Text.Trim(), out var cap)) return;
            _memoryCap.Text = Math.Clamp(cap, 64, MaxMemoryCap).ToString();
            HorizonClient.WriteKeyValues(Path.Combine(instance.MinecraftDir, ModsFile), new Dictionary<string, string> { [MemoryCapKey] = _memoryCap.Text });
        }
    }
}
