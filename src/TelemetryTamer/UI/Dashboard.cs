using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;
using TelemetryTamer.Platform;

namespace TelemetryTamer.UI;

/// <summary>
/// The main window: a category list, the settings in it, and the details of the selected one.
/// Built from standard Win32 controls (so keyboard and screen readers work) with owner drawing
/// for the look. It exists only while it is open; closing it frees everything.
/// </summary>
internal sealed unsafe class Dashboard
{
    private const string ClassName = "TelemetryTamer.Dashboard";

    private const int IdNav = 100, IdList = 101, IdDetails = 102;
    private const int IdScan = 110, IdFixAll = 111, IdMore = 112;
    private const int IdFix = 120, IdSettings = 121, IdIgnore = 122, IdDocs = 123;

    private enum NavKind { Attention, All, Category, Ignored }

    private sealed record NavItem(NavKind Kind, Category Category, string Label, int Count, int Attention);

    private static Dashboard? s_current;
    private static bool s_registered;

    private readonly App _app;
    private readonly Theme _theme = new();

    private nint _hwnd, _nav, _list, _details;
    private nint _btnScan, _btnFixAll, _btnMore, _btnFix, _btnSettings, _btnIgnore, _btnDocs;
    private Native.RECT _listFrame, _detailsFrame;

    private ScanResult? _scan;
    private readonly List<NavItem> _navItems = [];
    private readonly List<CheckResult> _rows = [];
    private NavKind _navKind = NavKind.Attention;
    private Category _navCategory;
    private bool _navChosen;
    private string? _selectedId;
    private bool _selectedHasUndo;
    private bool _filling;

    private Dashboard(App app) => _app = app;

    public nint Handle => _hwnd;

    // ---- Creation ----------------------------------------------------------------------------

    public static Dashboard? Create(App app)
    {
        nint instance = Native.GetModuleHandleW(null);
        if (!s_registered)
        {
            fixed (char* name = ClassName)
            {
                var wc = new Native.WNDCLASSEXW
                {
                    Size = (uint)sizeof(Native.WNDCLASSEXW),
                    Style = Native.CS_HREDRAW | Native.CS_VREDRAW,
                    WndProc = &StaticWndProc,
                    Instance = instance,
                    Cursor = Native.LoadCursorW(0, Native.IDC_ARROW),
                    ClassName = name,
                    Icon = Native.LoadImageW(instance, 32512 /* the application icon resource */, Native.IMAGE_ICON, 0, 0, Native.LR_SHARED | 0x40 /* LR_DEFAULTSIZE */),
                };
                if (Native.RegisterClassExW(&wc) == 0)
                {
                    Log.Write("The window class could not be registered (error " + Marshal.GetLastPInvokeError() + ").");
                    return null;
                }
            }
            s_registered = true;
            // The rich edit control lives in this library.
            Native.LoadLibraryExW("Msftedit.dll", 0, 0x800);
        }

        var dashboard = new Dashboard(app);
        s_current = dashboard;

        // Size for the monitor under the pointer, then centre on it.
        Native.GetCursorPos(out Native.POINT cursor);
        nint monitor = Native.MonitorFromPoint(cursor, Native.MONITOR_DEFAULTTONEAREST);
        var mi = new Native.MONITORINFO { Size = (uint)sizeof(Native.MONITORINFO) };
        Native.GetMonitorInfoW(monitor, &mi);
        uint dpi = Native.GetDpiForSystem();
        int width = Math.Min((int)(1200L * dpi / 96), mi.Work.Width - 40);
        int height = Math.Min((int)(760L * dpi / 96), mi.Work.Height - 40);
        int x = mi.Work.Left + (mi.Work.Width - width) / 2;
        int y = mi.Work.Top + (mi.Work.Height - height) / 2;

        nint hwnd = Native.CreateWindowExW(Native.WS_EX_CONTROLPARENT, ClassName, Program.AppName,
            Native.WS_OVERLAPPEDWINDOW | Native.WS_CLIPCHILDREN, x, y, width, height, 0, 0, instance, 0);
        if (hwnd == 0)
        {
            Log.Write("The window could not be created (error " + Marshal.GetLastPInvokeError() + ").");
            s_current = null;
            return null;
        }
        return dashboard;
    }

    public void Show()
    {
        Native.ShowWindow(_hwnd, Native.IsIconic(_hwnd) ? Native.SW_RESTORE : Native.SW_SHOW);
        Native.SetForegroundWindow(_hwnd);
        Native.SetFocus(_list);
    }

    public void Close()
    {
        if (_hwnd != 0) Native.DestroyWindow(_hwnd);
    }

    private void OnCreate(nint hwnd)
    {
        _hwnd = hwnd;
        _theme.Refresh(Native.GetDpiForWindow(hwnd));
        nint instance = Native.GetModuleHandleW(null);

        const uint listStyle = Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP | Native.LBS_NOTIFY
                               | Native.LBS_OWNERDRAWFIXED | Native.LBS_HASSTRINGS | Native.LBS_NOINTEGRALHEIGHT;
        _nav = Native.CreateWindowExW(0, "LISTBOX", "Categories", listStyle, 0, 0, 10, 10, hwnd, IdNav, instance, 0);
        _list = Native.CreateWindowExW(0, "LISTBOX", "Settings", listStyle | Native.WS_VSCROLL, 0, 0, 10, 10, hwnd, IdList, instance, 0);
        _details = Native.CreateWindowExW(0, "RICHEDIT50W", "",
            Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_VSCROLL | Native.ES_MULTILINE | Native.ES_READONLY | Native.ES_AUTOVSCROLL,
            0, 0, 10, 10, hwnd, IdDetails, instance, 0);

        _btnScan = Button("Scan now", IdScan);
        _btnFixAll = Button("Fix all…", IdFixAll);
        _btnMore = Button("…", IdMore);
        _btnFix = Button("Fix", IdFix);
        _btnSettings = Button("Open Settings", IdSettings);
        _btnIgnore = Button("Ignore", IdIgnore);
        _btnDocs = Button("Learn more", IdDocs);

        ApplyTheme();
        SetScan(_app.LastScan);
    }

    private nint Button(string text, int id) =>
        Native.CreateWindowExW(0, "BUTTON", text, Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP | Native.BS_PUSHBUTTON,
            0, 0, 10, 10, _hwnd, id, Native.GetModuleHandleW(null), 0);

    private void ApplyTheme()
    {
        _theme.ApplyToFrame(_hwnd);
        foreach (nint control in new[] { _nav, _list, _details, _btnScan, _btnFixAll, _btnMore, _btnFix, _btnSettings, _btnIgnore, _btnDocs })
        {
            if (control == 0) continue;
            _theme.ApplyToControl(control);
            Native.SendMessageW(control, Native.WM_SETFONT, (nuint)_theme.Font, 1);
        }

        Native.SendMessageW(_nav, Native.LB_SETITEMHEIGHT, 0, _theme.Scale(38));
        Native.SendMessageW(_list, Native.LB_SETITEMHEIGHT, 0, _theme.Scale(54));
        Native.SendMessageW(_details, Native.EM_SETBKGNDCOLOR, 0, (nint)_theme.Surface);
        Layout();
        ShowDetails();
        Native.RedrawWindow(_hwnd, null, 0, Native.RDW_INVALIDATE | Native.RDW_ERASE | Native.RDW_ALLCHILDREN | Native.RDW_FRAME);
    }

    // ---- Layout ------------------------------------------------------------------------------

    private int S(int value) => _theme.Scale(value);

    private void Layout()
    {
        if (_hwnd == 0 || _list == 0) return;
        Native.GetClientRect(_hwnd, out Native.RECT client);
        int w = client.Width, h = client.Height;
        int pad = S(16), gap = S(12), header = S(84), buttonHeight = S(32);

        int x = w - pad - S(44);
        Move(_btnMore, x, S(26), S(44), buttonHeight);
        x -= S(8) + S(104);
        Move(_btnFixAll, x, S(26), S(104), buttonHeight);
        x -= S(8) + S(104);
        Move(_btnScan, x, S(26), S(104), buttonHeight);

        int top = header, contentHeight = Math.Max(S(100), h - pad - top);
        int navWidth = S(216);
        Move(_nav, pad, top, navWidth, contentHeight);

        int listX = pad + navWidth + gap;
        int remaining = w - pad - listX - gap;
        int listWidth = Math.Clamp(remaining * 40 / 100, S(300), S(480));
        _listFrame = new Native.RECT(listX, top, listX + listWidth, top + contentHeight);
        Move(_list, listX + 1, top + 1, listWidth - 2, contentHeight - 2);

        int detailsX = listX + listWidth + gap;
        int detailsWidth = Math.Max(S(200), w - pad - detailsX);
        int detailsHeight = contentHeight - buttonHeight - gap;
        _detailsFrame = new Native.RECT(detailsX, top, detailsX + detailsWidth, top + detailsHeight);
        int inset = S(12);
        Move(_details, detailsX + inset, top + inset, detailsWidth - inset - 1, detailsHeight - inset - 1);

        int by = top + detailsHeight + gap, bx = detailsX;
        Move(_btnFix, bx, by, S(96), buttonHeight);
        bx += S(96) + S(8);
        Move(_btnSettings, bx, by, S(116), buttonHeight);
        bx += S(116) + S(8);
        Move(_btnIgnore, bx, by, S(108), buttonHeight);
        Move(_btnDocs, detailsX + detailsWidth - S(100), by, S(100), buttonHeight);

        Native.InvalidateRect(_hwnd, null, false);
    }

    private static void Move(nint control, int x, int y, int width, int height) =>
        Native.SetWindowPos(control, 0, x, y, Math.Max(1, width), Math.Max(1, height), Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);

    // ---- Data --------------------------------------------------------------------------------

    public void SetScan(ScanResult? scan)
    {
        _scan = scan;
        if (_hwnd == 0) return;

        BuildNav();
        FillRows();
        Native.EnableWindow(_btnFixAll, scan is not null && scan.AttentionCount + scan.ReviewCount > 0);
        Native.InvalidateRect(_hwnd, null, false);
    }

    private void BuildNav()
    {
        _navItems.Clear();
        if (_scan is { } scan)
        {
            var applicable = scan.Results.Where(r => r.Verdict != Verdict.NotApplicable).ToList();
            int attention = applicable.Count(r => r.NeedsAttention || r.NeedsReview);
            _navItems.Add(new NavItem(NavKind.Attention, default, "Needs attention", attention, attention));
            _navItems.Add(new NavItem(NavKind.All, default, "All settings", applicable.Count, 0));
            foreach (Category category in CategoryInfo.Ordered)
            {
                var inCategory = applicable.Where(r => r.Check.Category == category).ToList();
                if (inCategory.Count == 0) continue;
                _navItems.Add(new NavItem(NavKind.Category, category, CategoryInfo.Name(category), inCategory.Count,
                    inCategory.Count(r => r.NeedsAttention || r.NeedsReview)));
            }
            int ignored = applicable.Count(r => r.Ignored);
            if (ignored > 0) _navItems.Add(new NavItem(NavKind.Ignored, default, "Ignored", ignored, 0));

            // Open on the list of problems when there are any, otherwise on everything.
            if (!_navChosen) _navKind = attention > 0 ? NavKind.Attention : NavKind.All;
        }

        _filling = true;
        Native.SendMessageW(_nav, Native.WM_SETREDRAW, 0, 0);
        Native.SendMessageW(_nav, Native.LB_RESETCONTENT, 0, 0);
        int selected = 0;
        for (int i = 0; i < _navItems.Count; i++)
        {
            NavItem item = _navItems[i];
            Native.SendMessageTextW(_nav, Native.LB_ADDSTRING, 0, item.Label + ", " + item.Count);
            if (item.Kind == _navKind && (item.Kind != NavKind.Category || item.Category == _navCategory)) selected = i;
        }
        if (_navItems.Count > 0)
        {
            Native.SendMessageW(_nav, Native.LB_SETCURSEL, (nuint)selected, 0);
            _navKind = _navItems[selected].Kind;
            _navCategory = _navItems[selected].Category;
        }
        Native.SendMessageW(_nav, Native.WM_SETREDRAW, 1, 0);
        Native.InvalidateRect(_nav, null, true);
        _filling = false;
    }

    private static int Rank(CheckResult r) =>
        r.NeedsAttention ? 0 : r.NeedsReview ? 1 : r.Verdict == Verdict.Exposed || r.Verdict == Verdict.Unknown ? 2 : 3;

    private void FillRows()
    {
        _rows.Clear();
        if (_scan is { } scan)
        {
            IEnumerable<CheckResult> source = scan.Results.Where(r => r.Verdict != Verdict.NotApplicable);
            source = _navKind switch
            {
                NavKind.Attention => source.Where(r => r.NeedsAttention || r.NeedsReview),
                NavKind.Category => source.Where(r => r.Check.Category == _navCategory),
                NavKind.Ignored => source.Where(r => r.Ignored),
                _ => source,
            };
            // Problems first; otherwise the catalog's order (OrderBy is stable).
            _rows.AddRange(source.OrderBy(Rank));
        }

        _filling = true;
        int top = (int)Native.SendMessageW(_list, Native.LB_GETTOPINDEX, 0, 0);
        Native.SendMessageW(_list, Native.WM_SETREDRAW, 0, 0);
        Native.SendMessageW(_list, Native.LB_RESETCONTENT, 0, 0);
        int selected = -1;
        for (int i = 0; i < _rows.Count; i++)
        {
            CheckResult r = _rows[i];
            Native.SendMessageTextW(_list, Native.LB_ADDSTRING, 0, r.Check.Title + ", " + r.State + ", " + ReportWriter.StatusWord(r));
            if (r.Check.Id == _selectedId) selected = i;
        }

        if (selected < 0 && _rows.Count > 0)
        {
            selected = 0;
            top = 0;
        }
        if (selected >= 0)
        {
            Native.SendMessageW(_list, Native.LB_SETCURSEL, (nuint)selected, 0);
            Native.SendMessageW(_list, Native.LB_SETTOPINDEX, (nuint)Math.Max(0, Math.Min(top, _rows.Count - 1)), 0);
            _selectedId = _rows[selected].Check.Id;
        }
        else
        {
            _selectedId = null;
        }
        Native.SendMessageW(_list, Native.WM_SETREDRAW, 1, 0);
        Native.InvalidateRect(_list, null, true);
        _filling = false;

        ShowDetails();
    }

    private CheckResult? Selected()
    {
        int index = (int)Native.SendMessageW(_list, Native.LB_GETCURSEL, 0, 0);
        return index >= 0 && index < _rows.Count ? _rows[index] : null;
    }

    // ---- Details pane ------------------------------------------------------------------------

    private void ShowDetails()
    {
        if (_details == 0) return;
        CheckResult? r = Selected();
        _selectedHasUndo = false;

        if (r is null)
        {
            string message = _scan is null
                ? "Scanning…"
                : _navKind == NavKind.Attention
                    ? "Nothing needs attention under the " + TierInfo.Name(_scan.Profile) + " profile."
                    : "Nothing to show here.";
            SetRtf(new Rtf(_theme).Dim(message).ToString());
            Native.EnableWindow(_btnFix, false);
            Native.EnableWindow(_btnSettings, false);
            Native.EnableWindow(_btnIgnore, false);
            Native.EnableWindow(_btnDocs, false);
            Native.SetWindowTextW(_btnFix, "Fix");
            Native.SendMessageW(_btnFix, Native.BCM_SETSHIELD, 0, 0);
            return;
        }

        Check check = r.Check;
        FixPlan plan;
        using (var system = new WindowsSystem())
        {
            plan = FixPlanner.Plan(check, system);
        }
        _selectedHasUndo = _app.HasUndo(check.Id);

        var rtf = new Rtf(_theme);
        rtf.Title(check.Title);

        StatusTone tone = r.NeedsAttention ? StatusTone.Warn : r.Verdict == Verdict.Private ? StatusTone.Good : StatusTone.Neutral;
        rtf.Status(ReportWriter.StatusWord(r) + "  ·  " + r.State, tone);
        string tierNote = TierInfo.Name(check.Tier) + " profile" + (r.InProfile ? "" : " — not counted under " + TierInfo.Name(_scan!.Profile));
        rtf.Dim(CategoryInfo.Name(check.Category) + "  ·  " + tierNote);

        rtf.Paragraph(check.Summary);
        if (check.Tradeoff is { } tradeoff) rtf.Heading("If you turn it off").Paragraph(tradeoff);

        if (r.Verdict != Verdict.Private)
        {
            rtf.Heading("What Fix will change");
            if (plan.Ops.Count > 0)
            {
                foreach (FixOp op in plan.Ops) rtf.Bullet(op.Describe());
                if (plan.NeedsAdmin) rtf.Dim("Windows will ask for administrator approval.");
                if (plan.HasManualPart) rtf.Dim("Part of this setting has no automatic fix; see below.");
                rtf.Dim("Every change is recorded and can be undone here.");
            }
            else
            {
                rtf.Paragraph("There is no automatic fix for this setting.");
            }
            if (check.ManualFix is { } manual) rtf.Paragraph(manual);
        }
        else if (_selectedHasUndo)
        {
            rtf.Heading("Changed by Telemetry Tamer").Paragraph("This setting was fixed here. Undo fix puts back the values it had before.");
        }

        if (check.SettingsPath is { } path) rtf.Heading("Where to find it").Paragraph(path);

        if (r.Evidence.Count > 0)
        {
            rtf.Heading("What was found");
            foreach (Evidence e in r.Evidence) rtf.Evidence(e.Location, e.Value, e.Decisive);
        }

        SetRtf(rtf.ToString());

        bool undo = r.Verdict == Verdict.Private && _selectedHasUndo;
        bool canFix = r.Verdict != Verdict.Private && plan.Ops.Count > 0;
        Native.SetWindowTextW(_btnFix, undo ? "Undo fix" : "Fix");
        Native.EnableWindow(_btnFix, undo || canFix);
        Native.SendMessageW(_btnFix, Native.BCM_SETSHIELD, 0, (undo ? _app.UndoNeedsAdmin(check.Id) : canFix && plan.NeedsAdmin) && !Identity.IsElevated ? 1 : 0);
        Native.EnableWindow(_btnSettings, check.SettingsUri is not null);
        Native.EnableWindow(_btnIgnore, true);
        Native.SetWindowTextW(_btnIgnore, r.Ignored ? "Stop ignoring" : "Ignore");
        Native.EnableWindow(_btnDocs, check.DocUrl is not null);
    }

    private void SetRtf(string rtf)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(rtf + "\0");
        var options = new Native.SETTEXTEX { Flags = Native.ST_DEFAULT, CodePage = 1252 };
        fixed (byte* p = bytes)
        {
            Native.SendMessageW(_details, Native.EM_SETTEXTEX, (nuint)(&options), (nint)p);
        }
        Native.SendMessageW(_details, Native.EM_SETSEL, 0, 0);
    }

    // ---- Commands ----------------------------------------------------------------------------

    private void OnCommand(int id, uint code, nint control)
    {
        switch (id)
        {
            case IdNav when code == Native.LBN_SELCHANGE && !_filling:
            {
                int index = (int)Native.SendMessageW(_nav, Native.LB_GETCURSEL, 0, 0);
                if (index >= 0 && index < _navItems.Count)
                {
                    _navKind = _navItems[index].Kind;
                    _navCategory = _navItems[index].Category;
                    _navChosen = true;
                    _selectedId = null;
                    FillRows();
                }
                break;
            }
            case IdList when code == Native.LBN_SELCHANGE && !_filling:
                _selectedId = Selected()?.Check.Id;
                ShowDetails();
                break;
            case IdList when code == Native.LBN_DBLCLK:
                if (Selected() is { } row && row.Verdict != Verdict.Private) _app.Fix([row.Check], _hwnd);
                break;
            case IdScan when code == Native.BN_CLICKED:
                _app.ScanNow();
                break;
            case IdFixAll when code == Native.BN_CLICKED:
                if (_scan is { } scan)
                {
                    _app.Fix(scan.Results.Where(r => r.NeedsAttention || r.NeedsReview).Select(r => r.Check).ToList(), _hwnd);
                }
                break;
            case IdMore when code == Native.BN_CLICKED:
            {
                Native.GetWindowRect(_btnMore, out Native.RECT rect);
                _app.ShowMenu(_hwnd, rect.Right, rect.Bottom, fromTray: false);
                break;
            }
            case IdFix when code == Native.BN_CLICKED:
                if (Selected() is { } selected)
                {
                    if (selected.Verdict == Verdict.Private && _selectedHasUndo) _app.Undo([selected.Check], _hwnd);
                    else _app.Fix([selected.Check], _hwnd);
                }
                break;
            case IdSettings when code == Native.BN_CLICKED:
                if (Selected()?.Check.SettingsUri is { } uri) Dialogs.Open(_hwnd, uri);
                break;
            case IdIgnore when code == Native.BN_CLICKED:
                if (Selected() is { } toIgnore) _app.ToggleIgnore(toIgnore.Check.Id);
                break;
            case IdDocs when code == Native.BN_CLICKED:
                if (Selected()?.Check.DocUrl is { } url) Dialogs.Open(_hwnd, url);
                break;
        }
        _ = control;
    }

    // ---- Painting ----------------------------------------------------------------------------

    private void OnPaint()
    {
        Native.PAINTSTRUCT ps;
        nint target = Native.BeginPaint(_hwnd, &ps);
        Native.GetClientRect(_hwnd, out Native.RECT client);
        nint buffer = Native.BeginBufferedPaint(target, &client, 0, 0, out nint hdc);
        if (buffer == 0) hdc = target;

        Native.FillRect(hdc, &client, _theme.WindowBrush);
        Native.SetBkMode(hdc, Native.TRANSPARENT);

        // Frames behind the list and the details pane.
        Frame(hdc, _listFrame);
        Frame(hdc, _detailsFrame);

        DrawHeader(hdc, client.Width);

        if (buffer != 0) Native.EndBufferedPaint(buffer, true);
        Native.EndPaint(_hwnd, &ps);
    }

    private void Frame(nint hdc, Native.RECT rect)
    {
        Native.FillRect(hdc, &rect, _theme.BorderBrush);
        var inner = new Native.RECT(rect.Left + 1, rect.Top + 1, rect.Right - 1, rect.Bottom - 1);
        Native.FillRect(hdc, &inner, _theme.SurfaceBrush);
    }

    private void DrawHeader(nint hdc, int width)
    {
        int pad = S(16);
        ScanResult? scan = _scan;

        uint color;
        string inner;
        string headline;
        if (scan is null)
        {
            color = _theme.Neutral;
            inner = Glyph.QuestionInner;
            headline = "Scanning…";
        }
        else if (scan.AttentionCount > 0)
        {
            color = _theme.Warn;
            inner = Glyph.BangInner;
            headline = ReportWriter.Headline(scan);
        }
        else
        {
            color = _theme.Ok;
            inner = Glyph.CheckInner;
            headline = ReportWriter.Headline(scan);
        }

        var disc = new Native.RECT(pad, S(20), pad + S(44), S(20) + S(44));
        DrawText(hdc, Glyph.CircleFill, _theme.FontIconsLarge, color, disc, Native.DT_CENTER | Native.DT_VCENTER | Native.DT_SINGLELINE);
        DrawText(hdc, inner, _theme.FontIconsLarge, _theme.OnStatus, disc, Native.DT_CENTER | Native.DT_VCENTER | Native.DT_SINGLELINE);

        Native.GetWindowRect(_btnScan, out Native.RECT scanButton);
        Native.GetWindowRect(_hwnd, out Native.RECT window);
        int textRight = Math.Max(pad + S(200), width - (window.Right - scanButton.Left) - S(8));

        int textLeft = pad + S(58);
        var title = new Native.RECT(textLeft, S(14), textRight, S(48));
        DrawText(hdc, headline, _theme.FontTitle, _theme.Text, title, Native.DT_SINGLELINE | Native.DT_END_ELLIPSIS | Native.DT_NOPREFIX);

        if (scan is not null)
        {
            string sub = "Last scan " + LocalFormat.Friendly(scan.TimeUtc)
                + (_app.LastReason.Length > 0 ? " (" + _app.LastReason + ")" : "")
                + "  ·  " + TierInfo.Name(scan.Profile) + " profile"
                + "  ·  " + scan.PrivateCount + " of " + scan.ScoredCount + " private"
                + "  ·  " + scan.Os.FriendlyName;
            var subtitle = new Native.RECT(textLeft, S(48), textRight, S(70));
            DrawText(hdc, sub, _theme.Font, _theme.TextDim, subtitle, Native.DT_SINGLELINE | Native.DT_END_ELLIPSIS | Native.DT_NOPREFIX);
        }
    }

    private static void DrawText(nint hdc, string text, nint font, uint color, Native.RECT rect, uint format)
    {
        nint old = Native.SelectObject(hdc, font);
        Native.SetTextColor(hdc, color);
        fixed (char* p = text)
        {
            Native.DrawTextW(hdc, p, text.Length, &rect, format);
        }
        Native.SelectObject(hdc, old);
    }

    private void OnDrawItem(Native.DRAWITEMSTRUCT* dis)
    {
        if (dis->CtlType != Native.ODT_LISTBOX || dis->ItemId == uint.MaxValue) return;

        Native.RECT item = dis->Item;
        nint buffer = Native.BeginBufferedPaint(dis->Hdc, &item, 0, 0, out nint hdc);
        if (buffer == 0) hdc = dis->Hdc;
        Native.SetBkMode(hdc, Native.TRANSPARENT);

        bool selected = (dis->ItemState & Native.ODS_SELECTED) != 0;
        if (dis->CtlId == IdNav) DrawNavItem(hdc, item, (int)dis->ItemId, selected);
        else DrawRow(hdc, item, (int)dis->ItemId, selected);

        if ((dis->ItemState & Native.ODS_FOCUS) != 0 && (dis->ItemState & Native.ODS_NOFOCUSRECT) == 0)
        {
            var focus = new Native.RECT(item.Left + 1, item.Top + 1, item.Right - 1, item.Bottom - 1);
            Native.SetTextColor(hdc, _theme.Text);
            Native.DrawFocusRect(hdc, &focus);
        }

        if (buffer != 0) Native.EndBufferedPaint(buffer, true);
    }

    private void DrawNavItem(nint hdc, Native.RECT rect, int index, bool selected)
    {
        Native.FillRect(hdc, &rect, _theme.WindowBrush);
        if (index < 0 || index >= _navItems.Count) return;
        NavItem item = _navItems[index];

        var pill = new Native.RECT(rect.Left, rect.Top + S(2), rect.Right - S(2), rect.Bottom - S(2));
        if (selected)
        {
            FillRounded(hdc, pill, _theme.Selection, S(6));
            var bar = new Native.RECT(pill.Left, pill.Top + S(9), pill.Left + S(3), pill.Bottom - S(9));
            FillRounded(hdc, bar, _theme.HighContrast ? _theme.SelectionText : _theme.Accent, S(3));
        }

        // A thin rule separates the two overview entries from the categories.
        if (item.Kind == NavKind.Category && index > 0 && _navItems[index - 1].Kind != NavKind.Category)
        {
            var rule = new Native.RECT(rect.Left + S(8), rect.Top, rect.Right - S(10), rect.Top + 1);
            Native.FillRect(hdc, &rule, _theme.BorderBrush);
        }

        uint textColor = selected ? _theme.SelectionText : _theme.Text;
        var label = new Native.RECT(pill.Left + S(14), pill.Top, pill.Right - S(44), pill.Bottom);
        DrawText(hdc, item.Label, selected ? _theme.FontBold : _theme.Font, textColor, label,
            Native.DT_SINGLELINE | Native.DT_VCENTER | Native.DT_END_ELLIPSIS | Native.DT_NOPREFIX);

        int number = item.Kind is NavKind.Category or NavKind.Attention ? item.Attention : item.Count;
        if (number > 0 || item.Kind is NavKind.All or NavKind.Ignored)
        {
            bool warn = item.Kind is NavKind.Category or NavKind.Attention;
            var count = new Native.RECT(pill.Right - S(44), pill.Top, pill.Right - S(12), pill.Bottom);
            DrawText(hdc, number.ToString(System.Globalization.CultureInfo.InvariantCulture), _theme.FontSmall,
                warn ? (selected && _theme.HighContrast ? textColor : _theme.Warn) : (selected ? textColor : _theme.TextDim),
                count, Native.DT_SINGLELINE | Native.DT_VCENTER | Native.DT_RIGHT);
        }
    }

    private void DrawRow(nint hdc, Native.RECT rect, int index, bool selected)
    {
        Native.FillRect(hdc, &rect, selected ? _theme.SelectionBrush : _theme.SurfaceBrush);
        if (index < 0 || index >= _rows.Count) return;
        CheckResult r = _rows[index];

        if (selected)
        {
            var bar = new Native.RECT(rect.Left, rect.Top + S(12), rect.Left + S(3), rect.Bottom - S(12));
            FillRounded(hdc, bar, _theme.HighContrast ? _theme.SelectionText : _theme.Accent, S(3));
        }

        (uint color, string inner) = r switch
        {
            { NeedsAttention: true } => (_theme.Warn, Glyph.BangInner),
            { NeedsReview: true } => (_theme.Neutral, Glyph.QuestionInner),
            { Verdict: Verdict.Private } => (_theme.Ok, Glyph.CheckInner),
            _ => (_theme.Neutral, Glyph.MinusInner),
        };
        uint textColor = selected ? _theme.SelectionText : _theme.Text;
        uint dimColor = selected && _theme.HighContrast ? _theme.SelectionText : _theme.TextDim;
        if (_theme.HighContrast) color = textColor;

        var glyph = new Native.RECT(rect.Left + S(12), rect.Top, rect.Left + S(34), rect.Bottom);
        DrawText(hdc, Glyph.CircleFill, _theme.FontIcons, color, glyph, Native.DT_CENTER | Native.DT_VCENTER | Native.DT_SINGLELINE);
        DrawText(hdc, inner, _theme.FontIcons, _theme.HighContrast ? (selected ? _theme.Selection : _theme.Window) : _theme.OnStatus, glyph,
            Native.DT_CENTER | Native.DT_VCENTER | Native.DT_SINGLELINE);

        int left = rect.Left + S(44), right = rect.Right - S(12);
        var title = new Native.RECT(left, rect.Top + S(8), right, rect.Top + S(29));
        DrawText(hdc, r.Check.Title, _theme.Font, textColor, title, Native.DT_SINGLELINE | Native.DT_END_ELLIPSIS | Native.DT_NOPREFIX);

        uint stateColor = _theme.HighContrast ? textColor
            : r.NeedsAttention ? _theme.Warn
            : r.Verdict == Verdict.Private && r.InProfile ? _theme.Ok
            : dimColor;
        string secondary = _navKind == NavKind.Category ? TierInfo.Name(r.Check.Tier) : CategoryInfo.Name(r.Check.Category);
        if (r.Ignored) secondary += "  ·  ignored";
        else if (!r.InProfile) secondary += "  ·  not in profile";

        // State on the left of the second line in its colour, context after it in grey.
        var line = new Native.RECT(left, rect.Top + S(29), right, rect.Bottom - S(6));
        nint old = Native.SelectObject(hdc, _theme.FontSmall);
        fixed (char* p = r.State)
        {
            Native.GetTextExtentPoint32W(hdc, p, r.State.Length, out Native.SIZE size);
            Native.SelectObject(hdc, old);
            DrawText(hdc, r.State, _theme.FontSmall, stateColor, line, Native.DT_SINGLELINE | Native.DT_END_ELLIPSIS | Native.DT_NOPREFIX);
            var rest = new Native.RECT(Math.Min(right, left + size.Cx + S(10)), line.Top, right, line.Bottom);
            if (rest.Width > S(30))
            {
                DrawText(hdc, "·  " + secondary, _theme.FontSmall, dimColor, rest, Native.DT_SINGLELINE | Native.DT_END_ELLIPSIS | Native.DT_NOPREFIX);
            }
        }

        var divider = new Native.RECT(left, rect.Bottom - 1, rect.Right, rect.Bottom);
        if (!selected) Native.FillRect(hdc, &divider, _theme.BorderBrush);
    }

    private static void FillRounded(nint hdc, Native.RECT rect, uint color, int radius)
    {
        nint brush = Native.CreateSolidBrush(color);
        nint oldBrush = Native.SelectObject(hdc, brush);
        nint oldPen = Native.SelectObject(hdc, Native.GetStockObject(Native.NULL_PEN));
        Native.RoundRect(hdc, rect.Left, rect.Top, rect.Right + 1, rect.Bottom + 1, radius, radius);
        Native.SelectObject(hdc, oldPen);
        Native.SelectObject(hdc, oldBrush);
        Native.DeleteObject(brush);
    }

    // ---- Window procedure --------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint StaticWndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        Dashboard? self = s_current;
        if (self is null) return Native.DefWindowProcW(hwnd, msg, wParam, lParam);
        try
        {
            return self.WndProc(hwnd, msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            // An exception must not unwind into the window manager.
            Log.Error("Dashboard", ex);
            return Native.DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    private nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        switch (msg)
        {
            case Native.WM_CREATE:
                OnCreate(hwnd);
                return 0;

            case Native.WM_SIZE:
                Layout();
                return 0;

            case Native.WM_GETMINMAXINFO:
            {
                var info = (Native.MINMAXINFO*)lParam;
                info->MinTrackSize.X = S(1040);
                info->MinTrackSize.Y = S(560);
                return 0;
            }

            case Native.WM_ERASEBKGND:
                return 1;

            case Native.WM_PAINT:
                OnPaint();
                return 0;

            case Native.WM_DRAWITEM:
                OnDrawItem((Native.DRAWITEMSTRUCT*)lParam);
                return 1;

            case Native.WM_MEASUREITEM:
            {
                var mis = (Native.MEASUREITEMSTRUCT*)lParam;
                mis->ItemHeight = (uint)S(mis->CtlId == IdNav ? 38 : 54);
                return 1;
            }

            case Native.WM_CTLCOLORLISTBOX:
                return lParam == _nav ? _theme.WindowBrush : _theme.SurfaceBrush;

            case Native.WM_CTLCOLORBTN or Native.WM_CTLCOLORSTATIC:
                Native.SetBkMode((nint)wParam, Native.TRANSPARENT);
                return _theme.WindowBrush;

            case Native.WM_COMMAND:
                OnCommand((int)Native.LoWordU(wParam), Native.HiWordU(wParam), lParam);
                return 0;

            case Native.WM_SETFOCUS:
                Native.SetFocus(_list);
                return 0;

            case Native.WM_ACTIVATE:
                if (Native.LoWordU(wParam) != 0) _app.DashboardActivated();
                break;

            case Native.WM_DPICHANGED:
            {
                var suggested = (Native.RECT*)lParam;
                _theme.Refresh(Native.HiWordU(wParam));
                Native.SetWindowPos(hwnd, 0, suggested->Left, suggested->Top, suggested->Width, suggested->Height,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                ApplyTheme();
                return 0;
            }

            case Native.WM_SETTINGCHANGE or Native.WM_THEMECHANGED or Native.WM_SYSCOLORCHANGE:
                _theme.Refresh(Native.GetDpiForWindow(hwnd));
                ApplyTheme();
                break;

            case Native.WM_CLOSE:
                Native.DestroyWindow(hwnd);
                return 0;

            case Native.WM_DESTROY:
                _theme.Dispose();
                _hwnd = 0;
                s_current = null;
                _app.DashboardClosed();
                return 0;
        }

        return Native.DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}

internal enum StatusTone { Good, Warn, Neutral }

/// <summary>Builds the small RTF document shown in the details pane.</summary>
internal sealed class Rtf
{
    private readonly StringBuilder _sb = new(2048);

    public Rtf(Theme theme)
    {
        string face = Environment.OSVersion.Version.Build >= 22000 ? "Segoe UI Variable Text" : "Segoe UI";
        _sb.Append(@"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fswiss ").Append(face).Append(@";}{\f1\fmodern Consolas;}}");
        _sb.Append(@"{\colortbl ;");
        Color(theme.Text);      // cf1
        Color(theme.TextDim);   // cf2
        Color(theme.Accent);    // cf3
        Color(theme.Ok);        // cf4
        Color(theme.Warn);      // cf5
        _sb.Append('}');
        _sb.Append(@"\pard\cf1\f0\fs21 ");
    }

    private void Color(uint colorRef) =>
        _sb.Append(@"\red").Append(colorRef & 0xFF).Append(@"\green").Append((colorRef >> 8) & 0xFF).Append(@"\blue").Append((colorRef >> 16) & 0xFF).Append(';');

    public Rtf Title(string text)
    {
        _sb.Append(@"\pard\sa60\cf1\f0\fs32\b ");
        Escape(text);
        _sb.Append(@"\b0\par ");
        return this;
    }

    /// <summary>The status line: green when private, amber when it needs attention, grey otherwise.</summary>
    public Rtf Status(string text, StatusTone tone)
    {
        _sb.Append(@"\pard\sa40\f0\fs21\b ").Append(tone switch
        {
            StatusTone.Good => @"\cf4 ",
            StatusTone.Warn => @"\cf5 ",
            _ => @"\cf2 ",
        });
        Escape(text);
        _sb.Append(@"\b0\par ");
        return this;
    }

    public Rtf Heading(string text)
    {
        _sb.Append(@"\pard\sb200\sa60\cf1\f0\fs21\b ");
        Escape(text);
        _sb.Append(@"\b0\par ");
        return this;
    }

    public Rtf Paragraph(string text)
    {
        _sb.Append(@"\pard\sa100\cf1\f0\fs21 ");
        Escape(text);
        _sb.Append(@"\par ");
        return this;
    }

    public Rtf Dim(string text)
    {
        _sb.Append(@"\pard\sa100\cf2\f0\fs19 ");
        Escape(text);
        _sb.Append(@"\par ");
        return this;
    }

    public Rtf Bullet(string text)
    {
        _sb.Append(@"\pard\fi-200\li200\sa60\cf1\f0\fs21 \bullet  ");
        Escape(text);
        _sb.Append(@"\par ");
        return this;
    }

    public Rtf Evidence(string location, string value, bool decisive)
    {
        _sb.Append(@"\pard\fi-200\li200\sa50\f1\fs18 ").Append(decisive ? @"\cf1 " : @"\cf2 ");
        Escape(location);
        _sb.Append(@"\line ").Append(decisive ? @"\b " : "");
        Escape("= " + value);
        _sb.Append(decisive ? @"\b0" : "").Append(@"\par ");
        return this;
    }

    private void Escape(string text)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case '\\': _sb.Append(@"\\"); break;
                case '{': _sb.Append(@"\{"); break;
                case '}': _sb.Append(@"\}"); break;
                case '\n': _sb.Append(@"\line "); break;
                case '\r': break;
                default:
                    if (c < 0x80) _sb.Append(c);
                    else _sb.Append(@"\u").Append((short)c).Append('?');
                    break;
            }
        }
    }

    public override string ToString() => _sb.ToString() + "}";
}
