// Central: tema, painel de bateria da bandeja e ícones pixel (vindos do app de bateria).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class Theme {
    static int Reg(string name) {
        try {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return k == null ? 0 : Convert.ToInt32(k.GetValue(name, 0));
        } catch { return 0; }
    }
    public static bool TaskbarLight { get { return Reg("SystemUsesLightTheme") == 1; } }
    public static bool AppsLight { get { return Reg("AppsUseLightTheme") == 1; } }

    public static Color Level(int v, bool light) {
        if (v < 0) return light ? Color.FromArgb(140, 140, 140) : Color.FromArgb(150, 150, 150);
        if (v <= 20) return Color.FromArgb(232, 72, 85);
        if (v <= 50) return light ? Color.FromArgb(214, 148, 0) : Color.FromArgb(252, 196, 25);
        return light ? Color.FromArgb(16, 137, 62) : Color.FromArgb(108, 203, 95);
    }

    // Logitech sem medição precisa informa só degraus; mostrar palavra em vez de número
    public static string Word(int v) { return v < 0 ? "--" : v <= 20 ? "Baixa" : v <= 50 ? "Média" : "Boa"; }

    public static string FontName() {
        using (var f = new Font("Segoe UI Variable Display", 10f))
            return f.Name == "Segoe UI Variable Display" ? f.Name : "Segoe UI";
    }

    public static GraphicsPath Rounded(RectangleF r, float rad) {
        var p = new GraphicsPath(); float d = rad * 2;
        if (d > r.Height) d = r.Height; if (d > r.Width) d = r.Width;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
}

class Flyout : Form {
    int value = -1; DateTime? updated; readonly string font = Theme.FontName(), label; readonly bool coarse;
    public event Action RefreshRequested;

    public Flyout(string label, bool coarse) {
        this.label = label; this.coarse = coarse;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; DoubleBuffered = true;
        float s = DeviceDpi / 96f; ClientSize = new Size((int)(300 * s), (int)(150 * s));
        KeyPreview = true;
        KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
        Click += (o, e) => { if (RefreshRequested != null) RefreshRequested(); };
    }

    protected override CreateParams CreateParams {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; /* WS_EX_TOOLWINDOW */ cp.ClassStyle |= 0x20000; /* CS_DROPSHADOW */ return cp; }
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int round = 2; // DWMWCP_ROUND (Windows 11)
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Hide(); }

    public void SetValue(int v, DateTime? when) { value = v; updated = when; Invalidate(); }

    public void ShowNearTray() {
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        int m = (int)(12 * DeviceDpi / 96f);
        Location = new Point(wa.Right - Width - m, wa.Bottom - Height - m);
        Show(); Activate(); Native.SetForegroundWindow(Handle);
    }

    protected override void OnPaint(PaintEventArgs e) {
        bool light = Theme.AppsLight; float s = DeviceDpi / 96f;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color bg = light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(32, 32, 32);
        Color fg = light ? Color.FromArgb(26, 26, 26) : Color.White;
        Color sub = light ? Color.FromArgb(96, 96, 96) : Color.FromArgb(170, 170, 170);
        Color track = light ? Color.FromArgb(224, 224, 224) : Color.FromArgb(60, 60, 60);
        Color border = light ? Color.FromArgb(220, 220, 220) : Color.FromArgb(58, 58, 58);
        Color lvl = Theme.Level(value, light);
        g.Clear(bg);
        using (var p = new Pen(border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);

        float pad = 20 * s;
        using (var f = new Font(font, 10.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(sub)) g.DrawString(label.ToUpperInvariant(), f, b, pad, pad - 2 * s);

        string big = value < 0 ? "--" : coarse ? Theme.Word(value) : value.ToString();
        float bigY = pad + 12 * s;
        SizeF bigSz;
        using (var f = new Font(font, 44 * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(fg)) { bigSz = g.MeasureString(big, f); g.DrawString(big, f, b, pad - 6 * s, bigY); }
        if (!coarse)
        using (var f = new Font(font, 20 * s, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(sub)) g.DrawString("%", f, b, pad - 6 * s + bigSz.Width - 10 * s, bigY + 24 * s);

        // ícone de bateria à direita
        float bw = 58 * s, bh = 28 * s, bx = Width - pad - bw - 5 * s, by = bigY + 18 * s;
        using (var path = Theme.Rounded(new RectangleF(bx, by, bw, bh), 6 * s))
        using (var p = new Pen(sub, 2 * s)) g.DrawPath(p, path);
        using (var path = Theme.Rounded(new RectangleF(bx + bw + 1.5f * s, by + bh * 0.3f, 4 * s, bh * 0.4f), 1.5f * s))
        using (var b = new SolidBrush(sub)) g.FillPath(b, path);
        if (value > 0) {
            float inner = (bw - 8 * s) * value / 100f;
            using (var path = Theme.Rounded(new RectangleF(bx + 4 * s, by + 4 * s, Math.Max(inner, 3 * s), bh - 8 * s), 3 * s))
            using (var b = new SolidBrush(lvl)) g.FillPath(b, path);
        }

        // barra de nível + status
        float barY = Height - pad - 26 * s, barW = Width - 2 * pad, barH = 6 * s;
        using (var path = Theme.Rounded(new RectangleF(pad, barY, barW, barH), barH / 2))
        using (var b = new SolidBrush(track)) g.FillPath(b, path);
        if (value > 0)
            using (var path = Theme.Rounded(new RectangleF(pad, barY, Math.Max(barW * value / 100f, barH), barH), barH / 2))
            using (var b = new SolidBrush(lvl)) g.FillPath(b, path);

        string status = value < 0 ? "Sem resposta — está desligado?"
            : value <= 10 ? "Bateria muito baixa — carregue logo"
            : value <= 20 ? "Bateria baixa"
            : value <= 50 ? "Bateria média" : "Bateria boa";
        string when = updated.HasValue ? "atualizado " + updated.Value.ToString("HH:mm") : "";
        using (var f = new Font(font, 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel)) {
            using (var b = new SolidBrush(value < 0 ? sub : lvl)) g.DrawString(status, f, b, pad - 2 * s, barY + 12 * s);
            var wsz = g.MeasureString(when, f);
            using (var b = new SolidBrush(sub)) g.DrawString(when, f, b, Width - pad - wsz.Width + 2 * s, barY + 12 * s);
        }
    }
}

static class BatteryGlyphs {
    // Fonte pixel feita à mão: nítida no ícone de 16x16 (escala 100%).
    static readonly System.Collections.Generic.Dictionary<char, string[]> Glyphs = new System.Collections.Generic.Dictionary<char, string[]> {
        { '0', new[] { ".####.", "##..##", "##..##", "##..##", "##..##", "##..##", "##..##", "##..##", "##..##", ".####." } },
        { '1', new[] { "..##..", ".###..", "####..", "..##..", "..##..", "..##..", "..##..", "..##..", "..##..", "######" } },
        { '2', new[] { ".####.", "##..##", "....##", "....##", "...##.", "..##..", ".##...", "##....", "##....", "######" } },
        { '3', new[] { ".####.", "##..##", "....##", "....##", "..###.", "....##", "....##", "....##", "##..##", ".####." } },
        { '4', new[] { "...##.", "..###.", ".####.", "##.##.", "##.##.", "######", "...##.", "...##.", "...##.", "...##." } },
        { '5', new[] { "######", "##....", "##....", "#####.", "....##", "....##", "....##", "....##", "##..##", ".####." } },
        { '6', new[] { ".####.", "##..##", "##....", "##....", "#####.", "##..##", "##..##", "##..##", "##..##", ".####." } },
        { '7', new[] { "######", "....##", "....##", "...##.", "...##.", "..##..", "..##..", ".##...", ".##...", ".##..." } },
        { '8', new[] { ".####.", "##..##", "##..##", "##..##", ".####.", "##..##", "##..##", "##..##", "##..##", ".####." } },
        { '9', new[] { ".####.", "##..##", "##..##", "##..##", "##..##", ".#####", "....##", "....##", "##..##", ".####." } },
        { '-', new[] { "......", "......", "......", "......", "######", "######", "......", "......", "......", "......" } },
        // versões estreitas, só para "100"
        { 'i', new[] { ".#.", "##.", ".#.", ".#.", ".#.", ".#.", ".#.", ".#.", ".#.", "###" } },
        { 'o', new[] { ".##.", "#..#", "#..#", "#..#", "#..#", "#..#", "#..#", "#..#", "#..#", ".##." } },
    };

    static Bitmap RenderPixel16(int v, bool light) {
        var bmp = new Bitmap(16, 16);
        Color lvl = Theme.Level(v, light);
        Color text = v >= 0 && v <= 20 ? lvl : (light ? Color.FromArgb(28, 28, 28) : Color.White);
        string t = v < 0 ? "--" : v >= 100 ? "ioo" : v.ToString();
        int gap = 1, width = -gap;
        foreach (char c in t) width += Glyphs[c][0].Length + gap;
        int x = (16 - width + 1) / 2, y = 1;
        foreach (char c in t) {
            var gl = Glyphs[c];
            for (int r = 0; r < gl.Length; r++)
                for (int col = 0; col < gl[r].Length; col++)
                    if (gl[r][col] == '#') bmp.SetPixel(x + col, y + r, text);
            x += gl[0].Length + gap;
        }
        // barra de nível: linhas 13-14, colunas 1-14
        Color track = light ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(80, 255, 255, 255);
        int fill = v <= 0 ? 0 : Math.Max(1, (int)Math.Round(14 * v / 100.0));
        for (int col = 0; col < 14; col++)
            for (int r = 13; r <= 14; r++)
                bmp.SetPixel(1 + col, r, col < fill ? lvl : track);
        return bmp;
    }

    // Pilha 16x16: contorno + preenchimento na cor do nível (sem número)
    static Bitmap RenderBattery16(int v, bool light) {
        var bmp = new Bitmap(16, 16);
        Color edge = light ? Color.FromArgb(28, 28, 28) : Color.White;
        for (int x = 0; x <= 13; x++) { bmp.SetPixel(x, 3, edge); bmp.SetPixel(x, 12, edge); }
        for (int y = 3; y <= 12; y++) { bmp.SetPixel(0, y, edge); bmp.SetPixel(13, y, edge); }
        for (int y = 6; y <= 9; y++) { bmp.SetPixel(14, y, edge); bmp.SetPixel(15, y, edge); }
        int fill = v <= 0 ? 0 : Math.Max(2, (int)Math.Round(10 * v / 100.0));
        Color lvl = Theme.Level(v, light);
        for (int x = 0; x < fill; x++)
            for (int y = 5; y <= 10; y++) bmp.SetPixel(2 + x, y, lvl);
        return bmp;
    }

    public static IntPtr RenderIcon(int v, bool light, bool coarse) {
        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        if (size % 16 == 0 || coarse) {
            using (var px = coarse ? RenderBattery16(v, light) : RenderPixel16(v, light)) {
                if (size == 16) return px.GetHicon();
                using (var big = new Bitmap(size, size))
                using (var g = Graphics.FromImage(big)) {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(px, 0, 0, size, size);
                    return big.GetHicon();
                }
            }
        }
        float s = size / 16f;
        using (var bmp = new Bitmap(size, size))
        using (var g = Graphics.FromImage(bmp)) {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Color lvl = Theme.Level(v, light);
            Color text = v >= 0 && v <= 20 ? lvl : (light ? Color.FromArgb(28, 28, 28) : Color.White);
            string t = v < 0 ? "--" : v.ToString();

            // número na parte de cima
            float fs = size * (t.Length >= 3 ? 0.52f : 0.70f);
            float textH = size - 3.5f * s;
            using (var font = new Font("Segoe UI", fs, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(text))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
                g.DrawString(t, font, brush, new RectangleF(-3, -0.5f * s, size + 6, textH), sf);
            }

            // barrinha de nível embaixo
            float barH = Math.Max(2f, 2.5f * s), barY = size - barH - 0.5f * s, barX = 1.5f * s, barW = size - 3f * s;
            Color track = light ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(80, 255, 255, 255);
            using (var path = Theme.Rounded(new RectangleF(barX, barY, barW, barH), barH / 2))
            using (var b = new SolidBrush(track)) g.FillPath(b, path);
            if (v > 0)
                using (var path = Theme.Rounded(new RectangleF(barX, barY, Math.Max(barW * v / 100f, barH), barH), barH / 2))
                using (var b = new SolidBrush(lvl)) g.FillPath(b, path);
            return bmp.GetHicon();
        }
    }
}
