#if NETFRAMEWORK
using System.Reflection;
namespace OrangLauncher.Managers
{
    internal static class ControlTheme
    {
        // Windows 7 draws buttons and fields in its own old way, the Windows 10 theme comes along inside the exe
        public static void UseWindows10()
        {
            if (!WindowsInfo.IsBefore8) return;
            const BindingFlags hidden = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
            var wpf = typeof(System.Windows.FrameworkElement).Assembly;
            var slot = wpf.GetType("System.Windows.SystemResources")?.GetMethod("EnsureDictionarySlot", hidden)?.Invoke(null, [wpf]);
            FieldInfo? Field(string name) => slot?.GetType().GetField(name, hidden);
            if (Field("_assembly") is not { } assembly || Field("_assemblyName") is not { } name || Field("_themedLocation") is not { } location) return;
            using var stream = typeof(ControlTheme).Assembly.GetManifestResourceStream("Aero2.dll")!;
            var bytes = new byte[stream.Length];
            _ = stream.Read(bytes, 0, bytes.Length);
            // WPF then reads its theme from this file, there it only finds the one it falls back to
            assembly.SetValue(slot, Assembly.Load(bytes));
            name.SetValue(slot, "Aero2");
            location.SetValue(slot, System.Windows.ResourceDictionaryLocation.SourceAssembly);
        }
    }
}
#endif
