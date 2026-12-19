using MudBlazor;

namespace AutoMAUI.Client.Shared.Theming;

/// <summary>
/// Creates the shared MudBlazor theme definition for AutoMAUI across light and dark modes.
/// </summary>
public static class AutoMauiTheme
{
    /// <summary>
    /// Creates a configured <see cref="MudTheme"/> instance with AutoMAUI palettes, typography, and layout defaults.
    /// </summary>
    /// <returns>The configured <see cref="MudTheme"/>.</returns>
    public static MudTheme Create() => new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#3B5BDB",
            PrimaryDarken = "#2F49B8",
            PrimaryLighten = "#5C7CFA",
            Secondary = "#0CA678",
            Tertiary = "#7048E8",
            Info = "#1C7ED6",
            Success = "#2F9E44",
            Warning = "#E8590C",
            Error = "#E03131",
            AppbarBackground = "#FFFFFF",
            AppbarText = "#1A1F36",
            Background = "#F8F9FC",
            Surface = "#FFFFFF",
            DrawerBackground = "#FFFFFF",
            DrawerText = "#2B3044",
            DrawerIcon = "#4F566B",
            TextPrimary = "#1A1F36",
            TextSecondary = "#525F7F",
            LinesDefault = "#E3E8EE",
            Divider = "#E3E8EE"
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#748FFC",
            PrimaryDarken = "#5C7CFA",
            PrimaryLighten = "#91A7FF",
            Secondary = "#20C997",
            Tertiary = "#9775FA",
            Info = "#4DABF7",
            Success = "#51CF66",
            Warning = "#FF922B",
            Error = "#FF6B6B",
            AppbarBackground = "#141824",
            AppbarText = "#F1F5F9",
            Background = "#0F121B",
            Surface = "#171C2B",
            DrawerBackground = "#141824",
            DrawerText = "#E2E8F0",
            DrawerIcon = "#94A3B8",
            TextPrimary = "#F1F5F9",
            TextSecondary = "#94A3B8",
            LinesDefault = "#273043",
            Divider = "#273043"
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px",
            DrawerWidthLeft = "260px",
            AppbarHeight = "64px"
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Segoe UI", "Inter", "Roboto", "Helvetica Neue", "Arial", "sans-serif"]
            },
            H4 = new H4Typography
            {
                FontWeight = "600",
                LetterSpacing = "-0.015em"
            },
            H5 = new H5Typography
            {
                FontWeight = "600"
            },
            H6 = new H6Typography
            {
                FontWeight = "600"
            }
        }
    };
}
