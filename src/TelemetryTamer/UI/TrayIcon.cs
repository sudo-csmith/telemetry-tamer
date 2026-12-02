using System.Runtime.InteropServices;
using TelemetryTamer.Interop;

namespace TelemetryTamer.UI;

internal enum TrayState { Idle, Ok, Attention, Alert }

/// <summary>The notification-area icon: state colour, tooltip and notifications.</summary>
internal sealed unsafe class TrayIcon : IDisposable
{
    private const uint IconId = 1;
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48];

    private readonly nint _hwnd;
    private readonly uint _callbackMessage;
    private nint _icon;
    private nint _balloonIcon;
    private TrayState _state = TrayState.Idle;
    private string _tip = Program.AppName;
    private bool _added;

    public TrayIcon(nint hwnd, uint callbackMessage)
    {
        _hwnd = hwnd;
        _callbackMessage = callbackMessage;
    }

    public bool IsAdded => _added;

    /// <summary>Adds the icon. Fails harmlessly when the taskbar is not ready yet; call again later.</summary>
    public bool Add()
    {
        LoadIcons();
        Native.NOTIFYICONDATAW data = NewData();
        data.Flags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP;
        data.CallbackMessage = _callbackMessage;
        data.Icon = _icon;
        Copy(_tip, data.Tip, 128);

        _added = Native.Shell_NotifyIconW(Native.NIM_ADD, &data);
        if (_added)
        {
            data.Version = Native.NOTIFYICON_VERSION_4;
            Native.Shell_NotifyIconW(Native.NIM_SETVERSION, &data);
        }
        return _added;
    }

    public void Update(TrayState state, string tip)
    {
        bool iconChanged = state != _state || _icon == 0;
        _state = state;
        _tip = tip;
        if (iconChanged) LoadIcons();
        if (!_added) return;

        Native.NOTIFYICONDATAW data = NewData();
        data.Flags = Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP;
        data.Icon = _icon;
        Copy(_tip, data.Tip, 128);
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, &data);
    }

    /// <summary>Call when the display scale or theme changes.</summary>
    public void Reload()
    {
        LoadIcons();
        Update(_state, _tip);
    }

    public void ShowNotification(string title, string text)
    {
        if (!_added) return;
        Native.NOTIFYICONDATAW data = NewData();
        data.Flags = Native.NIF_INFO;
        Copy(text, data.Info, 256);
        Copy(title, data.InfoTitle, 64);
        data.InfoFlags = Native.NIIF_USER | Native.NIIF_LARGE_ICON | Native.NIIF_RESPECT_QUIET_TIME;
        data.BalloonIcon = _balloonIcon;
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, &data);
    }

    private Native.NOTIFYICONDATAW NewData() => new()
    {
        Size = (uint)sizeof(Native.NOTIFYICONDATAW),
        Hwnd = _hwnd,
        Id = IconId,
    };

    private static void Copy(string text, char* destination, int capacity)
    {
        int n = Math.Min(text.Length, capacity - 1);
        text.AsSpan(0, n).CopyTo(new Span<char>(destination, capacity));
        destination[n] = '\0';
    }

    private void LoadIcons()
    {
        uint dpi = Native.GetDpiForSystem();
        nint small = LoadStateIcon(_state, Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi));
        nint large = LoadStateIcon(_state, Native.GetSystemMetricsForDpi(Native.SM_CXICON, dpi));

        if (_icon != 0) Native.DestroyIcon(_icon);
        if (_balloonIcon != 0) Native.DestroyIcon(_balloonIcon);
        _icon = small;
        _balloonIcon = large;
    }

    /// <summary>Creates an icon from the embedded PNG closest to the wanted size.</summary>
    public static nint LoadStateIcon(TrayState state, int wanted)
    {
        string name = state switch
        {
            TrayState.Ok => "ok",
            TrayState.Attention => "attention",
            TrayState.Alert => "alert",
            _ => "idle",
        };

        int size = Sizes[^1];
        foreach (int candidate in Sizes)
        {
            if (candidate >= wanted)
            {
                size = candidate;
                break;
            }
        }

        using Stream? stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("tray." + name + "-" + size + ".png");
        if (stream is null) return 0;
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        fixed (byte* p = bytes)
        {
            return Native.CreateIconFromResourceEx(p, (uint)bytes.Length, isIcon: true, 0x00030000, wanted, wanted, Native.LR_DEFAULTCOLOR);
        }
    }

    public void Dispose()
    {
        if (_added)
        {
            Native.NOTIFYICONDATAW data = NewData();
            Native.Shell_NotifyIconW(Native.NIM_DELETE, &data);
            _added = false;
        }
        if (_icon != 0) Native.DestroyIcon(_icon);
        if (_balloonIcon != 0) Native.DestroyIcon(_balloonIcon);
        _icon = _balloonIcon = 0;
    }
}

/// <summary>Task dialogs and the Save dialog.</summary>
internal static unsafe class Dialogs
{
    public const int ButtonPrimary = 100;
    public const int ButtonSecondary = 101;

    /// <summary>
    /// Shows a task dialog. Returns <see cref="ButtonPrimary"/> or <see cref="ButtonSecondary"/> when
    /// one of those was chosen, otherwise the id of the common button (IDCANCEL when dismissed).
    /// A secondary button is only shown together with a primary one.
    /// </summary>
    public static int Show(nint owner, string instruction, string content, nint icon,
        string? primaryButton = null, uint commonButtons = Native.TDCBF_CLOSE_BUTTON,
        string? details = null, string? footer = null, bool primaryNeedsAdmin = false, string? secondaryButton = null)
    {
        nint title = Marshal.StringToHGlobalUni(Program.AppName);
        nint pInstruction = Marshal.StringToHGlobalUni(instruction);
        nint pContent = Marshal.StringToHGlobalUni(content);
        nint pDetails = details is null ? 0 : Marshal.StringToHGlobalUni(details);
        nint pFooter = footer is null ? 0 : Marshal.StringToHGlobalUni(footer);
        nint pPrimary = primaryButton is null ? 0 : Marshal.StringToHGlobalUni(primaryButton);
        nint pSecondary = secondaryButton is null ? 0 : Marshal.StringToHGlobalUni(secondaryButton);
        nint pExpand = Marshal.StringToHGlobalUni("Show what will change");
        nint pCollapse = Marshal.StringToHGlobalUni("Hide details");
        try
        {
            Native.TASKDIALOG_BUTTON* buttons = stackalloc Native.TASKDIALOG_BUTTON[2];
            buttons[0] = new Native.TASKDIALOG_BUTTON { Id = ButtonPrimary, Text = (char*)pPrimary };
            buttons[1] = new Native.TASKDIALOG_BUTTON { Id = ButtonSecondary, Text = (char*)pSecondary };
            var config = new Native.TASKDIALOGCONFIG
            {
                Size = (uint)sizeof(Native.TASKDIALOGCONFIG),
                Parent = owner,
                Flags = Native.TDF_ALLOW_DIALOG_CANCELLATION | Native.TDF_POSITION_RELATIVE_TO_WINDOW | Native.TDF_SIZE_TO_CONTENT,
                CommonButtons = commonButtons,
                WindowTitle = (char*)title,
                MainIcon = icon,
                MainInstruction = (char*)pInstruction,
                Content = (char*)pContent,
                ExpandedInformation = (char*)pDetails,
                ExpandedControlText = pDetails == 0 ? null : (char*)pCollapse,
                CollapsedControlText = pDetails == 0 ? null : (char*)pExpand,
                Footer = (char*)pFooter,
            };
            if (pPrimary != 0)
            {
                config.ButtonCount = pSecondary != 0 ? 2u : 1u;
                config.Buttons = buttons;
                config.DefaultButton = ButtonPrimary;
                if (primaryNeedsAdmin)
                {
                    config.Callback = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint, int>)&ShieldCallback;
                }
            }

            int pressed = 0;
            int hr = Native.TaskDialogIndirect(&config, &pressed, null, null);
            if (hr < 0)
            {
                // Common Controls 6 unavailable: fall back to a plain message box.
                const uint MB_OKCANCEL = 0x1, MB_OK = 0x0;
                int r = Native.MessageBoxW(owner, instruction + "\n\n" + content + (details is null ? "" : "\n\n" + details),
                    Program.AppName, primaryButton is null ? MB_OK : MB_OKCANCEL);
                return primaryButton is not null && r == Native.IDOK ? ButtonPrimary : Native.IDCANCEL;
            }
            return pressed;
        }
        finally
        {
            Marshal.FreeHGlobal(title);
            Marshal.FreeHGlobal(pInstruction);
            Marshal.FreeHGlobal(pContent);
            if (pDetails != 0) Marshal.FreeHGlobal(pDetails);
            if (pFooter != 0) Marshal.FreeHGlobal(pFooter);
            if (pPrimary != 0) Marshal.FreeHGlobal(pPrimary);
            if (pSecondary != 0) Marshal.FreeHGlobal(pSecondary);
            Marshal.FreeHGlobal(pExpand);
            Marshal.FreeHGlobal(pCollapse);
        }
    }

    /// <summary>Puts the UAC shield on the primary button once the dialog exists.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int ShieldCallback(nint hwnd, uint message, nuint wParam, nint lParam, nint data)
    {
        const uint TDN_CREATED = 0;
        const uint TDM_SET_BUTTON_ELEVATION_REQUIRED_STATE = Native.WM_USER + 115;
        if (message == TDN_CREATED) Native.SendMessageW(hwnd, TDM_SET_BUTTON_ELEVATION_REQUIRED_STATE, ButtonPrimary, 1);
        return 0;
    }

    public static void Info(nint owner, string instruction, string content, string? details = null) =>
        Show(owner, instruction, content, Native.TD_INFORMATION_ICON, details: details);

    public static void Warning(nint owner, string instruction, string content, string? details = null) =>
        Show(owner, instruction, content, Native.TD_WARNING_ICON, details: details);

    /// <summary>Asks where to save a report. Returns null when cancelled.</summary>
    public static string? SaveReport(nint owner, string suggestedName)
    {
        const int capacity = 1024;
        char* file = stackalloc char[capacity];
        suggestedName.AsSpan().CopyTo(new Span<char>(file, capacity - 1));
        file[suggestedName.Length] = '\0';

        fixed (char* filter = "Markdown report (*.md)\0*.md\0Text report (*.txt)\0*.txt\0JSON (*.json)\0*.json\0\0")
        fixed (char* defExt = "md")
        fixed (char* title = "Export report")
        {
            var ofn = new Native.OPENFILENAMEW
            {
                StructSize = (uint)sizeof(Native.OPENFILENAMEW),
                Owner = owner,
                Filter = filter,
                FilterIndex = 1,
                File = file,
                MaxFile = capacity,
                Title = title,
                DefExt = defExt,
                Flags = Native.OFN_OVERWRITEPROMPT | Native.OFN_PATHMUSTEXIST | Native.OFN_NOCHANGEDIR | Native.OFN_EXPLORER,
            };
            return Native.GetSaveFileNameW(&ofn) ? new string(file) : null;
        }
    }

    /// <summary>Opens a URL, an ms-settings: page or a file with its default handler.</summary>
    public static bool Open(nint owner, string target)
    {
        fixed (char* verb = "open")
        fixed (char* file = target)
        {
            var info = new Native.SHELLEXECUTEINFOW
            {
                Size = (uint)sizeof(Native.SHELLEXECUTEINFOW),
                Mask = Native.SEE_MASK_FLAG_NO_UI,
                Hwnd = owner,
                Verb = verb,
                File = file,
                Show = Native.SW_SHOWNORMAL,
            };
            return Native.ShellExecuteExW(&info);
        }
    }
}
