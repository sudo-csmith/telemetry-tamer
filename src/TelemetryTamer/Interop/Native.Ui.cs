using System.Runtime.InteropServices;

namespace TelemetryTamer.Interop;

/// <summary>Win32 declarations for windows, drawing, the shell and common controls.</summary>
internal static unsafe partial class Native
{
    // ---- Structures --------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE { public int Cx, Cy; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public RECT(int left, int top, int right, int bottom) { Left = left; Top = top; Right = right; Bottom = bottom; }
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public nint Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public POINT Point;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEXW
    {
        public uint Size;
        public uint Style;
        public delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint> WndProc;
        public int ClsExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* MenuName;
        public char* ClassName;
        public nint IconSmall;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT
    {
        public nint Hdc;
        public int Erase;
        public RECT Paint;
        public int Restore, IncUpdate;
        public fixed byte Reserved[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DRAWITEMSTRUCT
    {
        public uint CtlType, CtlId, ItemId, ItemAction, ItemState;
        public nint HwndItem, Hdc;
        public RECT Item;
        public nuint ItemData;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEASUREITEMSTRUCT
    {
        public uint CtlType, CtlId, ItemId, ItemWidth, ItemHeight;
        public nuint ItemData;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO
    {
        public POINT Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint Size;
        public RECT Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NMHDR
    {
        public nint HwndFrom;
        public nuint IdFrom;
        public uint Code;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HIGHCONTRASTW
    {
        public uint Size, Flags;
        public char* DefaultScheme;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONDATAW
    {
        public uint Size;
        public nint Hwnd;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        public fixed char Tip[128];
        public uint State, StateMask;
        public fixed char Info[256];
        public uint Version;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid GuidItem;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SHELLEXECUTEINFOW
    {
        public uint Size, Mask;
        public nint Hwnd;
        public char* Verb, File, Parameters, Directory;
        public int Show;
        public nint InstApp, IdList;
        public char* Class;
        public nint KeyClass;
        public uint HotKey;
        public nint IconOrMonitor, Process;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INITCOMMONCONTROLSEX { public uint Size, Icc; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TASKDIALOG_BUTTON
    {
        public int Id;
        public char* Text;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TASKDIALOGCONFIG
    {
        public uint Size;
        public nint Parent, Instance;
        public uint Flags, CommonButtons;
        public char* WindowTitle;
        public nint MainIcon;
        public char* MainInstruction, Content;
        public uint ButtonCount;
        public TASKDIALOG_BUTTON* Buttons;
        public int DefaultButton;
        public uint RadioButtonCount;
        public TASKDIALOG_BUTTON* RadioButtons;
        public int DefaultRadioButton;
        public char* VerificationText, ExpandedInformation, ExpandedControlText, CollapsedControlText;
        public nint FooterIcon;
        public char* Footer;
        public nint Callback, CallbackData;
        public uint Width;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OPENFILENAMEW
    {
        public uint StructSize;
        public nint Owner, Instance;
        public char* Filter, CustomFilter;
        public uint MaxCustomFilter, FilterIndex;
        public char* File;
        public uint MaxFile;
        public char* FileTitle;
        public uint MaxFileTitle;
        public char* InitialDir, Title;
        public uint Flags;
        public ushort FileOffset, FileExtension;
        public char* DefExt;
        public nint CustData, Hook;
        public char* TemplateName;
        public nint Reserved;
        public uint ReservedFlags, FlagsEx;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SETTEXTEX { public uint Flags, CodePage; }

    // ---- Messages and constants --------------------------------------------------------------

    public const uint WM_CREATE = 0x0001, WM_DESTROY = 0x0002, WM_SIZE = 0x0005, WM_SETFOCUS = 0x0007,
        WM_PAINT = 0x000F, WM_CLOSE = 0x0010, WM_QUERYENDSESSION = 0x0011, WM_ERASEBKGND = 0x0014,
        WM_SYSCOLORCHANGE = 0x0015, WM_ENDSESSION = 0x0016, WM_SETTINGCHANGE = 0x001A, WM_ACTIVATE = 0x0006,
        WM_GETMINMAXINFO = 0x0024, WM_DRAWITEM = 0x002B, WM_MEASUREITEM = 0x002C, WM_SETFONT = 0x0030,
        WM_NOTIFY = 0x004E, WM_CONTEXTMENU = 0x007B, WM_KEYDOWN = 0x0100, WM_COMMAND = 0x0111,
        WM_TIMER = 0x0113, WM_CTLCOLOREDIT = 0x0133, WM_CTLCOLORLISTBOX = 0x0134, WM_CTLCOLORBTN = 0x0135,
        WM_CTLCOLORSTATIC = 0x0138, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205,
        WM_POWERBROADCAST = 0x0218, WM_DPICHANGED = 0x02E0, WM_THEMECHANGED = 0x031A, WM_NULL = 0x0000,
        WM_QUIT = 0x0012, WM_USER = 0x0400, WM_APP = 0x8000, WM_NCDESTROY = 0x0082, WM_SETREDRAW = 0x000B,
        WM_GETDLGCODE = 0x0087, WM_SETICON = 0x0080;

    public const uint WS_OVERLAPPEDWINDOW = 0x00CF0000, WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000,
        WS_TABSTOP = 0x00010000, WS_VSCROLL = 0x00200000, WS_CLIPCHILDREN = 0x02000000, WS_GROUP = 0x00020000,
        WS_CLIPSIBLINGS = 0x04000000, WS_DISABLED = 0x08000000;
    public const uint WS_EX_CONTROLPARENT = 0x00010000, WS_EX_TOOLWINDOW = 0x00000080;

    public const uint CS_HREDRAW = 0x2, CS_VREDRAW = 0x1, CS_DBLCLKS = 0x8;
    public const int CW_USEDEFAULT = unchecked((int)0x80000000);
    public const int SW_HIDE = 0, SW_SHOWNORMAL = 1, SW_SHOW = 5, SW_RESTORE = 9;
    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;

    // List box
    public const uint LBS_NOTIFY = 0x1, LBS_OWNERDRAWFIXED = 0x10, LBS_HASSTRINGS = 0x40, LBS_NOINTEGRALHEIGHT = 0x100;
    public const uint LB_ADDSTRING = 0x0180, LB_RESETCONTENT = 0x0184, LB_SETCURSEL = 0x0186, LB_GETCURSEL = 0x0188,
        LB_GETCOUNT = 0x018B, LB_SETITEMHEIGHT = 0x01A0, LB_GETTOPINDEX = 0x018E, LB_SETTOPINDEX = 0x0197;
    public const uint LBN_SELCHANGE = 1, LBN_DBLCLK = 2;
    public const int LB_ERR = -1;

    // Buttons
    public const uint BS_PUSHBUTTON = 0x0, BS_DEFPUSHBUTTON = 0x1;
    public const uint BN_CLICKED = 0;
    public const uint BCM_SETSHIELD = 0x160C;

    // Owner draw
    public const uint ODT_LISTBOX = 2;
    public const uint ODS_SELECTED = 0x1, ODS_FOCUS = 0x10, ODS_NOFOCUSRECT = 0x200;

    // Rich edit
    public const uint ES_MULTILINE = 0x4, ES_READONLY = 0x800, ES_AUTOVSCROLL = 0x40;
    public const uint EM_SETBKGNDCOLOR = WM_USER + 67, EM_SETTEXTEX = WM_USER + 97, EM_SETEVENTMASK = WM_USER + 69,
        EM_AUTOURLDETECT = WM_USER + 91, EM_SETMARGINS = 0x00D3, EM_SETSEL = 0x00B1, EM_HIDESELECTION = WM_USER + 63,
        EM_SETRECT = 0x00B3;
    public const uint ST_DEFAULT = 0, CP_UTF8 = 65001;

    // Menus
    public const uint MF_STRING = 0x0, MF_GRAYED = 0x1, MF_CHECKED = 0x8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800, MFT_RADIOCHECK = 0x200;
    public const uint TPM_RIGHTBUTTON = 0x2, TPM_RETURNCMD = 0x100, TPM_NONOTIFY = 0x80, TPM_BOTTOMALIGN = 0x20, TPM_RIGHTALIGN = 0x8;

    // Tray
    public const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    public const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_INFO = 0x10, NIF_SHOWTIP = 0x80;
    public const uint NIIF_INFO = 0x1, NIIF_WARNING = 0x2, NIIF_USER = 0x4, NIIF_LARGE_ICON = 0x20, NIIF_RESPECT_QUIET_TIME = 0x80;
    public const uint NOTIFYICON_VERSION_4 = 4;
    public const uint NIN_SELECT = WM_USER, NIN_KEYSELECT = WM_USER + 1, NIN_BALLOONUSERCLICK = WM_USER + 5;

    // Drawing
    public const uint DT_LEFT = 0x0, DT_CENTER = 0x1, DT_RIGHT = 0x2, DT_VCENTER = 0x4, DT_WORDBREAK = 0x10,
        DT_SINGLELINE = 0x20, DT_NOPREFIX = 0x800, DT_CALCRECT = 0x400, DT_END_ELLIPSIS = 0x8000;
    public const int TRANSPARENT = 1;
    public const int FW_NORMAL = 400, FW_SEMIBOLD = 600;
    public const uint DEFAULT_CHARSET = 1, CLEARTYPE_QUALITY = 5;
    public const int NULL_PEN = 8, NULL_BRUSH = 5;
    public const uint SRCCOPY = 0x00CC0020;

    // System
    public const int SM_CXSMICON = 49, SM_CXICON = 11, SM_SHUTTINGDOWN = 0x2000;
    public const uint SPI_GETHIGHCONTRAST = 0x0042, SPI_GETWORKAREA = 0x0030;
    public const uint HCF_HIGHCONTRASTON = 0x1;
    public const int COLOR_WINDOW = 5, COLOR_WINDOWTEXT = 8, COLOR_HIGHLIGHT = 13, COLOR_HIGHLIGHTTEXT = 14,
        COLOR_GRAYTEXT = 17, COLOR_BTNFACE = 15, COLOR_HOTLIGHT = 26, COLOR_BTNTEXT = 18;
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const uint QS_ALLINPUT = 0x04FF, MWMO_INPUTAVAILABLE = 0x4, PM_REMOVE = 0x1;
    public const uint SMTO_ABORTIFHUNG = 0x2;
    public static readonly nint HWND_BROADCAST = 0xFFFF;
    public const uint ICC_STANDARD_CLASSES = 0x4000;
    public const uint IMAGE_ICON = 1, LR_DEFAULTCOLOR = 0, LR_SHARED = 0x8000;
    public const int IDC_ARROW = 32512;
    public const uint USER_TIMER_TOLERANCE_DEFAULT = 0;
    public const uint RDW_INVALIDATE = 0x1, RDW_ERASE = 0x4, RDW_ALLCHILDREN = 0x80, RDW_UPDATENOW = 0x100, RDW_FRAME = 0x400;
    public const int VK_F5 = 0x74, VK_ESCAPE = 0x1B;
    public const uint PBT_APMRESUMEAUTOMATIC = 0x12;

    // DWM
    public const uint DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    // Shell
    public const uint SEE_MASK_NOCLOSEPROCESS = 0x40, SEE_MASK_NOASYNC = 0x100, SEE_MASK_FLAG_NO_UI = 0x400;

    // Task dialog
    public const uint TDF_ENABLE_HYPERLINKS = 0x1, TDF_ALLOW_DIALOG_CANCELLATION = 0x8, TDF_EXPAND_FOOTER_AREA = 0x40,
        TDF_POSITION_RELATIVE_TO_WINDOW = 0x1000, TDF_SIZE_TO_CONTENT = 0x01000000;
    public const uint TDCBF_OK_BUTTON = 0x1, TDCBF_CANCEL_BUTTON = 0x8, TDCBF_CLOSE_BUTTON = 0x20;
    public const int IDOK = 1, IDCANCEL = 2;
    public static readonly nint TD_WARNING_ICON = unchecked((nint)(ushort)0xFFFF);
    public static readonly nint TD_INFORMATION_ICON = unchecked((nint)(ushort)0xFFFD);
    public static readonly nint TD_SHIELD_ICON = unchecked((nint)(ushort)0xFFFC);
    public static readonly nint TD_ERROR_ICON = unchecked((nint)(ushort)0xFFFE);

    // Common dialog
    public const uint OFN_OVERWRITEPROMPT = 0x2, OFN_PATHMUSTEXIST = 0x800, OFN_NOCHANGEDIR = 0x8, OFN_EXPLORER = 0x80000;

    // ---- user32 ------------------------------------------------------------------------------

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial ushort RegisterClassExW(WNDCLASSEXW* wc);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(uint exStyle, string className, string? windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    public static partial nint DefWindowProcW(nint hwnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint hwnd, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UpdateWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PeekMessageW(MSG* msg, nint hwnd, uint min, uint max, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TranslateMessage(MSG* msg);

    [LibraryImport("user32.dll")]
    public static partial nint DispatchMessageW(MSG* msg);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsDialogMessageW(nint dialog, MSG* msg);

    [LibraryImport("user32.dll")]
    public static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    public static partial nint SendMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint SendMessageTextW(nint hwnd, uint msg, nuint wParam, string lParam);

    [LibraryImport("user32.dll")]
    public static partial nint SendMessageTimeoutW(nint hwnd, uint msg, nuint wParam, nint lParam, uint flags, uint timeout, out nuint result);

    [LibraryImport("user32.dll")]
    public static partial uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint milliseconds, uint wakeMask, uint flags);

    [LibraryImport("user32.dll")]
    public static partial nuint SetTimer(nint hwnd, nuint id, uint elapse, nint timerProc);

    [LibraryImport("user32.dll")]
    public static partial nuint SetCoalescableTimer(nint hwnd, nuint id, uint elapse, nint timerProc, uint tolerance);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool KillTimer(nint hwnd, nuint id);

    [LibraryImport("user32.dll")]
    public static partial nint LoadCursorW(nint instance, nint name);

    [LibraryImport("user32.dll")]
    public static partial nint LoadImageW(nint instance, nint name, uint type, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    public static partial nint CreateIconFromResourceEx(byte* bits, uint size, [MarshalAs(UnmanagedType.Bool)] bool isIcon, uint version, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll")]
    public static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AppendMenuW(nint menu, uint flags, nuint idOrSubmenu, string? text);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetMenuDefaultItem(nint menu, uint item, uint byPosition);

    [LibraryImport("user32.dll")]
    public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint parameters);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyMenu(nint menu);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out POINT point);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowW(string? className, string? windowName);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(nint hwnd, out RECT rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint hwnd, out RECT rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InvalidateRect(nint hwnd, RECT* rect, [MarshalAs(UnmanagedType.Bool)] bool erase);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RedrawWindow(nint hwnd, RECT* rect, nint region, uint flags);

    [LibraryImport("user32.dll")]
    public static partial nint BeginPaint(nint hwnd, PAINTSTRUCT* ps);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EndPaint(nint hwnd, PAINTSTRUCT* ps);

    [LibraryImport("user32.dll")]
    public static partial nint GetDC(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial int ReleaseDC(nint hwnd, nint hdc);

    [LibraryImport("user32.dll")]
    public static partial int FillRect(nint hdc, RECT* rect, nint brush);

    [LibraryImport("user32.dll")]
    public static partial int DrawTextW(nint hdc, char* text, int length, RECT* rect, uint format);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DrawFocusRect(nint hdc, RECT* rect);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowTextW(nint hwnd, string text);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnableWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool enable);

    [LibraryImport("user32.dll")]
    public static partial nint SetFocus(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial uint GetDpiForWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial uint GetDpiForSystem();

    [LibraryImport("user32.dll")]
    public static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll")]
    public static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SystemParametersInfoW(uint action, uint param, void* data, uint winIni);

    [LibraryImport("user32.dll")]
    public static partial uint GetSysColor(int index);

    [LibraryImport("user32.dll")]
    public static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    public static partial nint MonitorFromPoint(POINT point, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfoW(nint monitor, MONITORINFO* info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial short GetKeyState(int key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AdjustWindowRectExForDpi(RECT* rect, uint style, [MarshalAs(UnmanagedType.Bool)] bool menu, uint exStyle, uint dpi);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBoxW(nint hwnd, string text, string caption, uint type);

    [LibraryImport("user32.dll")]
    public static partial nint GetWindowLongPtrW(nint hwnd, int index);

    // ---- gdi32 -------------------------------------------------------------------------------

    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFontW(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision,
        uint quality, uint pitchAndFamily, string faceName);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateSolidBrush(uint color);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreatePen(int style, int width, uint color);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint obj);

    [LibraryImport("gdi32.dll")]
    public static partial nint SelectObject(nint hdc, nint obj);

    [LibraryImport("gdi32.dll")]
    public static partial nint GetStockObject(int index);

    [LibraryImport("gdi32.dll")]
    public static partial uint SetTextColor(nint hdc, uint color);

    [LibraryImport("gdi32.dll")]
    public static partial uint SetBkColor(nint hdc, uint color);

    [LibraryImport("gdi32.dll")]
    public static partial int SetBkMode(nint hdc, int mode);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetTextExtentPoint32W(nint hdc, char* text, int length, out SIZE size);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RoundRect(nint hdc, int left, int top, int right, int bottom, int width, int height);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool MoveToEx(nint hdc, int x, int y, POINT* previous);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool LineTo(nint hdc, int x, int y);

    // ---- uxtheme / dwmapi --------------------------------------------------------------------

    [LibraryImport("uxtheme.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SetWindowTheme(nint hwnd, string? subAppName, string? subIdList);

    [LibraryImport("uxtheme.dll")]
    public static partial int BufferedPaintInit();

    [LibraryImport("uxtheme.dll")]
    public static partial nint BeginBufferedPaint(nint targetDc, RECT* target, int format, nint paintParams, out nint hdc);

    [LibraryImport("uxtheme.dll")]
    public static partial int EndBufferedPaint(nint buffer, [MarshalAs(UnmanagedType.Bool)] bool updateTarget);

    [LibraryImport("dwmapi.dll")]
    public static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);

    // ---- shell32 / comctl32 / comdlg32 ------------------------------------------------------

    [LibraryImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool Shell_NotifyIconW(uint message, NOTIFYICONDATAW* data);

    [LibraryImport("shell32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShellExecuteExW(SHELLEXECUTEINFOW* info);

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InitCommonControlsEx(INITCOMMONCONTROLSEX* init);

    [LibraryImport("comctl32.dll")]
    public static partial int TaskDialogIndirect(TASKDIALOGCONFIG* config, int* button, int* radioButton, int* verificationChecked);

    [LibraryImport("comdlg32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetSaveFileNameW(OPENFILENAMEW* ofn);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ResetEvent(nint handle);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(uint processId);

    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    public const uint ASFW_ANY = 0xFFFFFFFF;

    // ---- Helpers -----------------------------------------------------------------------------

    public static uint Rgb(byte r, byte g, byte b) => (uint)(r | (g << 8) | (b << 16));

    public static int LoWord(nint value) => unchecked((short)(value & 0xFFFF));
    public static int HiWord(nint value) => unchecked((short)((value >> 16) & 0xFFFF));
    public static uint LoWordU(nuint value) => (uint)(value & 0xFFFF);
    public static uint HiWordU(nuint value) => (uint)((value >> 16) & 0xFFFF);
}
