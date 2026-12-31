using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static Art;

sealed class TrayMenu : Form {
    const int DwmWindowCornerPreference = 33;
    const int DwmBorderColor = 34;
    const int DwmRound = 2;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int val, int size);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(nint hwnd);

    sealed record Palette(
        int Bg, int HeadBg, int Hover, int Line, int Border,
        int Text, int Secondary, int Muted,
        int KbdBg, int KbdBorder,
        int SwitchOn, int SwitchOnInk, int SwitchOff, int SwitchOffThumb);

    static readonly Palette DarkPalette = new(
        Bg: 0x20201F, HeadBg: 0x1B1B1A, Hover: 0x2C2C2B, Line: 0x2E2E2C, Border: 0x353532,
        Text: 0xE6E6E4, Secondary: 0x9B9A97, Muted: 0x6E6D69,
        KbdBg: 0x252523, KbdBorder: 0x363633,
        SwitchOn: 0xD9D9D6, SwitchOnInk: 0x191918, SwitchOff: 0x3A3A38, SwitchOffThumb: 0xB8B7B2);

    static readonly Palette LightPalette = new(
        Bg: 0xF2F1ED, HeadBg: 0xEAE9E4, Hover: 0xE1DFD9, Line: 0xDBD9D2, Border: 0xCECCC4,
        Text: 0x262523, Secondary: 0x5E5C57, Muted: 0x86837C,
        KbdBg: 0xF5F4F0, KbdBorder: 0xCECCC4,
        SwitchOn: 0x2E2D2B, SwitchOnInk: 0xF2F1ED, SwitchOff: 0xC6C4BC, SwitchOffThumb: 0xF4F3F0);

    public sealed record Entry(string Text, int Icon, Action Run, bool Toggle = false, bool Checked = false, bool Dot = false, bool SeparatorBefore = false);

    const int LogicalWidth = 256, HeaderHeight = 78, ItemHeight = 34, PadX = 6, PadY = 6, SepHeight = 11;

    readonly System.Windows.Forms.Timer fade = new() { Interval = 14 };
    List<Entry> entries = new();
    RectangleF[] itemRects = Array.Empty<RectangleF>();
    string version = "5.0.1", statusLine = "";
    bool dark;
    float scale = 1f;
    int hoverIndex = -1, pressedIndex = -1;
    double targetOpacity = 1;

    protected override CreateParams CreateParams {
        get {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
            return cp;
        }
    }

    public TrayMenu() {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        fade.Tick += (_, _) => {
            if (Opacity + 0.28 >= targetOpacity) { Opacity = targetOpacity; fade.Stop(); }
            else Opacity += 0.28;
        };
    }

    static bool ResolveDark() {
        try {
            string path = Path.Combine(Local.Home, "ui-theme.txt");
            if (File.Exists(path)) {
                string raw = File.ReadAllText(path).Trim().ToLowerInvariant();
                if (raw == "dark") return true;
                if (raw == "light") return false;
            }
        } catch { }
        try {
            var val = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            if (val is int m) return m == 0;
        } catch { }
        return DarkTaskbar();
    }

    Palette Theme => dark ? DarkPalette : LightPalette;

    void ApplyChrome() {
        var pal = Theme;
        BackColor = C(pal.Bg);
        if (!IsHandleCreated) return;
        try {
            int round = DwmRound;
            DwmSetWindowAttribute(Handle, DwmWindowCornerPreference, ref round, sizeof(int));
            int b = pal.Border;
            int colorRef = ((b & 0xFF) << 16) | (b & 0xFF00) | ((b >> 16) & 0xFF);
            DwmSetWindowAttribute(Handle, DwmBorderColor, ref colorRef, sizeof(int));
        } catch { }
    }

    int MeasureLogicalHeight() {
        int h = HeaderHeight + PadY * 2;
        foreach (var e in entries) {
            if (e.SeparatorBefore) h += SepHeight;
            h += ItemHeight;
        }
        return h;
    }

    void RebuildLayout() {
        itemRects = new RectangleF[entries.Count];
        float y = HeaderHeight + PadY;
        for (int i = 0; i < entries.Count; i++) {
            if (entries[i].SeparatorBefore) y += SepHeight;
            itemRects[i] = new RectangleF(PadX, y, LogicalWidth - PadX * 2, ItemHeight);
            y += ItemHeight;
        }
    }

    public void Popup(Point anchor, string ver, string status, List<Entry> items) {
        entries = items;
        version = ver;
        statusLine = status;
        dark = ResolveDark();
        hoverIndex = -1;
        pressedIndex = -1;
        RebuildLayout();

        var screen = Screen.FromPoint(anchor);
        var area = screen.WorkingArea;
        if (Screen.FromControl(this).DeviceName != screen.DeviceName) {
            Location = area.Location;
        }
        scale = Math.Max(1f, DeviceDpi / 96f);
        int w = (int)Math.Round(LogicalWidth * scale);
        int h = (int)Math.Round(MeasureLogicalHeight() * scale);
        Size = new Size(w, h);

        int margin = (int)Math.Round(10 * scale);
        int x = Math.Clamp(anchor.X - w / 2, area.Left + margin, Math.Max(area.Left + margin, area.Right - w - margin));
        int y = anchor.Y - h - margin;
        if (y < area.Top + margin) y = Math.Min(anchor.Y + margin, area.Bottom - h - margin);
        if (y + h > area.Bottom - margin) y = area.Bottom - h - margin;
        Location = new Point(x, y);

        ApplyChrome();
        Invalidate();
        Opacity = 0.01;
        Show();
        SetForegroundWindow(Handle);
        Activate();
        fade.Start();
    }

    protected override void OnDeactivate(EventArgs e) {
        base.OnDeactivate(e);
        fade.Stop();
        Hide();
    }

    int HitIndex(Point pt) {
        float lx = pt.X / scale, ly = pt.Y / scale;
        for (int i = 0; i < itemRects.Length; i++) {
            if (itemRects[i].Contains(lx, ly)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        int idx = HitIndex(e.Location);
        if (idx != hoverIndex) {
            hoverIndex = idx;
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e) {
        base.OnMouseLeave(e);
        if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) {
            pressedIndex = HitIndex(e.Location);
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int idx = HitIndex(e.Location);
        bool fire = idx >= 0 && idx == pressedIndex;
        pressedIndex = -1;
        if (fire) Trigger(idx);
        else Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { Hide(); return; }
        if (entries.Count == 0) return;
        if (e.KeyCode == Keys.Down) {
            hoverIndex = (hoverIndex + 1) % entries.Count;
            Invalidate();
        } else if (e.KeyCode == Keys.Up) {
            hoverIndex = hoverIndex <= 0 ? entries.Count - 1 : hoverIndex - 1;
            Invalidate();
        } else if (e.KeyCode is Keys.Enter or Keys.Space && hoverIndex >= 0) {
            Trigger(hoverIndex);
        }
    }

    void Trigger(int idx) {
        if (idx < 0 || idx >= entries.Count) return;
        var action = entries[idx].Run;
        Hide();
        BeginInvoke(() => action?.Invoke());
    }

    protected override void OnPaint(PaintEventArgs e) {
        RenderMenu(e.Graphics, scale, dark, version, statusLine, entries, itemRects, hoverIndex, pressedIndex);
    }

    static void RenderMenu(Graphics g, float sc, bool isDark, string ver, string status, List<Entry> items, RectangleF[] rects, int hover, int pressed) {
        var pal = isDark ? DarkPalette : LightPalette;
        Setup(g);
        g.ScaleTransform(sc, sc);

        int h = HeaderHeight + PadY * 2;
        foreach (var item in items) { if (item.SeparatorBefore) h += SepHeight; h += ItemHeight; }

        using (var bg = new SolidBrush(C(pal.Bg))) g.FillRectangle(bg, 0, 0, LogicalWidth, h);
        using (var hbg = new SolidBrush(C(pal.HeadBg))) g.FillRectangle(hbg, 0, 0, LogicalWidth, HeaderHeight);
        using (var line = new Pen(C(pal.Line), 1f)) g.DrawLine(line, 0, HeaderHeight - 0.5f, LogicalWidth, HeaderHeight - 0.5f);

        // VH geometric brand mark (same polygons as Art.Logo)
        var st = g.Save();
        g.TranslateTransform(14, 12);
        g.ScaleTransform(16f / 64f, 16f / 64f);
        g.TranslateTransform(32, 32); g.ScaleTransform(1.18f, 1.18f); g.TranslateTransform(-32, -32);
        using (var ink = new SolidBrush(C(pal.Text))) {
            g.FillPolygon(ink, new PointF[] { new(7, 16), new(16, 16), new(20.25f, 38), new(31.5f, 16), new(40.5f, 16), new(24, 48), new(14.5f, 48) });
            g.FillPolygon(ink, new PointF[] { new(29, 28), new(46, 28), new(44.5f, 36), new(27, 36) });
            g.FillPolygon(ink, new PointF[] { new(48, 16), new(57, 16), new(49, 48), new(40, 48) });
        }
        g.Restore(st);

        DrawLabel(g, "VoxH", 36, 10, 52, 20, 13.5f, pal.Text, true, "Segoe UI");
        DrawLabel(g, ver, 76, 11.5f, 48, 18, 11f, pal.Muted, false, "Segoe UI");

        // Keycap badge "Win + H"
        using (var kpath = Pill(new RectangleF(186, 10.5f, 56, 19), 4f)) {
            using var kb = new SolidBrush(C(pal.KbdBg));
            using var kp = new Pen(C(pal.KbdBorder), 1f);
            g.FillPath(kb, kpath);
            g.DrawPath(kp, kpath);
        }
        DrawLabel(g, "Win + H", 186, 10.5f, 56, 19, 10.5f, pal.Secondary, true, "Consolas", StringAlignment.Center);

        // Status subtitle
        var lines=status.Split('\n',2);
        DrawLabel(g, lines[0], 14, 33, LogicalWidth - 28, 18, 11.5f, pal.Text, false);
        if(lines.Length>1)DrawLabel(g, lines[1], 14, 51, LogicalWidth - 28, 18, 11.5f, pal.Secondary, false);

        // Menu items
        for (int i = 0; i < items.Count; i++) {
            var item = items[i];
            var r = rects[i];
            if (item.SeparatorBefore) {
                float sy = r.Y - SepHeight / 2f;
                using var sep = new Pen(C(pal.Line), 1f);
                g.DrawLine(sep, 12, sy, LogicalWidth - 12, sy);
            }
            if (i == hover || i == pressed) {
                using var hp = Pill(r, 6f);
                using var hb = new SolidBrush(C(pal.Hover));
                g.FillPath(hb, hp);
            }
            int iconColor = i == hover ? pal.Text : pal.Secondary;
            int textColor = item.Icon == 4 ? (i == hover ? pal.Text : pal.Secondary) : pal.Text;
            DrawGlyph(g, item.Icon, r.X + 10, r.Y + (r.Height - 14) / 2f, iconColor);
            float rightReserve = item.Toggle ? 44 : item.Dot ? 22 : 10;
            DrawLabel(g, item.Text, r.X + 32, r.Y, r.Width - 32 - rightReserve, r.Height, 12.5f, textColor, false);

            if (item.Toggle) {
                float sx = r.Right - 36, sy = r.Y + (r.Height - 16) / 2f;
                using var track = Pill(new RectangleF(sx, sy, 28, 16), 8f);
                using var tb = new SolidBrush(C(item.Checked ? pal.SwitchOn : pal.SwitchOff));
                g.FillPath(tb, track);
                using var thumb = new SolidBrush(C(item.Checked ? pal.SwitchOnInk : pal.SwitchOffThumb));
                g.FillEllipse(thumb, item.Checked ? sx + 14.5f : sx + 2.5f, sy + 2.5f, 11f, 11f);
            } else if (item.Dot) {
                using var db = new SolidBrush(C(pal.Text));
                g.FillEllipse(db, r.Right - 14, r.Y + (r.Height - 5) / 2f, 5f, 5f);
            }
        }
    }

    static void DrawLabel(Graphics g, string text, float x, float y, float w, float h, float size, int col, bool bold,
                          string font = "Microsoft YaHei UI", StringAlignment align = StringAlignment.Near) {
        using var f = new Font(font, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var b = new SolidBrush(C(col));
        using var fmt = new StringFormat(StringFormat.GenericTypographic) {
            LineAlignment = StringAlignment.Center,
            Alignment = align,
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter
        };
        g.DrawString(text ?? "", f, b, new RectangleF(x, y, w, h), fmt);
    }

    static void DrawGlyph(Graphics g, int id, float left, float top, int col) {
        var st = g.Save();
        g.TranslateTransform(left, top);
        using var p = new Pen(C(col), 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        void L(float x1, float y1, float x2, float y2) => g.DrawLine(p, x1, y1, x2, y2);
        void R(float x, float y, float w, float h, float r) { using var path = Pill(new(x, y, w, h), r); g.DrawPath(p, path); }
        switch (id) {
            case 0: // Offline / Local chip
                R(3, 3, 8, 8, 1.5f);
                L(5.5f, 1, 5.5f, 3); L(8.5f, 1, 8.5f, 3);
                L(5.5f, 11, 5.5f, 13); L(8.5f, 11, 8.5f, 13);
                L(1, 5.5f, 3, 5.5f); L(1, 8.5f, 3, 8.5f);
                L(11, 5.5f, 13, 5.5f); L(11, 8.5f, 13, 8.5f);
                break;
            case 1: // Review word / book
                R(2.5f, 1.5f, 9, 11, 1.5f);
                L(5, 4.5f, 9, 4.5f); L(5, 7.5f, 8.5f, 7.5f);
                break;
            case 2: // Settings sliders
                L(1.5f, 3.5f, 12.5f, 3.5f); L(1.5f, 7, 12.5f, 7); L(1.5f, 10.5f, 12.5f, 10.5f);
                using (var fb = new SolidBrush(C(col))) {
                    g.FillEllipse(fb, 3.5f, 2, 3, 3);
                    g.FillEllipse(fb, 8, 5.5f, 3, 3);
                    g.FillEllipse(fb, 4.5f, 9, 3, 3);
                }
                break;
            case 3: // Reconnect / Refresh arc
                g.DrawArc(p, 2, 2, 10, 10, -45, 290);
                L(10.5f, 1.5f, 11.8f, 4.5f); L(8.6f, 4.2f, 11.8f, 4.5f);
                break;
            case 4: // Exit
                L(6, 2, 2.5f, 2); L(2.5f, 2, 2.5f, 12); L(2.5f, 12, 6, 12);
                L(6.5f, 7, 12, 7); L(9.5f, 4.5f, 12, 7); L(9.5f, 9.5f, 12, 7);
                break;
        }
        g.Restore(st);
    }

    public static int RenderPreview() {
        var sample = new List<Entry> {
            new("仅本地识别", 0, () => { }, Toggle: true, Checked: false),
            new("听写设置", 2, () => { }),
            new("重新连接 Win + H", 3, () => { }),
            new("退出并恢复系统 Win + H", 4, () => { }, SeparatorBefore: true)
        };
        var rects = new RectangleF[sample.Count];
        float y = HeaderHeight + PadY;
        for (int i = 0; i < sample.Count; i++) {
            if (sample[i].SeparatorBefore) y += SepHeight;
            rects[i] = new RectangleF(PadX, y, LogicalWidth - PadX * 2, ItemHeight);
            y += ItemHeight;
        }
        int lh = HeaderHeight + PadY * 2 + sample.Count * ItemHeight + SepHeight;
        foreach (bool isDark in new[] { true, false }) {
            int sc = 2;
            using var bmp = new Bitmap(LogicalWidth * sc, lh * sc);
            using var g = Graphics.FromImage(bmp);
            RenderMenu(g, sc, isDark, "5.0.1", "自动切换 · 连接 240 ms", sample, rects, 2, -1);
            using var border = new Pen(C(isDark ? DarkPalette.Border : LightPalette.Border), 1f);
            g.DrawRectangle(border, 0.5f, 0.5f, LogicalWidth - 1, lh - 1);
            bmp.Save(isDark ? "TrayMenu-Dark.png" : "TrayMenu-Light.png", ImageFormat.Png);
        }
        return 0;
    }

    protected override void Dispose(bool disposing) {
        if (disposing) fade.Dispose();
        base.Dispose(disposing);
    }
}
