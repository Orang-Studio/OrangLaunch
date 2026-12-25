#if NETFRAMEWORK
using System.Reflection;
namespace OrangLauncher.Managers
{
    internal static class ControlTheme
    {
        private const string Aero2 = "PresentationFramework.Aero2";
        // Windows 7 draws buttons and fields in its own old way, the Windows 10 theme comes along inside the exe
        public static void UseWindows10()
        {
            if (!WindowsInfo.IsBefore8) return;
            AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            {
                if (new AssemblyName(e.Name).Name != Aero2) return null;
                using var stream = typeof(ControlTheme).Assembly.GetManifestResourceStream("Aero2.dll")!;
                var bytes = new byte[stream.Length];
                _ = stream.Read(bytes, 0, bytes.Length);
                return Assembly.Load(bytes);
            };
            // WPF keeps these three fields so that apps can pick a theme
            var wrapper = typeof(System.Windows.FrameworkElement).Assembly.GetType("MS.Win32.UxThemeWrapper");
            void Set(string field, object value) => wrapper?.GetField(field, BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, value);
            Set("_isActive", true);
            Set("_themeColor", "NormalColor");
            Set("_themeName", "Aero2");
        }
    }
}
#endif
