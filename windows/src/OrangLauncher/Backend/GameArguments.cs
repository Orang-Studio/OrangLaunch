using System.Text;
using OrangLauncher.Models;
namespace OrangLauncher.Backend
{
    public static class GameArguments
    {
        public static List<string> SplitArgs(string? text)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;
            var sb = new StringBuilder();
            char quote = '\0';
            bool any = false;
            foreach (var c in text)
            {
                if (quote != '\0')
                { if (c == quote) quote = '\0'; else sb.Append(c); }
                else if (c == '"' || c == '\'')
                { quote = c; any = true; }
                else if (char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0 || any) result.Add(sb.ToString()); sb.Clear(); any = false;
                }
                else sb.Append(c);
            }
            if (sb.Length > 0 || any) result.Add(sb.ToString());
            return result;
        }
        public static IEnumerable<string> LwjglArgs(InstanceOptions options)
        {
            if (Directory.Exists(options.LwjglFolder)) yield return $"-Dorg.lwjgl.librarypath={options.LwjglFolder}";
            if (File.Exists(options.GlfwPath)) yield return $"-Dorg.lwjgl.glfw.libname={options.GlfwPath}";
            if (File.Exists(options.OpenAlPath)) yield return $"-Dorg.lwjgl.openal.libname={options.OpenAlPath}";
        }
    }
}
