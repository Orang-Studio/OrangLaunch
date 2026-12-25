namespace Microsoft.Windows.Themes
{
    // the theme asks WPF for these, here they have the values of .NET 8
    public static class Switches
    {
        public static bool UseNetFx47CompatibleAccessibilityFeatures => false;
        public static bool UseNetFx472CompatibleAccessibilityFeatures => false;
        public static bool UseAdornerForTextboxSelectionRendering => true;
    }
}
