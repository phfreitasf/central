// Central: bateria do mouse e telas (liga/desliga e brilho) num app de bandeja só.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// ── configurações (HKCU\Software\Central) ───────────────────────────────
static class Cfg {
    const string Key = @"Software\Central", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Central";

    public static bool Get(string name, bool def) {
        try {
            using (var k = Registry.CurrentUser.OpenSubKey(Key)) {
                object v = k == null ? null : k.GetValue(name);
                return v == null ? def : Convert.ToInt32(v) != 0;
            }
        } catch { return def; }
    }
    public static string GetStr(string name) {
        try { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k == null ? null : k.GetValue(name) as string; } catch { return null; }
    }
    public static void SetStr(string name, string v) {
        try {
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) { if (v == null) k.DeleteValue(name, false); else k.SetValue(name, v); }
        } catch { }
    }
    public static void Set(string name, bool v) {
        try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, v ? 1 : 0, RegistryValueKind.DWord); } catch { }
    }
    // se o exe mudou de pasta, o registro de iniciar com o Windows passa a apontar pro novo lugar
    public static void FixAutostartPath() {
        try { if (Autostart) Autostart = true; } catch { }
    }

    public static bool Autostart {
        get { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; } catch { return false; } }
        set {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) {
                if (value) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --bandeja");
                else k.DeleteValue(RunName, false);
            }
        }
    }
}

// ── cores do Windows 11 (claro/escuro + cor de destaque) ─────────────────
static class Pal {
    public static bool Light;
    public static Color Bg, Card, Border, Text, Sub, Track, Accent, OnAccent;
    static readonly string title = Has("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";
    static readonly string body = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";

    static bool Has(string name) { using (var f = new Font(name, 10f)) return f.Name == name; }

    // true se algo mudou
    public static bool Load() {
        bool l = Theme.AppsLight; Color a = AccentColor(l);
        bool changed = l != Light || a != Accent || Bg.IsEmpty;
        Light = l; Accent = a;
        Bg = l ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
        Card = l ? Color.FromArgb(251, 251, 251) : Color.FromArgb(43, 43, 43);
        Border = l ? Color.FromArgb(229, 229, 229) : Color.FromArgb(29, 29, 29);
        Text = l ? Color.FromArgb(27, 27, 27) : Color.White;
        Sub = l ? Color.FromArgb(96, 96, 96) : Color.FromArgb(197, 197, 197);
        Track = l ? Color.FromArgb(196, 196, 196) : Color.FromArgb(92, 92, 92);
        OnAccent = l ? Color.White : Color.Black;
        return changed;
    }

    static Color AccentColor(bool light) {
        try {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent")) {
                var p = k == null ? null : k.GetValue("AccentPalette") as byte[];
                // paleta: claro3, claro2, claro1, base, escuro1...; o Windows usa claro2 no tema escuro e escuro1 no claro
                if (p != null && p.Length >= 32) { int i = light ? 4 : 1; return Color.FromArgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]); }
            }
        } catch { }
        return light ? Color.FromArgb(0, 95, 184) : Color.FromArgb(76, 194, 255);
    }

    public static Font F(float px, float s, bool bold = false) { return new Font(bold ? title : body, px * s, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
}

// ── desenhos vetoriais dos cartões ───────────────────────────────────────
static class Glyphs {
    public static void Battery(Graphics g, RectangleF r, int v, float s) {
        float w = r.Width * 0.78f, h = r.Height * 0.48f, x = r.X + (r.Width - w - 3 * s) / 2, y = r.Y + (r.Height - h) / 2;
        using (var path = Theme.Rounded(new RectangleF(x, y, w, h), 3 * s)) using (var p = new Pen(Pal.Sub, 1.5f * s)) g.DrawPath(p, path);
        using (var b = new SolidBrush(Pal.Sub)) g.FillRectangle(b, x + w + 1.2f * s, y + h * 0.3f, 2 * s, h * 0.4f);
        if (v > 0) {
            float iw = (w - 5 * s) * v / 100f;
            using (var path = Theme.Rounded(new RectangleF(x + 2.5f * s, y + 2.5f * s, Math.Max(iw, 2 * s), h - 5 * s), 1.5f * s))
            using (var b = new SolidBrush(Theme.Level(v, Pal.Light))) g.FillPath(b, path);
        }
    }

    public static void Monitor(Graphics g, RectangleF r, bool on, float s) {
        float w = r.Width, h = r.Height * 0.64f, x = r.X, y = r.Y + r.Height * 0.08f;
        Color c = on ? Pal.Accent : Pal.Sub;
        var scr = new RectangleF(x, y, w, h);
        using (var path = Theme.Rounded(scr, 3 * s)) {
            if (on) using (var b = new SolidBrush(Color.FromArgb(60, Pal.Accent))) g.FillPath(b, path);
            using (var p = new Pen(c, 1.5f * s)) g.DrawPath(p, path);
        }
        float cx = r.X + r.Width / 2;
        using (var p = new Pen(c, 1.5f * s)) {
            g.DrawLine(p, cx, y + h, cx, y + h + 4 * s);
            g.DrawLine(p, cx - 6 * s, y + h + 4.5f * s, cx + 6 * s, y + h + 4.5f * s);
        }
    }

    public static void Sun(Graphics g, RectangleF r, float s, Color c) {
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, rad = r.Width * 0.2f;
        using (var p = new Pen(c, 1.4f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
            g.DrawEllipse(p, cx - rad, cy - rad, rad * 2, rad * 2);
            for (int i = 0; i < 8; i++) {
                double a = i * Math.PI / 4;
                float r1 = rad + 2.5f * s, r2 = r.Width * 0.48f;
                g.DrawLine(p, cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1, cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
            }
        }
    }

    public static void Taskbar(Graphics g, RectangleF r, float s) {
        var box = new RectangleF(r.X + 1 * s, r.Y + r.Height * 0.18f, r.Width - 2 * s, r.Height * 0.64f);
        using (var path = Theme.Rounded(box, 3 * s)) using (var p = new Pen(Pal.Sub, 1.5f * s)) g.DrawPath(p, path);
        float by = box.Bottom - 6 * s;
        using (var p = new Pen(Pal.Sub, 1.2f * s)) g.DrawLine(p, box.X, by, box.Right, by);
        using (var b = new SolidBrush(Pal.Accent))
            for (int i = 0; i < 3; i++) g.FillEllipse(b, box.Right - (5 + i * 4.5f) * s, by + 1.8f * s, 2.6f * s, 2.6f * s);
    }

    public static void Speaker(Graphics g, RectangleF r, float s) {
        float cx = r.X + r.Width * 0.38f, cy = r.Y + r.Height / 2;
        using (var p = new Pen(Pal.Sub, 1.5f * s) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) {
            g.DrawPolygon(p, new[] {
                new PointF(cx - 8 * s, cy - 3.5f * s), new PointF(cx - 4 * s, cy - 3.5f * s), new PointF(cx + 1 * s, cy - 8 * s),
                new PointF(cx + 1 * s, cy + 8 * s), new PointF(cx - 4 * s, cy + 3.5f * s), new PointF(cx - 8 * s, cy + 3.5f * s) });
            g.DrawArc(p, cx - 1 * s, cy - 5 * s, 10 * s, 10 * s, -50, 100);
            g.DrawArc(p, cx - 1 * s, cy - 9 * s, 18 * s, 18 * s, -50, 100);
        }
    }

    public static void Power(Graphics g, RectangleF r, float s) {
        float rad = r.Width * 0.34f, cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2 + 1 * s;
        using (var p = new Pen(Pal.Sub, 1.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
            g.DrawArc(p, cx - rad, cy - rad, rad * 2, rad * 2, -60, 300);
            g.DrawLine(p, cx, cy - rad - 2 * s, cx, cy - 1 * s);
        }
    }
}

// ── controles ────────────────────────────────────────────────────────────
class Toggle : Control {
    bool on, hover; float pos; readonly float s;
    readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };
    public event Action<bool> Toggled;

    public Toggle(float s) {
        this.s = s;
        Size = new Size((int)Math.Round(40 * s), (int)Math.Round(20 * s));
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        anim.Tick += (o, e) => {
            float t = on ? 1 : 0; pos += (t - pos) * 0.35f;
            if (Math.Abs(t - pos) < 0.02f) { pos = t; anim.Stop(); }
            Invalidate();
        };
    }

    public bool Checked { get { return on; } set { on = value; pos = on ? 1 : 0; Invalidate(); } }

    protected override void OnClick(EventArgs e) {
        base.OnClick(e);
        if (!Enabled) return;
        on = !on; anim.Start();
        if (Toggled != null) Toggled(on);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
    protected override void Dispose(bool d) { if (d) anim.Dispose(); base.Dispose(d); }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Pal.Card);
        var rc = new RectangleF(1, 1, Width - 2.5f, Height - 2.5f);
        Color acc = Enabled ? Pal.Accent : Pal.Track;
        int a = (int)(pos * 255);
        using (var path = Theme.Rounded(rc, rc.Height / 2)) {
            if (a > 0) using (var b = new SolidBrush(Color.FromArgb(a, acc))) g.FillPath(b, path);
            if (a < 255) using (var p = new Pen(Color.FromArgb(255 - a, Enabled ? Pal.Sub : Pal.Track), 1f * s)) g.DrawPath(p, path);
        }
        float d = (pos > 0.5f ? 12 : 10) * s + (hover && Enabled ? 2 * s : 0);
        float cx = rc.X + rc.Height / 2 + (rc.Width - rc.Height) * pos, cy = rc.Y + rc.Height / 2;
        Color knob = pos > 0.5f ? (Enabled ? Pal.OnAccent : Pal.Card) : (Enabled ? Pal.Sub : Pal.Track);
        using (var b = new SolidBrush(knob)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
    }
}

class Slider : Control {
    int val; bool hover; readonly float s;
    public bool Dragging;
    public event Action<int> Changed;

    public Slider(float s) {
        this.s = s; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    public int Value { get { return val; } set { val = Math.Max(0, Math.Min(100, value)); Invalidate(); } }
    float R { get { return 10 * s; } }

    void SetFromX(int x) {
        float w = Width - 2 * R;
        int v = (int)Math.Round((x - R) / w * 100);
        v = Math.Max(0, Math.Min(100, v));
        if (v == val) return;
        val = v; Invalidate();
        if (Changed != null) Changed(v);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; Dragging = true; Capture = true; SetFromX(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Dragging) SetFromX(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Dragging = false; Capture = false; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Pal.Card);
        float cy = Height / 2f, x0 = R, x1 = Width - R, tx = x0 + (x1 - x0) * val / 100f, th = 4 * s;
        using (var path = Theme.Rounded(new RectangleF(x0, cy - th / 2, x1 - x0, th), th / 2)) using (var b = new SolidBrush(Pal.Track)) g.FillPath(b, path);
        if (tx > x0) using (var path = Theme.Rounded(new RectangleF(x0, cy - th / 2, tx - x0, th), th / 2)) using (var b = new SolidBrush(Pal.Accent)) g.FillPath(b, path);
        float outer = R - 0.5f * s;
        using (var b = new SolidBrush(Pal.Light ? Color.White : Color.FromArgb(69, 69, 69))) g.FillEllipse(b, tx - outer, cy - outer, outer * 2, outer * 2);
        using (var p = new Pen(Pal.Light ? Color.FromArgb(214, 214, 214) : Color.FromArgb(56, 56, 56))) g.DrawEllipse(p, tx - outer, cy - outer, outer * 2, outer * 2);
        float inner = (Dragging ? 5 : hover ? 7 : 6) * s;
        using (var b = new SolidBrush(Pal.Accent)) g.FillEllipse(b, tx - inner, cy - inner, inner * 2, inner * 2);
    }
}

// Cartão: ícone, título, descrição, valor à direita, barra de nível, interruptor e controle de brilho opcionais.
class Row : Control {
    public string Title = "", Sub = "", Value;
    public Color? ValueColor;
    public int Bar = -1; public Color BarColor;
    public Action<Graphics, RectangleF> Glyph;
    public Action<int> SlideChanged;
    public string Choice; public Action OnChoice;
    public Toggle Switch; public Slider Slide;
    readonly float s; readonly int top;

    public Row(float s, int topDip) {
        this.s = s; top = (int)(topDip * s); Height = top;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    public Toggle AddSwitch(bool on) {
        Switch = new Toggle(s) { Checked = on };
        Controls.Add(Switch); Place();
        return Switch;
    }

    // v < 0: sem controle de brilho
    public void SetSlider(int v) {
        if (v < 0) {
            if (Slide != null) { Slide.Dispose(); Slide = null; Height = top; Invalidate(); }
            return;
        }
        if (Slide == null) {
            Slide = new Slider(s);
            Slide.Changed += x => { Invalidate(); if (SlideChanged != null) SlideChanged(x); };
            Controls.Add(Slide);
            Height = top + (int)(40 * s);
        }
        if (!Slide.Dragging) Slide.Value = v;
        Place(); Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Place(); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = OnChoice != null && e.Y < top ? Cursors.Hand : Cursors.Default; }
    protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (OnChoice != null && e.Y < top) OnChoice(); }

    void Place() {
        if (Switch != null) Switch.Location = new Point(Width - (int)(16 * s) - Switch.Width, (top - Switch.Height) / 2);
        if (Slide != null) {
            int x = (int)(54 * s);
            Slide.SetBounds(x, top - (int)(8 * s), Math.Max(10, Width - x - (int)(64 * s)), (int)(32 * s));
        }
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Pal.Bg);
        using (var path = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6 * s)) {
            using (var b = new SolidBrush(Pal.Card)) g.FillPath(b, path);
            using (var p = new Pen(Pal.Border)) g.DrawPath(p, path);
        }
        float gs = 26 * s, x = 60 * s, right = Width - 16 * s;
        float barSpace = Bar >= 0 ? 12 * s : 0;
        if (Glyph != null) Glyph(g, new RectangleF(18 * s, (top - barSpace - gs) / 2, gs, gs));
        if (Switch != null) right -= Switch.Width + 14 * s;
        if (Choice != null)
            using (var f = Pal.F(13, s))
            using (var sf = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {
                float cw = Math.Min(g.MeasureString(Choice, f).Width + 2 * s, (Width - x) * 0.6f);
                float cy = top / 2f;
                // seta pra baixo
                using (var p = new Pen(Pal.Sub, 1.3f * s)) g.DrawLines(p, new[] { new PointF(right - 9 * s, cy - 2 * s), new PointF(right - 5 * s, cy + 2 * s), new PointF(right - 1 * s, cy - 2 * s) });
                right -= 16 * s;
                using (var b = new SolidBrush(Pal.Sub)) g.DrawString(Choice, f, b, new RectangleF(right - cw, cy - 9 * s, cw, 20 * s), sf);
                right -= cw + 8 * s;
            }

        if (Value != null)
            using (var f = Pal.F(20, s, true)) {
                var sz = g.MeasureString(Value, f);
                using (var b = new SolidBrush(ValueColor ?? Pal.Text)) g.DrawString(Value, f, b, right - sz.Width + 3 * s, (top - barSpace - sz.Height) / 2);
                right -= sz.Width + 8 * s;
            }

        using (var ft = Pal.F(14, s)) using (var fs = Pal.F(12, s))
        using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {
            float th = 20 * s, sh = Sub.Length > 0 ? 17 * s : 0;
            float y = (top - barSpace - th - sh) / 2;
            using (var b = new SolidBrush(Pal.Text)) g.DrawString(Title, ft, b, new RectangleF(x, y, Math.Max(1, right - x), th), sf);
            if (sh > 0) using (var b = new SolidBrush(Pal.Sub)) g.DrawString(Sub, fs, b, new RectangleF(x, y + th, Math.Max(1, right - x), sh + 2 * s), sf);
        }

        if (Bar >= 0) {
            float by = top - 18 * s, bw = Width - 16 * s - x, bh = 4 * s;
            using (var path = Theme.Rounded(new RectangleF(x, by, bw, bh), bh / 2)) using (var b = new SolidBrush(Pal.Track)) g.FillPath(b, path);
            if (Bar > 0) using (var path = Theme.Rounded(new RectangleF(x, by, Math.Max(bw * Bar / 100f, bh), bh), bh / 2)) using (var b = new SolidBrush(BarColor)) g.FillPath(b, path);
        }

        if (Slide != null) {
            float cy = Slide.Top + Slide.Height / 2f;
            Glyphs.Sun(g, new RectangleF(24 * s, cy - 9 * s, 18 * s, 18 * s), s, Pal.Sub);
            string pct = Slide.Value + "%";
            using (var f = Pal.F(13, s)) {
                var sz = g.MeasureString(pct, f);
                using (var b = new SolidBrush(Pal.Text)) g.DrawString(pct, f, b, Width - 16 * s - sz.Width + 2 * s, cy - sz.Height / 2);
            }
            // linha separando o brilho do resto do cartão
            using (var p = new Pen(Color.FromArgb(Pal.Light ? 12 : 22, Pal.Light ? Color.Black : Color.White))) g.DrawLine(p, 16 * s, top - 12 * s, Width - 16 * s, top - 12 * s);
        }
    }
}

class Section : Control {
    readonly string title, action; readonly Action onAction; readonly float s; RectangleF act;

    public Section(float s, string title, string action = null, Action onAction = null) {
        this.s = s; this.title = title; this.action = action; this.onAction = onAction;
        Height = (int)(34 * s);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.Clear(Pal.Bg);
        using (var f = Pal.F(14, s, true)) using (var b = new SolidBrush(Pal.Text)) g.DrawString(title, f, b, 1 * s, Height - 24 * s);
        if (action == null) return;
        using (var f = Pal.F(13, s)) {
            var sz = g.MeasureString(action, f);
            act = new RectangleF(Width - sz.Width, Height - 24 * s, sz.Width, sz.Height);
            using (var b = new SolidBrush(Pal.Accent)) g.DrawString(action, f, b, act.X, act.Y);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = action != null && act.Contains(e.Location) ? Cursors.Hand : Cursors.Default; }
    protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (action != null && act.Contains(e.Location) && onAction != null) onAction(); }
}

class Header : Control {
    readonly float s;
    public Header(float s) {
        this.s = s; Height = (int)(48 * s);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Pal.Bg);
        using (var f = Pal.F(28, s, true)) using (var b = new SolidBrush(Pal.Text)) g.DrawString("Central", f, b, -1 * s, 4 * s);
    }
}

class Note : Control {
    readonly float s; readonly string text;
    public Note(float s, string text) {
        this.s = s; this.text = text; Height = (int)(44 * s);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.Clear(Pal.Bg);
        using (var f = Pal.F(12, s)) using (var b = new SolidBrush(Pal.Sub)) g.DrawString(text, f, b, new RectangleF(1 * s, 8 * s, Width - 2 * s, Height - 8 * s));
    }
}

// ── janela principal ─────────────────────────────────────────────────────
class MainForm : Form {
    readonly App app; readonly float s; readonly Panel scroll = new Panel();
    readonly List<KeyValuePair<Control, int>> items = new List<KeyValuePair<Control, int>>();
    int contentHeight;

    public MainForm(App app) {
        this.app = app;
        AutoScaleMode = AutoScaleMode.None;
        s = DeviceDpi / 96f;
        Text = "Central"; Icon = app.WindowIcon;
        StartPosition = FormStartPosition.CenterScreen; MaximizeBox = false;
        MinimumSize = new Size((int)(420 * s), (int)(300 * s));
        ClientSize = new Size((int)(500 * s), (int)(600 * s));
        scroll.Dock = DockStyle.Fill; scroll.AutoScroll = true;
        scroll.Resize += (o, e) => Relayout();
        Controls.Add(scroll);
        Restyle(); Rebuild();
        // altura pra caber tudo, contando os controles de brilho que chegam depois
        int extra = (int)(40 * s) * app.BrilhoCache.Count;
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(ClientSize.Width, Math.Min(contentHeight + extra, (int)(wa.Height * 0.85)));
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int sz);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    void DarkTitle() {
        int d = Pal.Light ? 0 : 1; DwmSetWindowAttribute(Handle, 20, ref d, 4);
        SetWindowTheme(scroll.Handle, Pal.Light ? "Explorer" : "DarkMode_Explorer", null); // barra de rolagem no tema
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); DarkTitle(); }

    public void Restyle() {
        BackColor = Pal.Bg; scroll.BackColor = Pal.Bg;
        if (IsHandleCreated) DarkTitle();
        Invalidate(true);
    }

    // fechar só esconde: a Central continua na bandeja
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }

    void Add(Control c, int gapDip) { items.Add(new KeyValuePair<Control, int>(c, (int)(gapDip * s))); scroll.Controls.Add(c); }

    public void Relayout() {
        int pad = (int)(24 * s), y = (int)(12 * s), w = scroll.ClientSize.Width - 2 * pad;
        var off = scroll.AutoScrollPosition;
        foreach (var kv in items) {
            y += kv.Value;
            kv.Key.SetBounds(pad + off.X, y + off.Y, w, kv.Key.Height);
            y += kv.Key.Height;
        }
        contentHeight = y + pad;
        if (scroll.AutoScrollMinSize.Height != contentHeight) scroll.AutoScrollMinSize = new Size(0, contentHeight);
    }

    public void Rebuild() {
        var pos = scroll.AutoScrollPosition;
        scroll.SuspendLayout();
        foreach (var kv in items) kv.Key.Dispose();
        items.Clear();

        Add(new Header(s), 0);

        Add(new Section(s, "Modo"), 8);
        Add(new ModeButtons(s, app), 4);

        // bateria
        Add(new Section(s, "Bateria", "Atualizar", app.RefreshAll), 20);
        if (app.Devices.Count == 0)
            Add(new Row(s, 64) { Title = "Nenhum mouse encontrado", Sub = "Conecte o receptor e abra o app de novo", Glyph = (g, rc) => Glyphs.Battery(g, rc, -1, s) }, 4);
        foreach (var d in app.Devices) {
            var dev = d;
            var r = new Row(s, 76) { Tag = dev, Glyph = (g, rc) => Glyphs.Battery(g, rc, dev.Value, s) };
            FillBattery(r, dev);
            Add(r, 4);
        }

        // telas
        Add(new Section(s, "Telas", "Configurações de vídeo", () => { try { System.Diagnostics.Process.Start("ms-settings:display"); } catch { } }), 20);
        foreach (var r in TelasUi.Rows(s, app, this, Rebuild, Relayout)) Add(r, 4);

        // TV e som
        Add(new Section(s, "TV e som"), 20);
        List<Tela> lista; try { lista = Tela.Listar(); } catch { lista = new List<Tela>(); }
        var tv = Modos.Tv(lista);
        var rTv = new Row(s, 56) { Title = "Tela da TV", Choice = tv != null ? tv.Name : "Nenhuma", Glyph = (g, rc) => Glyphs.Monitor(g, rc, false, s) };
        rTv.OnChoice = () => Escolher(rTv, lista.Select(t => t.Name).Select(n => Opcao(n, n == (tv != null ? tv.Name : null), () => { Cfg.SetStr("tv.tela", n); Rebuild(); })));
        Add(rTv, 4);
        Add(SomRow("Som da TV", "tv.som", "Automático"), 4);
        Add(SomRow("Som na mesa", "mesa.som", "Último usado"), 4);
        var rAuto = new Row(s, 60) { Title = "Trocar o som junto com a TV", Sub = "Também quando liga ou desliga a TV pelo botão dela", Glyph = (g, rc) => Glyphs.Speaker(g, rc, s) };
        rAuto.AddSwitch(Cfg.Get("som.auto", true)).Toggled += on => Cfg.Set("som.auto", on);
        Add(rAuto, 4);

        // ícones
        Add(new Section(s, "Ícones na bandeja"), 20);
        foreach (var d in app.Devices) {
            var dev = d;
            var r = new Row(s, 60) { Title = dev.Label, Glyph = (g, rc) => Glyphs.Taskbar(g, rc, s) };
            r.AddSwitch(Cfg.Get(dev.Key, true)).Toggled += on => { Cfg.Set(dev.Key, on); app.ApplyTray(); };
            Add(r, 4);
        }
        var rt = new Row(s, 60) { Title = "Telas", Glyph = (g, rc) => Glyphs.Taskbar(g, rc, s) };
        rt.AddSwitch(Cfg.Get("tray.telas", true)).Toggled += on => { Cfg.Set("tray.telas", on); app.ApplyTray(); };
        Add(rt, 4);

        // geral
        Add(new Section(s, "Geral"), 20);
        var ra = new Row(s, 60) { Title = "Iniciar com o Windows", Sub = "Abre minimizado na bandeja", Glyph = (g, rc) => Glyphs.Power(g, rc, s) };
        ra.AddSwitch(Cfg.Autostart).Toggled += on => {
            try { Cfg.Autostart = on; } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Central", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        Add(ra, 4);
        Add(new Note(s, "Fechar a janela não encerra o app. Pra sair, use o menu do ícone na bandeja."), 4);

        scroll.ResumeLayout();
        Relayout();
        scroll.AutoScrollPosition = new Point(-pos.X, -pos.Y);
    }

    Row SomRow(string title, string key, string auto) {
        string id = Cfg.GetStr(key);
        string nome = id == null ? auto : (Audio.Nome(id) ?? "Saída removida");
        var r = new Row(s, 56) { Title = title, Choice = nome, Glyph = (g, rc) => Glyphs.Speaker(g, rc, s) };
        r.OnChoice = () => {
            var ops = new List<KeyValuePair<string, Action>> { Opcao(auto, id == null, () => { Cfg.SetStr(key, null); Rebuild(); }) };
            foreach (var a in Audio.Ativos()) { var dev = a; ops.Add(Opcao(dev.Name, dev.Id == id, () => { Cfg.SetStr(key, dev.Id); Rebuild(); })); }
            Escolher(r, ops);
        };
        return r;
    }

    static KeyValuePair<string, Action> Opcao(string text, bool marcado, Action a) {
        return new KeyValuePair<string, Action>((marcado ? "\u2713 " : "     ") + text, a);
    }

    void Escolher(Row r, IEnumerable<KeyValuePair<string, Action>> ops) {
        var m = new ContextMenuStrip { ShowImageMargin = false };
        foreach (var o in ops) { var act = o.Value; m.Items.Add(o.Key, null, (x, y) => BeginInvoke(act)); }
        m.Show(r, new Point(r.Width - (int)(16 * s), r.Height - (int)(6 * s)), ToolStripDropDownDirection.BelowLeft);
    }

    static void FillBattery(Row r, BatteryDevice d) {
        int v = d.Value;
        r.Title = d.Label;
        r.Value = v < 0 ? "--" : d.Coarse ? Theme.Word(v) : v + "%";
        r.ValueColor = v < 0 ? Pal.Sub : v <= 20 ? Theme.Level(v, Pal.Light) : Pal.Text;
        r.Bar = d.Coarse || v < 0 ? -1 : v;
        r.BarColor = Theme.Level(v, Pal.Light);
        string st = v < 0 ? "Sem resposta" : v <= 20 ? "Bateria baixa" : "";
        if (d.Reading && v < 0) st = "Lendo...";
        else if (v >= 0 && d.Updated.HasValue) st += (st.Length > 0 ? "  ·  " : "") + "Atualizado às " + d.Updated.Value.ToString("HH:mm");
        r.Sub = st;
        r.Invalidate();
    }

    public void UpdateBattery() {
        foreach (var kv in items) {
            var r = kv.Key as Row;
            if (r != null && r.Tag is BatteryDevice) FillBattery(r, (BatteryDevice)r.Tag);
        }
    }
}

// ── telas e brilho ───────────────────────────────────────────────────────
// Cartões de tela (liga/desliga + brilho), usados na janela e no painel rápido.
static class TelasUi {
    public static List<Row> Rows(float s, App app, Control owner, Action rebuild, Action relayout) {
        var rows = new List<Row>();
        List<Tela> telas;
        try { telas = Tela.Listar(); }
        catch (Exception ex) { rows.Add(new Row(s, 60) { Title = "Erro ao ler as telas", Sub = ex.Message }); return rows; }
        int ligadas = telas.Count(t => t.Active);
        foreach (var t in telas) {
            var tela = t;
            var info = new List<string>();
            if (t.Conn != null) info.Add(t.Conn);
            if (t.Active) { if (t.W > 0) info.Add(t.W + " × " + t.H); if (t.Primary) info.Add("principal"); }
            else info.Add("desligada");
            var r = new Row(s, 64) { Tag = t, Title = t.Name, Sub = string.Join("  ·  ", info), Glyph = (g, rc) => Glyphs.Monitor(g, rc, tela.Active, s) };
            var sw = r.AddSwitch(t.Active);
            if (t.Active && ligadas == 1) sw.Enabled = false;
            sw.Toggled += on => owner.BeginInvoke((Action)(() => {
                string err = TelaOps.SetUser(tela, on);
                if (err != null) app.Aviso(err);
                rebuild();
            }));
            if (t.Active && t.Gdi != null) {
                string gdi = t.Gdi;
                int v;
                if (app.BrilhoCache.TryGetValue(gdi, out v)) r.SetSlider(v);
                r.SlideChanged = x => { app.BrilhoCache[gdi] = x; BrilhoFila.Set(gdi, x); };
                LerBrilho(owner, app, r, gdi, relayout);
            }
            rows.Add(r);
        }
        return rows;
    }

    static void LerBrilho(Control owner, App app, Row r, string gdi, Action relayout) {
        ThreadPool.QueueUserWorkItem(_ => {
            int v = Brilho.Ler(gdi);
            try {
                owner.BeginInvoke((Action)(() => {
                    if (v >= 0) app.BrilhoCache[gdi] = v;
                    if (r.IsDisposed || (v < 0 && r.Slide != null)) return; // falha passageira: mantém o controle
                    r.SetSlider(v);
                    relayout();
                }));
            } catch { }
        });
    }
}

// Rodapé com dois links (esquerda e direita)
class Links : Control {
    readonly float s; readonly string left, right; readonly Action onLeft, onRight; RectangleF rl, rr;
    public Links(float s, string left, Action onLeft, string right, Action onRight) {
        this.s = s; this.left = left; this.right = right; this.onLeft = onLeft; this.onRight = onRight;
        Height = (int)(40 * s);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.Clear(Pal.Bg);
        using (var f = Pal.F(13, s)) using (var b = new SolidBrush(Pal.Accent)) {
            var a = g.MeasureString(left, f); var c = g.MeasureString(right, f);
            float y = (Height - a.Height) / 2;
            rl = new RectangleF(0, y, a.Width, a.Height); rr = new RectangleF(Width - c.Width, y, c.Width, c.Height);
            g.DrawString(left, f, b, rl.X, y); g.DrawString(right, f, b, rr.X, y);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = rl.Contains(e.Location) || rr.Contains(e.Location) ? Cursors.Hand : Cursors.Default; }
    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        if (rl.Contains(e.Location)) onLeft(); else if (rr.Contains(e.Location)) onRight();
    }
}

// Painel rápido das telas: abre com o clique esquerdo no ícone, perto do relógio.
class TelasFlyout : Form {
    readonly App app; readonly float s;
    readonly List<Control> items = new List<Control>();
    public DateTime HiddenAt;

    public TelasFlyout(App app) {
        this.app = app;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; DoubleBuffered = true; KeyPreview = true;
        s = DeviceDpi / 96f;
        Width = (int)(380 * s);
        KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
    }

    protected override CreateParams CreateParams {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; cp.ClassStyle |= 0x20000; return cp; }
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int round = 2; Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Hide(); HiddenAt = DateTime.UtcNow; }

    Rectangle anchor;

    public void ShowNearTray(Rectangle icon) {
        anchor = icon;
        Rebuild();
        Show(); Activate(); Native.SetForegroundWindow(Handle);
    }

    public void Rebuild() {
        BackColor = Pal.Bg;
        SuspendLayout();
        foreach (var c in items) c.Dispose();
        items.Clear();
        Add(new Section(s, "Modo"));
        Add(new ModeButtons(s, app));
        Add(new Section(s, "Telas"));
        foreach (var r in TelasUi.Rows(s, app, this, Rebuild, Relayout)) Add(r);
        Add(new Links(s, "Configurações de vídeo", () => { Hide(); try { System.Diagnostics.Process.Start("ms-settings:display"); } catch { } },
                         "Abrir Central", () => { Hide(); app.ShowMain(); }));
        ResumeLayout();
        Relayout();
        Invalidate(true);
    }

    void Add(Control c) { items.Add(c); Controls.Add(c); }

    public void Relayout() {
        int pad = (int)(16 * s), y = (int)(4 * s), w = Width - 2 * pad;
        foreach (var c in items) {
            if (c is Row || c is ModeButtons) y += (int)(4 * s);
            c.SetBounds(pad, y, w, c.Height);
            y += c.Height;
        }
        Height = y + (int)(4 * s);
        // junto do ícone (na barra ou dentro da setinha ^ dos ícones escondidos)
        Location = TrayPos.Place(Size, anchor, (int)(12 * s));
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        using (var p = new Pen(Pal.Light ? Color.FromArgb(220, 220, 220) : Color.FromArgb(58, 58, 58))) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

static class TelaOps {
    // liga/desliga pedido pelo usuário: se for a TV, troca o som junto
    public static string SetUser(Tela t, bool on) {
        bool tv = Modos.EhTv(t) && Cfg.Get("som.auto", true);
        if (tv && on && !t.Active) Modos.GuardarSomMesa(t.Name);
        bool mudou = t.Active != on;
        string err = Set(t, on);
        if (err == null && tv && mudou) Modos.DepoisDeTrocar(t.Name, on);
        return err;
    }

    public static string Set(Tela t, bool on) {
        if (t.Active == on) return null;
        int r;
        try { r = on ? Ccd.Enable(t.Adapter, t.Target) : Ccd.Disable(t.Adapter, t.Target); }
        catch (Exception e) { return e.Message; }
        if (r == -1) return "Sem saída de vídeo livre pra ligar " + t.Name + ".";
        if (r == -2) return "Pelo menos uma tela precisa ficar ligada.";
        if (r != 0) return "O Windows não aceitou a mudança (código " + r + ").";
        return null;
    }
}

// Grava o brilho numa thread só, sempre com o último valor pedido: arrastar o controle não enfileira dezenas de comandos DDC.
static class BrilhoFila {
    static readonly Dictionary<string, int> pend = new Dictionary<string, int>();
    static bool running;

    public static void Set(string gdi, int v) {
        lock (pend) { pend[gdi] = v; if (running) return; running = true; }
        ThreadPool.QueueUserWorkItem(_ => {
            while (true) {
                string g; int val;
                lock (pend) {
                    if (pend.Count == 0) { running = false; return; }
                    var kv = pend.First(); pend.Remove(kv.Key); g = kv.Key; val = kv.Value;
                }
                try { Brilho.Gravar(g, val); } catch (Exception e) { Log.Write("brilho " + g + ": " + e.Message); }
            }
        });
    }
}

// ── bateria ──────────────────────────────────────────────────────────────
class BatteryDevice {
    public readonly string Label, Key; public readonly bool Coarse; readonly Func<int> read;
    public int Value = -1; public DateTime? Updated; public volatile bool Reading;
    public event Action Changed;
    public event Action<string, string> Warn;
    int warnedAt = 101;

    public BatteryDevice(string key, string label, bool coarse, Func<int> read) { Key = key; Label = label; Coarse = coarse; this.read = read; }

    public void Refresh(Control ui) {
        if (Reading) return;
        Reading = true; Fire();
        ThreadPool.QueueUserWorkItem(_ => {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int v = -1; string err = "";
            try { v = read(); } catch (Exception e) { err = " erro: " + e.Message; }
            Log.Write(Label + " = " + v + " (" + sw.ElapsedMilliseconds + " ms)" + err);
            try { ui.BeginInvoke((Action)(() => Apply(v))); }
            catch (Exception e) { Reading = false; Log.Write("BeginInvoke: " + e.Message); }
        });
    }

    void Apply(int v) {
        Reading = false;
        if (v >= 0) Updated = DateTime.Now;
        Value = v;
        if (v >= 0) {
            if (v > 25) warnedAt = 101;
            int th = v <= 10 ? 10 : v <= 20 ? 20 : 101;
            if (th < warnedAt) {
                warnedAt = th;
                if (Warn != null) Warn(Label + ": bateria " + (v <= 10 ? "muito baixa" : "baixa"),
                    Coarse ? "Bateria baixa." : v + "% restantes.");
            }
        }
        Fire();
    }

    void Fire() { if (Changed != null) Changed(); }

    public string TrayText {
        get { return Label + ": " + (Value < 0 ? (Reading && !Updated.HasValue ? "lendo..." : "sem resposta") : Coarse ? "bateria " + Theme.Word(Value).ToLowerInvariant() : Value + "%"); }
    }
}

class BatteryTray : IDisposable {
    public readonly NotifyIcon Tray = new NotifyIcon();
    readonly Flyout flyout; readonly BatteryDevice d;
    IntPtr lastIcon; int drawn = -2; bool drawnLight;

    public BatteryTray(BatteryDevice d, ContextMenuStrip menu, Control ui) {
        this.d = d;
        flyout = new Flyout(d.Label, d.Coarse);
        var unused = flyout.Handle; // Form escondido não cria handle sozinho; sem ele o BeginInvoke falha
        flyout.RefreshRequested += () => d.Refresh(ui);
        Tray.ContextMenuStrip = menu;
        Tray.MouseClick += (s, e) => {
            if (e.Button != MouseButtons.Left) return;
            if (flyout.Visible) { flyout.Hide(); return; }
            flyout.SetValue(d.Value, d.Updated); flyout.ShowNearTray(TrayPos.IconRect(Tray)); d.Refresh(ui);
        };
        d.Changed += Update;
        Update();
        Tray.Visible = true;
    }

    public void Update() {
        if (d.Value != drawn || Theme.TaskbarLight != drawnLight) Redraw();
        string t = d.TrayText;
        Tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        flyout.SetValue(d.Value, d.Updated);
    }

    public void Restyle() { drawn = -2; Update(); flyout.Invalidate(); }

    void Redraw() {
        drawn = d.Value; drawnLight = Theme.TaskbarLight;
        var old = lastIcon;
        lastIcon = BatteryGlyphs.RenderIcon(d.Value, drawnLight, d.Coarse);
        Tray.Icon = Icon.FromHandle(lastIcon);
        if (old != IntPtr.Zero) Native.DestroyIcon(old);
    }

    public void Dispose() {
        d.Changed -= Update;
        Tray.Visible = false; Tray.Dispose(); flyout.Dispose();
        if (lastIcon != IntPtr.Zero) Native.DestroyIcon(lastIcon);
    }
}

// Posição do ícone na bandeja, pra abrir os painéis junto dele
static class TrayPos {
    [StructLayout(LayoutKind.Sequential)] struct NII { public int cb; public IntPtr hwnd; public uint id; public Guid guid; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NII id, out RECT r);

    public static Rectangle IconRect(NotifyIcon ni) {
        try {
            var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var w = (NativeWindow)typeof(NotifyIcon).GetField("window", bf).GetValue(ni);
            int id = (int)typeof(NotifyIcon).GetField("id", bf).GetValue(ni);
            var nii = new NII { cb = Marshal.SizeOf(typeof(NII)), hwnd = w.Handle, id = (uint)id };
            RECT r;
            if (Shell_NotifyIconGetRect(ref nii, out r) == 0 && r.r > r.l) return Rectangle.FromLTRB(r.l, r.t, r.r, r.b);
        } catch { }
        var p = Cursor.Position; // o clique foi no ícone: o cursor serve de referência
        return new Rectangle(p.X, p.Y, 1, 1);
    }

    // Centralizado no ícone, acima dele (ou abaixo, se a barra estiver no topo), sem sair da área útil da tela
    public static Point Place(Size sz, Rectangle icon, int m) {
        var scr = Screen.FromRectangle(icon);
        var wa = scr.WorkingArea; var b = scr.Bounds;
        bool above = icon.Top + icon.Height / 2 > b.Top + b.Height / 2;
        int x = icon.Left + icon.Width / 2 - sz.Width / 2;
        int y = above ? icon.Top - sz.Height - m : icon.Bottom + m;
        x = Math.Max(wa.Left + m, Math.Min(x, wa.Right - sz.Width - m));
        y = Math.Max(wa.Top + m, Math.Min(y, wa.Bottom - sz.Height - m));
        return new Point(x, y);
    }
}

// ── ícones de bandeja das telas e da Central ─────────────────────────────
static class Icons {
    static Icon Pixel16(Action<Action<int, int, int, int, Color>> draw) {
        int k = Math.Max(1, SystemInformation.SmallIconSize.Width / 16);
        using (var bmp = new Bitmap(16 * k, 16 * k)) {
            using (var g = Graphics.FromImage(bmp)) {
                g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Half;
                draw((x, y, w, h, c) => { using (var b = new SolidBrush(c)) g.FillRectangle(b, x * k, y * k, w * k, h * k); });
            }
            IntPtr hi = bmp.GetHicon();
            var ico = (Icon)Icon.FromHandle(hi).Clone();
            Native.DestroyIcon(hi);
            return ico;
        }
    }

    static readonly string[] Digits = {
        "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
        "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111" };

    // monitor com o número de telas ligadas
    public static Icon Monitor(int n) {
        Color fg = Theme.TaskbarLight ? Color.FromArgb(32, 32, 32) : Color.White;
        return Pixel16(R => {
            R(0, 1, 16, 1, fg); R(0, 11, 16, 1, fg); R(0, 1, 1, 11, fg); R(15, 1, 1, 11, fg);
            R(7, 12, 2, 2, fg); R(4, 14, 8, 1, fg);
            string d = Digits[Math.Min(9, Math.Max(0, n))];
            for (int i = 0; i < 15; i++) if (d[i] == '1') R(6 + i % 3, 4 + i / 3, 1, 1, fg);
        });
    }

    // quatro blocos; um na cor de destaque
    public static Icon Tray() {
        Color fg = Theme.TaskbarLight ? Color.FromArgb(32, 32, 32) : Color.White;
        return Pixel16(R => { R(1, 1, 6, 6, fg); R(9, 1, 6, 6, Pal.Accent); R(1, 9, 6, 6, fg); R(9, 9, 6, 6, fg); });
    }

    public static Icon Window() {
        using (var bmp = new Bitmap(32, 32)) {
            using (var g = Graphics.FromImage(bmp)) {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color a = Color.FromArgb(0, 120, 212), b2 = Color.FromArgb(96, 205, 255);
                var cells = new[] { new RectangleF(2, 2, 13, 13), new RectangleF(17, 2, 13, 13), new RectangleF(2, 17, 13, 13), new RectangleF(17, 17, 13, 13) };
                for (int i = 0; i < 4; i++)
                    using (var p = Theme.Rounded(cells[i], 3.5f)) using (var br = new SolidBrush(i == 1 ? b2 : a)) g.FillPath(br, p);
            }
            IntPtr hi = bmp.GetHicon();
            var ico = (Icon)Icon.FromHandle(hi).Clone();
            Native.DestroyIcon(hi);
            return ico;
        }
    }
}

class TelasTray : IDisposable {
    public readonly NotifyIcon Tray = new NotifyIcon();
    readonly ContextMenuStrip menu = new ContextMenuStrip(); readonly App app;

    public TelasTray(App app) {
        this.app = app;
        menu.Opening += (s, e) => Build();
        Tray.ContextMenuStrip = menu;
        Tray.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) app.ToggleTelasFlyout(Tray); };
        Update();
        Tray.Visible = true;
    }

    void Build() {
        menu.Items.Clear();
        menu.Items.Add("Modo Mesa", null, (s, e) => app.RunMode(false));
        menu.Items.Add("Modo Filme", null, (s, e) => app.RunMode(true));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripLabel("Telas") { Font = new Font(menu.Font, FontStyle.Bold) });
        List<Tela> telas;
        try { telas = Tela.Listar(); } catch { telas = new List<Tela>(); }
        int ligadas = telas.Count(t => t.Active);
        foreach (var t in telas) {
            var tela = t;
            var item = new ToolStripMenuItem(t.Name + (t.Conn != null ? "   (" + t.Conn + ")" : "")) { Checked = t.Active };
            if (t.Active && ligadas == 1) item.Enabled = false;
            item.Click += (s, e) => {
                string err = TelaOps.SetUser(tela, !tela.Active);
                if (err != null) Tray.ShowBalloonTip(4000, "Central", err, ToolTipIcon.Warning);
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        app.AddCommon(menu.Items);
    }

    public void Update() {
        List<Tela> telas;
        try { telas = Tela.Listar(); } catch { return; }
        var old = Tray.Icon;
        Tray.Icon = Icons.Monitor(telas.Count(t => t.Active));
        if (old != null) old.Dispose();
        string tip = "Telas: " + string.Join(", ", telas.Where(t => t.Active).Select(t => t.Name));
        Tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
    }

    public void Dispose() {
        Tray.Visible = false;
        var i = Tray.Icon; Tray.Dispose(); if (i != null) i.Dispose();
        menu.Dispose();
    }
}

// ── app ──────────────────────────────────────────────────────────────────
class App : ApplicationContext {
    public readonly Control Ui = new Control();
    public readonly List<BatteryDevice> Devices = new List<BatteryDevice>();
    public readonly Dictionary<string, int> BrilhoCache = new Dictionary<string, int>();
    public readonly Icon WindowIcon = Icons.Window();
    readonly Dictionary<BatteryDevice, BatteryTray> trays = new Dictionary<BatteryDevice, BatteryTray>();
    readonly ContextMenuStrip batMenu = new ContextMenuStrip(), fbMenu = new ContextMenuStrip();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    TelasTray telas; NotifyIcon fallback; MainForm main; TelasFlyout painel;

    public void ToggleTelasFlyout(NotifyIcon icon) {
        if (painel == null || painel.IsDisposed) { painel = new TelasFlyout(this); var unused = painel.Handle; }
        if (painel.Visible) { painel.Hide(); return; }
        // o clique no ícone já fechou o painel (perdeu o foco): não reabrir na hora
        if ((DateTime.UtcNow - painel.HiddenAt).TotalMilliseconds < 300) return;
        painel.ShowNearTray(TrayPos.IconRect(icon));
    }

    public App(bool show) {
        var unused = Ui.Handle;
        AddCommon(batMenu.Items); AddCommon(fbMenu.Items);

        // aparelhos procurados só na abertura; parear um novo pede reiniciar o app
        var logi = Logi.FindAll();
        if (Mouse.FindPath() != null || logi.Count == 0)
            Devices.Add(new BatteryDevice("tray.redragon", "Mouse Redragon", false, Mouse.ReadBattery));
        foreach (var d in logi) {
            var dev = d;
            Devices.Add(new BatteryDevice("tray.logi." + dev.Slot + "." + dev.Name, dev.Name, true, () => Logi.ReadBattery(dev)));
        }
        foreach (var d in Devices) {
            var dev = d;
            dev.Changed += () => { if (main != null && !main.IsDisposed) main.UpdateBattery(); };
            dev.Warn += (t, m) => { BatteryTray bt; Balloon(trays.TryGetValue(dev, out bt) ? bt.Tray : null, t, m); };
        }

        ApplyTray();
        SystemEvents.UserPreferenceChanged += OnPref;
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        timer.Interval = 60000; timer.Tick += (s, e) => RefreshAll(); timer.Start();
        RefreshAll();
        if (show) ShowMain();
    }

    void Post(Action a) { try { Ui.BeginInvoke(a); } catch { } }

    void OnPref(object s, UserPreferenceChangedEventArgs e) {
        Post(() => {
            if (!Pal.Load()) { foreach (var t in trays.Values) t.Restyle(); return; }
            foreach (var t in trays.Values) t.Restyle();
            if (telas != null) telas.Update();
            if (fallback != null) { var old = fallback.Icon; fallback.Icon = Icons.Tray(); old.Dispose(); }
            if (main != null && !main.IsDisposed) { main.Restyle(); main.Rebuild(); }
            if (painel != null && !painel.IsDisposed && painel.Visible) painel.Rebuild();
        });
    }

    void OnDisplay(object s, EventArgs e) {
        Post(() => {
            if (telas != null) telas.Update();
            if (main != null && !main.IsDisposed && main.Visible) main.Rebuild();
            if (painel != null && !painel.IsDisposed && painel.Visible) painel.Rebuild();
        });
    }

    public void ApplyTray() {
        foreach (var d in Devices) {
            bool want = Cfg.Get(d.Key, true);
            BatteryTray t; bool has = trays.TryGetValue(d, out t);
            if (want && !has) trays[d] = new BatteryTray(d, batMenu, Ui);
            else if (!want && has) { t.Dispose(); trays.Remove(d); }
        }
        bool wantT = Cfg.Get("tray.telas", true);
        if (wantT && telas == null) telas = new TelasTray(this);
        else if (!wantT && telas != null) { telas.Dispose(); telas = null; }

        // sem nenhum ícone, mostra o da Central pra nunca ficar sem acesso
        bool none = trays.Count == 0 && telas == null;
        if (none && fallback == null) {
            fallback = new NotifyIcon { Icon = Icons.Tray(), Text = "Central", ContextMenuStrip = fbMenu };
            fallback.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };
            fallback.Visible = true;
        } else if (!none && fallback != null) {
            fallback.Visible = false; var i = fallback.Icon; fallback.Dispose(); i.Dispose(); fallback = null;
        }
    }

    public void AddCommon(ToolStripItemCollection items) {
        var open = new ToolStripMenuItem("Abrir Central", null, (s, e) => ShowMain());
        open.Font = new Font(open.Font, FontStyle.Bold);
        items.Add(open);
        items.Add("Atualizar bateria", null, (s, e) => RefreshAll());
        items.Add(new ToolStripSeparator());
        items.Add("Sair", null, (s, e) => Exit());
    }

    public void RefreshAll() { foreach (var d in Devices) d.Refresh(Ui); }

    public void ShowMain() {
        if (main == null || main.IsDisposed) main = new MainForm(this);
        else if (!main.Visible) main.Rebuild();
        if (main.WindowState == FormWindowState.Minimized) main.WindowState = FormWindowState.Normal;
        main.Show(); main.Activate();
        Native.SetForegroundWindow(main.Handle);
    }

    public int ModoOcupado = -1;

    public void RunMode(bool filme) {
        if (ModoOcupado >= 0) return;
        ModoOcupado = filme ? 1 : 0;
        Atualizar(false);
        new Thread(() => {
            string err;
            try { err = filme ? Modos.Filme() : Modos.Mesa(); } catch (Exception e) { err = e.Message; }
            Post(() => { ModoOcupado = -1; if (err != null) Aviso(err); Atualizar(true); });
        }) { IsBackground = true }.Start();
    }

    // redesenha (ou remonta) a janela e o painel
    void Atualizar(bool rebuild) {
        if (telas != null) telas.Update();
        if (main != null && !main.IsDisposed && main.Visible) { if (rebuild) main.Rebuild(); else main.Invalidate(true); }
        if (painel != null && !painel.IsDisposed && painel.Visible) { if (rebuild) painel.Rebuild(); else painel.Invalidate(true); }
    }

    public void Aviso(string msg) { Balloon(null, "Central", msg); }

    void Balloon(NotifyIcon pref, string title, string msg) {
        var n = pref ?? (telas != null ? telas.Tray : null) ?? fallback ?? trays.Values.Select(x => x.Tray).FirstOrDefault();
        if (n != null) n.ShowBalloonTip(8000, title, msg, ToolTipIcon.Warning);
    }

    void Exit() {
        timer.Stop();
        SystemEvents.UserPreferenceChanged -= OnPref;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        foreach (var t in trays.Values) t.Dispose();
        trays.Clear();
        if (telas != null) telas.Dispose();
        if (fallback != null) { fallback.Visible = false; fallback.Dispose(); }
        Application.Exit();
    }

    // abre o menu de contexto com o clique esquerdo (mesmo método que o WinForms usa no direito)
    public static void ShowMenu(NotifyIcon n) {
        var mi = typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        mi.Invoke(n, null);
    }
}

static class Program {
    [STAThread]
    static void Main(string[] args) {
        // Linha de comando: Central.exe --listar | --modo filme|mesa | --ligar "Nome" | --desligar "Nome" | --alternar "Nome"
        if (args.Length > 0 && args[0] != "--bandeja") { Environment.Exit(Cli(args)); return; }
        bool novo;
        using (new Mutex(true, "Central-unica", out novo)) {
            if (!novo) {
                // já está rodando: pede pra ele abrir a janela
                try { EventWaitHandle.OpenExisting("Central-abrir").Set(); } catch { }
                return;
            }
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Pal.Load();
            Cfg.FixAutostartPath();
            var abrir = new EventWaitHandle(false, EventResetMode.AutoReset, "Central-abrir");
            var app = new App(args.Length == 0);
            new Thread(() => { while (abrir.WaitOne()) try { app.Ui.BeginInvoke((Action)app.ShowMain); } catch { } }) { IsBackground = true }.Start();
            Application.Run(app);
        }
    }

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

    static int Cli(string[] args) {
        AttachConsole(-1);
        var telas = Tela.Listar();
        string cmd = args[0].ToLowerInvariant();
        if (cmd == "--listar") {
            Console.WriteLine();
            foreach (var t in telas) Console.WriteLine("{0} {1} ({2})", t.Active ? "[ligada]   " : "[desligada]", t.Name, t.Conn);
            return 0;
        }
        if (args.Length < 2) { Console.WriteLine("uso: Central.exe --listar | --modo filme|mesa | --ligar|--desligar|--alternar \"nome\""); return 2; }
        if (cmd == "--modo") {
            string m = args[1].ToLowerInvariant();
            if (m != "filme" && m != "mesa") { Console.WriteLine("modo: filme ou mesa"); return 2; }
            string e = m == "filme" ? Modos.Filme() : Modos.Mesa();
            Console.WriteLine("modo " + m + ": " + (e ?? "ok"));
            return e == null ? 0 : 1;
        }
        var alvo = telas.FirstOrDefault(t => t.Name.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0);
        if (alvo == null) { Console.WriteLine("Tela não encontrada: " + args[1]); return 3; }
        bool ligar = cmd == "--ligar" || (cmd == "--alternar" && !alvo.Active);
        string err = TelaOps.SetUser(alvo, ligar);
        Console.WriteLine("{0} {1}: {2}", ligar ? "ligar" : "desligar", alvo.Name, err ?? "ok");
        return err == null ? 0 : 1;
    }
}
