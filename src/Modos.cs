// Central: saída de som e modos Mesa / Filme.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// ── áudio (Core Audio + IPolicyConfig, a interface que o painel de Som usa pra trocar o padrão) ──
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator {
    [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
}
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection {
    [PreserveSig] int GetCount(out uint n);
    [PreserveSig] int Item(uint i, out IMMDevice d);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice {
    [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore ps);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out int st);
}
[StructLayout(LayoutKind.Sequential)] struct PKEY { public Guid fmt; public int pid; }
[StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public short vt, r1, r2, r3; public IntPtr p, p2; }
[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore {
    [PreserveSig] int GetCount(out int n);
    [PreserveSig] int GetAt(int i, out PKEY k);
    [PreserveSig] int GetValue(ref PKEY k, out PROPVARIANT v);
}
[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient { }
[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig {
    // só a ordem importa: SetDefaultEndpoint é o 11º método
    [PreserveSig] int GetMixFormat(); [PreserveSig] int GetDeviceFormat(); [PreserveSig] int ResetDeviceFormat();
    [PreserveSig] int SetDeviceFormat(); [PreserveSig] int GetProcessingPeriod(); [PreserveSig] int SetProcessingPeriod();
    [PreserveSig] int GetShareMode(); [PreserveSig] int SetShareMode(); [PreserveSig] int GetPropertyValue();
    [PreserveSig] int SetPropertyValue();
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
}

class AudioDev { public string Id, Name; }

static class Audio {
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);

    static IMMDeviceEnumerator E() { return (IMMDeviceEnumerator)new MMDeviceEnumeratorCo(); }

    static string NameOf(IMMDevice d) {
        IPropertyStore ps;
        if (d.OpenPropertyStore(0, out ps) != 0 || ps == null) return null;
        var k = new PKEY { fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 }; // PKEY_Device_FriendlyName
        PROPVARIANT v;
        if (ps.GetValue(ref k, out v) != 0) return null;
        string n = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null;
        PropVariantClear(ref v);
        return n;
    }

    // saídas ligadas agora
    public static List<AudioDev> Ativos() {
        var list = new List<AudioDev>();
        try {
            IMMDeviceCollection c;
            if (E().EnumAudioEndpoints(0, 1, out c) != 0) return list;
            uint n; c.GetCount(out n);
            for (uint i = 0; i < n; i++) {
                IMMDevice d; if (c.Item(i, out d) != 0) continue;
                string id; d.GetId(out id);
                list.Add(new AudioDev { Id = id, Name = NameOf(d) ?? id });
            }
        } catch (Exception e) { Log.Write("áudio: " + e.Message); }
        return list;
    }

    public static string PadraoId() {
        try {
            IMMDevice d;
            if (E().GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return null;
            string id; d.GetId(out id); return id;
        } catch { return null; }
    }

    public static string Nome(string id) {
        if (id == null) return null;
        try { IMMDevice d; return E().GetDevice(id, out d) == 0 ? NameOf(d) : null; } catch { return null; }
    }

    public static bool Ativo(string id) {
        if (id == null) return false;
        try { IMMDevice d; int st; return E().GetDevice(id, out d) == 0 && d.GetState(out st) == 0 && st == 1; } catch { return false; }
    }

    // padrão pra tudo: console, multimídia e comunicação
    public static bool Definir(string id) {
        try {
            var pc = (IPolicyConfig)new PolicyConfigClient();
            bool ok = true;
            for (int role = 0; role < 3; role++) ok &= pc.SetDefaultEndpoint(id, role) == 0;
            return ok;
        } catch (Exception e) { Log.Write("áudio: " + e.Message); return false; }
    }
}

// ── modos ────────────────────────────────────────────────────────────────
static class Modos {
    public static bool EhTv(Tela t) {
        string n = Cfg.GetStr("tv.tela");
        return n != null ? t.Name == n : t.Conn == "HDMI";
    }

    public static Tela Tv(List<Tela> telas) { return telas.FirstOrDefault(EhTv); }

    // "filme", "mesa" ou null (outra combinação)
    public static string Atual(List<Tela> telas) {
        var tv = Tv(telas);
        if (tv == null) return null;
        if (!tv.Active) return "mesa";
        return telas.Any(t => t != tv && t.Active) ? null : "filme";
    }

    static bool SaidaDaTv(string audioName, string tvName) {
        return audioName != null && tvName != null && audioName.StartsWith(tvName + " (", StringComparison.OrdinalIgnoreCase);
    }

    // antes de ir pra TV, o som atual vira o "da mesa"
    public static void GuardarSomMesa(string tvName) {
        string cur = Audio.PadraoId();
        if (cur != null && !SaidaDaTv(Audio.Nome(cur), tvName)) Cfg.SetStr("mesa.som.ultimo", cur);
    }

    // a saída HDMI só aparece uns segundos depois de a TV ligar
    public static void IrSomTv(string tvName) {
        string fixo = Cfg.GetStr("tv.som");
        for (int i = 0; i < 50; i++) {
            string id = fixo != null ? (Audio.Ativo(fixo) ? fixo : null)
                : Audio.Ativos().Where(a => SaidaDaTv(a.Name, tvName)).Select(a => a.Id).FirstOrDefault();
            if (id != null) { Log.Write("som -> " + Audio.Nome(id) + (Audio.Definir(id) ? "" : " (falhou)")); return; }
            Thread.Sleep(300);
        }
        Log.Write("som: a saída da TV não apareceu");
    }

    public static void IrSomMesa() {
        string id = Cfg.GetStr("mesa.som") ?? Cfg.GetStr("mesa.som.ultimo");
        if (id == null) return;
        for (int i = 0; i < 20 && !Audio.Ativo(id); i++) Thread.Sleep(300);
        if (Audio.Ativo(id)) Log.Write("som -> " + Audio.Nome(id) + (Audio.Definir(id) ? "" : " (falhou)"));
    }

    public static string Filme() {
        var telas = Tela.Listar();
        var tv = Tv(telas);
        if (tv == null) return "Escolha qual tela é a TV na Central, em TV e som.";
        var outras = telas.Where(t => t != tv && t.Active).Select(t => t.Name).ToList();
        if (outras.Count > 0) Cfg.SetStr("mesa.telas", string.Join("|", outras));
        GuardarSomMesa(tv.Name);
        string err = Aplicar(new[] { tv.Name });
        if (err != null) return err;
        IrSomTv(tv.Name);
        return null;
    }

    public static string Mesa() {
        var telas = Tela.Listar();
        var tv = Tv(telas);
        var nomes = (Cfg.GetStr("mesa.telas") ?? "").Split('|').Where(n => n.Length > 0 && telas.Any(t => t.Name == n)).ToList();
        if (nomes.Count == 0) nomes = telas.Where(t => t != tv).Select(t => t.Name).ToList();
        string err = Aplicar(nomes);
        if (err != null) return err;
        IrSomMesa();
        return null;
    }

    // deixa ligadas exatamente essas telas
    static string Aplicar(IEnumerable<string> nomes) {
        var set = new HashSet<string>(nomes);
        var telas = Tela.Listar();
        var want = telas.Where(t => set.Contains(t.Name)).Select(t => new KeyValuePair<Ccd.LUID, uint>(t.Adapter, t.Target)).ToList();
        if (want.Count == 0) return "Nenhuma tela pra ligar.";
        if (Ccd.SetOnly(want) == 0) return null;
        // o Windows não tem disposição salva pra esse conjunto: liga as que faltam e depois desliga as outras
        foreach (var t in telas.Where(t => set.Contains(t.Name) && !t.Active)) {
            string e = TelaOps.Set(t, true); if (e != null) return e;
        }
        foreach (var n in telas.Where(t => !set.Contains(t.Name) && t.Active).Select(t => t.Name).ToList()) {
            var t = Tela.Listar().FirstOrDefault(x => x.Name == n && x.Active);
            if (t != null) { string e = TelaOps.Set(t, false); if (e != null) return e; }
        }
        return null;
    }

    // TV ligada ou desligada pelo botão dela
    public static void DepoisDeTrocar(string tvName, bool ligou) {
        new Thread(() => {
            try { if (ligou) IrSomTv(tvName); else IrSomMesa(); } catch (Exception e) { Log.Write("som: " + e.Message); }
        }) { IsBackground = true }.Start();
    }
}

// ── botões Mesa / Filme ──────────────────────────────────────────────────
class ModeButtons : Control {
    readonly float s; readonly App app; readonly string atual;
    RectangleF ra, rb; int hover = -1;

    public ModeButtons(float s, App app) {
        this.s = s; this.app = app;
        try { atual = Modos.Atual(Tela.Listar()); } catch { }
        Height = (int)(68 * s);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    static Color Mix(Color a, Color b, float t) {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Pal.Bg);
        float gap = 8 * s, w = (Width - gap) / 2;
        ra = new RectangleF(0.5f, 0.5f, w - 1, Height - 1.5f);
        rb = new RectangleF(w + gap + 0.5f, 0.5f, w - 1, Height - 1.5f);
        Botao(g, ra, 0, "Mesa", "Monitores e headset", atual == "mesa");
        Botao(g, rb, 1, "Filme", "Só a TV, som na TV", atual == "filme");
    }

    void Botao(Graphics g, RectangleF r, int idx, string title, string sub, bool sel) {
        Color fill = sel ? Mix(Pal.Card, Pal.Accent, Pal.Light ? 0.12f : 0.18f) : hover == idx ? Mix(Pal.Card, Pal.Text, 0.04f) : Pal.Card;
        using (var path = Theme.Rounded(r, 6 * s)) {
            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            using (var p = new Pen(sel ? Pal.Accent : Pal.Border, sel ? 1.5f * s : 1)) g.DrawPath(p, path);
        }
        var gr = new RectangleF(r.X + 16 * s, r.Y + (r.Height - 24 * s) / 2, 24 * s, 24 * s);
        Glyphs.Monitor(g, gr, sel, s);
        if (idx == 1) {
            // triângulo de play dentro da tela
            float cx = gr.X + gr.Width / 2, cy = gr.Y + gr.Height * 0.08f + gr.Height * 0.32f;
            using (var b = new SolidBrush(sel ? Pal.Accent : Pal.Sub))
                g.FillPolygon(b, new[] { new PointF(cx - 3 * s, cy - 4 * s), new PointF(cx - 3 * s, cy + 4 * s), new PointF(cx + 4 * s, cy) });
        }
        float x = r.X + 52 * s;
        string st = app.ModoOcupado == idx ? "Trocando..." : sub;
        using (var ft = Pal.F(14, s)) using (var fs = Pal.F(12, s))
        using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {
            float y = r.Y + (r.Height - 37 * s) / 2;
            using (var b = new SolidBrush(Pal.Text)) g.DrawString(title, ft, b, new RectangleF(x, y, r.Right - x - 8 * s, 20 * s), sf);
            using (var b = new SolidBrush(Pal.Sub)) g.DrawString(st, fs, b, new RectangleF(x, y + 20 * s, r.Right - x - 8 * s, 18 * s), sf);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        int h = ra.Contains(e.Location) ? 0 : rb.Contains(e.Location) ? 1 : -1;
        if (h != hover) { hover = h; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        if (ra.Contains(e.Location)) app.RunMode(false);
        else if (rb.Contains(e.Location)) app.RunMode(true);
    }
}
