using Microsoft.Win32;
using TelemetryTamer.Interop;

namespace TelemetryTamer.UI;

/// <summary>
/// Colours, fonts and the dark-mode switches. Follows the Windows app mode (light or dark) and
/// falls back to system colours when a high-contrast theme is active.
/// </summary>
internal sealed unsafe class Theme : IDisposable
{
    public bool Dark { get; private set; }
    public bool HighContrast { get; private set; }

    // COLORREF values (0x00BBGGRR).
    public uint Window, Surface, SurfaceAlt, Text, TextDim, Accent, Border, Selection, SelectionText;
    public uint Ok, Warn, Bad, Neutral, OnStatus;

    public nint WindowBrush, SurfaceBrush, SelectionBrush, BorderBrush;

    public uint Dpi { get; private set; } = 96;
    public nint Font, FontBold, FontSmall, FontTitle, FontIcons, FontIconsLarge;

    private static bool s_darkApisReady;
    private static delegate* unmanaged[Stdcall]<nint, int, int> s_allowDarkForWindow;
    private static delegate* unmanaged[Stdcall]<int, int> s_setPreferredAppMode;
    private static delegate* unmanaged[Stdcall]<void> s_flushMenuThemes;

    public int Scale(int value) => (int)(((long)value * Dpi + 48) / 96);

    public void Refresh(uint dpi)
    {
        DisposeObjects();
        Dpi = dpi == 0 ? 96 : dpi;

        HighContrast = IsHighContrast();
        Dark = !HighContrast && AppsUseDarkTheme();

        if (HighContrast)
        {
            Window = Native.GetSysColor(Native.COLOR_WINDOW);
            Surface = Window;
            SurfaceAlt = Window;
            Text = Native.GetSysColor(Native.COLOR_WINDOWTEXT);
            TextDim = Text;
            Accent = Native.GetSysColor(Native.COLOR_HOTLIGHT);
            Border = Text;
            Selection = Native.GetSysColor(Native.COLOR_HIGHLIGHT);
            SelectionText = Native.GetSysColor(Native.COLOR_HIGHLIGHTTEXT);
            Ok = Warn = Bad = Neutral = Text;
            OnStatus = Window;
        }
        else if (Dark)
        {
            Window = Native.Rgb(0x20, 0x20, 0x20);
            Surface = Native.Rgb(0x2B, 0x2B, 0x2B);
            SurfaceAlt = Native.Rgb(0x26, 0x26, 0x26);
            Text = Native.Rgb(0xFF, 0xFF, 0xFF);
            TextDim = Native.Rgb(0xB4, 0xB4, 0xB4);
            Accent = Native.Rgb(0x60, 0xCD, 0xFF);
            Border = Native.Rgb(0x3D, 0x3D, 0x3D);
            Selection = Native.Rgb(0x3A, 0x3A, 0x3A);
            SelectionText = Text;
            Ok = Native.Rgb(0x6C, 0xCB, 0x5F);
            Warn = Native.Rgb(0xF5, 0xA5, 0x24);
            Bad = Native.Rgb(0xFF, 0x7B, 0x72);
            Neutral = Native.Rgb(0x8A, 0x8A, 0x8A);
            OnStatus = Native.Rgb(0x1A, 0x1A, 0x1A);
        }
        else
        {
            Window = Native.Rgb(0xF3, 0xF3, 0xF3);
            Surface = Native.Rgb(0xFF, 0xFF, 0xFF);
            SurfaceAlt = Native.Rgb(0xF9, 0xF9, 0xF9);
            Text = Native.Rgb(0x1B, 0x1B, 0x1B);
            TextDim = Native.Rgb(0x5E, 0x5E, 0x5E);
            Accent = Native.Rgb(0x00, 0x5F, 0xB8);
            Border = Native.Rgb(0xE0, 0xE0, 0xE0);
            Selection = Native.Rgb(0xE6, 0xEE, 0xF8);
            SelectionText = Text;
            Ok = Native.Rgb(0x1E, 0x8E, 0x3E);
            Warn = Native.Rgb(0xC2, 0x6A, 0x00);
            Bad = Native.Rgb(0xC4, 0x2B, 0x1C);
            Neutral = Native.Rgb(0x8A, 0x8A, 0x8A);
            OnStatus = Native.Rgb(0xFF, 0xFF, 0xFF);
        }

        WindowBrush = Native.CreateSolidBrush(Window);
        SurfaceBrush = Native.CreateSolidBrush(Surface);
        SelectionBrush = Native.CreateSolidBrush(Selection);
        BorderBrush = Native.CreateSolidBrush(Border);

        string face = Environment.OSVersion.Version.Build >= 22000 ? "Segoe UI Variable Text" : "Segoe UI";
        string display = Environment.OSVersion.Version.Build >= 22000 ? "Segoe UI Variable Display" : "Segoe UI";
        string icons = Environment.OSVersion.Version.Build >= 22000 ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

        Font = MakeFont(face, 14, Native.FW_NORMAL);
        FontBold = MakeFont(face, 14, Native.FW_SEMIBOLD);
        FontSmall = MakeFont(face, 12, Native.FW_NORMAL);
        FontTitle = MakeFont(display, 22, Native.FW_SEMIBOLD);
        FontIcons = MakeFont(icons, 16, Native.FW_NORMAL);
        FontIconsLarge = MakeFont(icons, 34, Native.FW_NORMAL);
    }

    private nint MakeFont(string face, int pixelsAt96, int weight) =>
        Native.CreateFontW(-Scale(pixelsAt96), 0, 0, 0, weight, 0, 0, 0, Native.DEFAULT_CHARSET, 0, 0, Native.CLEARTYPE_QUALITY, 0, face);

    private static bool AppsUseDarkTheme()
    {
        // For checking both looks without changing the Windows setting.
        string? forced = Environment.GetEnvironmentVariable("TELEMETRYTAMER_THEME");
        if (string.Equals(forced, "light", StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(forced, "dark", StringComparison.OrdinalIgnoreCase)) return true;

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static bool IsHighContrast()
    {
        var hc = new Native.HIGHCONTRASTW { Size = (uint)sizeof(Native.HIGHCONTRASTW) };
        return Native.SystemParametersInfoW(Native.SPI_GETHIGHCONTRAST, hc.Size, &hc, 0) && (hc.Flags & Native.HCF_HIGHCONTRASTON) != 0;
    }

    // ---- Dark mode for standard controls -----------------------------------------------------
    //
    // Windows has no documented way to give Win32 controls, scroll bars and popup menus a dark
    // appearance. Explorer and other Microsoft apps use three uxtheme exports that are only
    // available by ordinal; they have been stable since Windows 10 1903. Every call is optional:
    // if anything is missing the controls simply stay light.

    public static void InitializeDarkModeSupport()
    {
        if (s_darkApisReady) return;
        s_darkApisReady = true;
        try
        {
            if (Environment.OSVersion.Version.Build < 18362) return;
            nint ux = Native.LoadLibraryExW("uxtheme.dll", 0, 0x800 /* LOAD_LIBRARY_SEARCH_SYSTEM32 */);
            if (ux == 0) return;
            s_allowDarkForWindow = (delegate* unmanaged[Stdcall]<nint, int, int>)Native.GetProcAddress(ux, 133);
            s_setPreferredAppMode = (delegate* unmanaged[Stdcall]<int, int>)Native.GetProcAddress(ux, 135);
            s_flushMenuThemes = (delegate* unmanaged[Stdcall]<void>)Native.GetProcAddress(ux, 136);

            // 1 = AllowDark: menus and controls follow the system app mode.
            if (s_setPreferredAppMode != null) s_setPreferredAppMode(1);
            if (s_flushMenuThemes != null) s_flushMenuThemes();
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            s_allowDarkForWindow = null;
        }
    }

    /// <summary>Dark title bar for a top-level window.</summary>
    public void ApplyToFrame(nint hwnd)
    {
        if (s_allowDarkForWindow != null) s_allowDarkForWindow(hwnd, Dark ? 1 : 0);
        int dark = Dark ? 1 : 0;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
        if (s_flushMenuThemes != null) s_flushMenuThemes();
    }

    /// <summary>Dark scroll bars and button faces for a child control.</summary>
    public void ApplyToControl(nint hwnd)
    {
        if (HighContrast) return;
        if (s_allowDarkForWindow != null) s_allowDarkForWindow(hwnd, Dark ? 1 : 0);
        Native.SetWindowTheme(hwnd, Dark ? "DarkMode_Explorer" : "Explorer", null);
    }

    private void DisposeObjects()
    {
        foreach (nint obj in new[] { WindowBrush, SurfaceBrush, SelectionBrush, BorderBrush, Font, FontBold, FontSmall, FontTitle, FontIcons, FontIconsLarge })
        {
            if (obj != 0) Native.DeleteObject(obj);
        }
        WindowBrush = SurfaceBrush = SelectionBrush = BorderBrush = 0;
        Font = FontBold = FontSmall = FontTitle = FontIcons = FontIconsLarge = 0;
    }

    public void Dispose() => DisposeObjects();
}

/// <summary>Glyphs from Segoe Fluent Icons / Segoe MDL2 Assets.</summary>
internal static class Glyph
{
    public const string CircleFill = "";      // StatusCircleOuter: solid disc
    public const string CheckInner = "";      // StatusCircleCheckmark
    public const string BangInner = "";       // StatusCircleExclamation
    public const string QuestionInner = "";   // StatusCircleQuestionMark
    public const string MinusInner = "";      // StatusCircleBlock2: a dash
    public const string Ring = "";            // StatusCircleRing
    public const string Shield = "";
    public const string More = "";
}
