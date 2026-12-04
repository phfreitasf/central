// Central: hardware. Bateria (Redragon M999, Logitech HID++), telas (API CCD) e brilho (DDC/CI).
using System.Linq;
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

static class Native {
    [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("setupapi.dll")] public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr h, uint f);
    [DllImport("setupapi.dll")] public static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, uint i, ref IFD f);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref IFD f, IntPtr b, int sz, out int req, IntPtr d);
    [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sa, uint c, uint f, IntPtr t);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, out CAPS c);
    [StructLayout(LayoutKind.Sequential)] public struct IFD { public int cb; public Guid g; public int f; public IntPtr r; }
    [StructLayout(LayoutKind.Sequential)] public struct CAPS {
        public ushort Usage, UsagePage, InLen, OutLen, FeatLen;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] rest;
    }

    // Caminhos (minúsculos) de todas as interfaces HID que contêm `match`.
    public static List<string> HidPaths(string match) {
        var list = new List<string>();
        Guid g; HidD_GetHidGuid(out g);
        IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
        try {
            for (uint i = 0; ; i++) {
                var f = new IFD(); f.cb = Marshal.SizeOf(f);
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref f)) return list;
                int req; SetupDiGetDeviceInterfaceDetail(set, ref f, IntPtr.Zero, 0, out req, IntPtr.Zero);
                IntPtr b = Marshal.AllocHGlobal(req);
                try {
                    Marshal.WriteInt32(b, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(set, ref f, b, req, out req, IntPtr.Zero)) {
                        string p = Marshal.PtrToStringUni(b + 4).ToLowerInvariant();
                        if (p.Contains(match)) list.Add(p);
                    }
                } finally { Marshal.FreeHGlobal(b); }
            }
        } finally { SetupDiDestroyDeviceInfoList(set); }
    }

    public static SafeFileHandle Open(string path, bool overlapped) {
        return CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, overlapped ? 0x40000000u : 0, IntPtr.Zero);
    }

    // Usage page << 16 | usage da coleção, ou 0.
    public static uint Usage(string path) {
        using (var h = Open(path, false)) {
            IntPtr p; CAPS c;
            if (h.IsInvalid || !HidD_GetPreparsedData(h, out p)) return 0;
            HidP_GetCaps(p, out c); HidD_FreePreparsedData(p);
            return (uint)c.UsagePage << 16 | c.Usage;
        }
    }
}

// Log curto ao lado do .exe (log.txt), útil pra diagnosticar leituras que falham. Fica com no máximo ~200 KB.
static class Log {
    static readonly object gate = new object();
    public static void Write(string msg) {
        try {
            lock (gate) {
                string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log.txt");
                var fi = new FileInfo(f);
                if (fi.Exists && fi.Length > 200 * 1024) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
        } catch { }
    }
}

static class Mouse {
    const string Match = "vid_320f&pid_226f&mi_01&col02";

    public static string FindPath() {
        var l = Native.HidPaths(Match);
        return l.Count > 0 ? l[0] : null;
    }

    // Cabeçalho: 04 <soma> 00 <cmd> <len> <addr>; soma = cmd + len + addr. Nenhum comando usado aqui leva dados.
    static byte[] Cmd(byte cmd, byte len, byte addr = 0) {
        var b = new byte[64]; b[0] = 4; b[1] = (byte)(cmd + len + addr); b[3] = cmd; b[4] = len; b[5] = addr; return b;
    }

    // Sequência que o app oficial manda ao abrir (capturada com USBPcap). Só leituras de configuração e
    // abre/fecha sessão (01/02): nada é gravado no mouse. Depois de o receptor ser ligado, ele só informa a
    // bateria depois de receber essa sequência; antes disso o comando 1A fica sem resposta ou volta zerado.
    static byte[][] InitSequence() {
        var c19 = Cmd(0x19, 0); c19[1] = 0; // o app manda o 19 com o byte de soma zerado
        return new[] {
            Cmd(0xaa, 0), Cmd(0x01, 0), Cmd(0x03, 0x18, 0x00), Cmd(0x03, 0x0a, 0x18), Cmd(0x02, 0),
            Cmd(0x01, 0), Cmd(0x07, 0x18, 0x00), Cmd(0x07, 0x18, 0x18), Cmd(0x07, 0x18, 0x30),
            Cmd(0x07, 0x18, 0x48), Cmd(0x07, 0x18, 0x60), Cmd(0x07, 0x06, 0x78), Cmd(0x02, 0),
            Cmd(0xaa, 0), Cmd(0x05, 0x01, 0x00), Cmd(0x05, 0x18, 0x00), Cmd(0x05, 0x18, 0x18),
            Cmd(0x05, 0x18, 0x30), Cmd(0x05, 0x0f, 0x48), c19, Cmd(0xaa, 0),
        };
    }

    // Envia um comando e espera a resposta com o mesmo código (byte 3). null se não vier.
    // Escrita síncrona num handle, leitura assíncrona em outro: no mesmo FileStream as respostas atrasam.
    static byte[] Send(FileStream w, FileStream fs, ref Task<int> pending, ref byte[] buf, byte[] cmd, int timeoutMs) {
        w.Write(cmd, 0, 64);
        DateTime until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true) {
            int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
            if (left <= 0 || !pending.Wait(left)) return null;
            var r = buf;
            buf = new byte[64];
            pending = fs.ReadAsync(buf, 0, 64);
            if (r[0] == 4 && r[3] == cmd[3]) return r;
        }
    }

    // Retorna 0-100, ou -1 se não conseguiu ler.
    public static int ReadBattery() {
        string path = FindPath();
        if (path == null) return -1;
        // FILE_FLAG_OVERLAPPED: leituras com timeout, sem travar thread se o mouse não responder
        SafeFileHandle h = Native.Open(path, true), wh = Native.Open(path, false);
        if (h.IsInvalid || wh.IsInvalid) { h.Dispose(); wh.Dispose(); return -1; }
        using (var w = new FileStream(wh, FileAccess.ReadWrite, 1, false))
        using (var fs = new FileStream(h, FileAccess.ReadWrite, 64, true)) {
            try {
                var buf = new byte[64];
                var pending = fs.ReadAsync(buf, 0, 64);
                Send(w, fs, ref pending, ref buf, Cmd(0xaa, 0), 500);
                var r = Send(w, fs, ref pending, ref buf, Cmd(0x1a, 2), 1000);
                if (r != null && r[8] > 0 && r[8] <= 100) return r[8];
                Log.Write("Redragon: 1A " + (r == null ? "sem resposta" : "respondeu " + BitConverter.ToString(r, 0, 12)) + "; mandando inicialização");

                // sem resposta ou zerado: faz a mesma inicialização do app oficial e tenta de novo
                foreach (var c in InitSequence()) Send(w, fs, ref pending, ref buf, c, 300);
                r = Send(w, fs, ref pending, ref buf, Cmd(0x1a, 2), 1000);
                Log.Write("Redragon: depois da inicialização, 1A " + (r == null ? "sem resposta" : BitConverter.ToString(r, 0, 12)));
                if (r != null && r[8] <= 100) return r[8];
            } catch (Exception e) { Log.Write("Redragon: erro " + e.Message); }
        }
        return -1;
    }
}

// Logitech (receptores Unifying / Nano / Lightspeed) via HID++. Cada receptor expõe duas coleções vendor 0xFF00:
// usage 1 = relatório curto 0x10 (7 bytes), usage 2 = longo 0x11 (20 bytes). Aparelhos pareados ficam nos slots 1-6.
//   receptor: 10 FF 83 B5 <20+slot-1>     -> pairing info, byte 11 = tipo (1 teclado, 2 mouse); erro 8F se slot vazio
//   aparelho: 11 dd 00 0s <feature hi lo> -> getFeature, byte 4 = índice da feature (0 = não tem)
//             0x1004 Unified Battery, fn 1 -> byte 4 = %      0x1000 Battery Status, fn 0 -> byte 4 = %
// O nibble baixo do byte 3 (software id) casa resposta com pergunta.
class Logi : IDisposable {
    public class Device { public string Receiver, Name; public byte Slot; }

    readonly FileStream shortW, longW;
    readonly List<FileStream> readers = new List<FileStream>();
    readonly Queue<byte[]> inbox = new Queue<byte[]>();
    int swId;

    // receiver = parte do caminho antes de "&col", igual para as duas coleções
    static bool Pair(string receiver, out string sp, out string lp) {
        sp = lp = null;
        foreach (var p in Native.HidPaths(receiver)) {
            uint u = Native.Usage(p);
            if (u == 0xFF000001) sp = p; else if (u == 0xFF000002) lp = p;
        }
        return sp != null && lp != null;
    }

    Logi(string sp, string lp) {
        // escrita síncrona num handle, leitura assíncrona em outro: no mesmo FileStream as respostas atrasam
        shortW = new FileStream(Native.Open(sp, false), FileAccess.ReadWrite, 1, false);
        longW = new FileStream(Native.Open(lp, false), FileAccess.ReadWrite, 1, false);
        Pump(sp, 7); Pump(lp, 20);
    }

    void Pump(string path, int n) {
        var fs = new FileStream(Native.Open(path, true), FileAccess.ReadWrite, 1, true);
        readers.Add(fs);
        Action next = null;
        next = () => {
            var b = new byte[n];
            fs.ReadAsync(b, 0, n).ContinueWith(t => {
                if (t.Status != TaskStatus.RanToCompletion) return;
                lock (inbox) { inbox.Enqueue(b); Monitor.Pulse(inbox); }
                next();
            });
        };
        next();
    }

    public void Dispose() {
        foreach (var f in readers) try { f.Dispose(); } catch { }
        try { shortW.Dispose(); } catch { }
        try { longW.Dispose(); } catch { }
    }

    static byte[] Msg(byte id, params byte[] p) {
        var b = new byte[id == 0x10 ? 7 : 20]; b[0] = id; Array.Copy(p, 0, b, 1, p.Length); return b;
    }

    // Envia e espera a resposta; null em erro ou timeout (aparelho desligado).
    byte[] Req(byte[] m) {
        if (m[1] != 0xFF) { swId = swId % 15 + 1; m[3] = (byte)((m[3] & 0xF0) | swId); }
        lock (inbox) inbox.Clear();
        (m[0] == 0x10 ? shortW : longW).Write(m, 0, m.Length);
        DateTime until = DateTime.UtcNow.AddSeconds(3); // aparelho dormindo leva ~1,5 s pra acordar
        lock (inbox) {
            while (true) {
                while (inbox.Count > 0) {
                    var r = inbox.Dequeue();
                    if (r[1] != m[1]) continue;
                    if (r[2] == m[2] && r[3] == m[3] && (m[1] != 0xFF || r[4] == m[4])) return r;
                    if ((r[2] == 0x8F || r[2] == 0xFF) && r[3] == m[2] && r[4] == m[3]) return null;
                }
                int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                if (left <= 0) return null;
                Monitor.Wait(inbox, left);
            }
        }
    }

    static readonly string[] Kinds = { null, "Teclado", "Mouse" };

    public static List<Device> FindAll() {
        var list = new List<Device>();
        var seen = new HashSet<string>();
        foreach (var p in Native.HidPaths("vid_046d")) {
            int i = p.IndexOf("&col");
            if (i < 0) continue;
            string rcv = p.Substring(0, i);
            if (!seen.Add(rcv)) continue;
            string sp, lp;
            if (!Pair(rcv, out sp, out lp)) continue;
            try {
                using (var s = new Logi(sp, lp))
                    for (byte slot = 1; slot <= 6; slot++) {
                        var r = s.Req(Msg(0x10, 0xFF, 0x83, 0xB5, (byte)(0x20 + slot - 1)));
                        if (r == null || r.Length < 20) continue;
                        string kind = r[11] < Kinds.Length ? Kinds[r[11]] : null;
                        list.Add(new Device { Receiver = rcv, Slot = slot,
                            Name = (kind ?? "Aparelho " + slot) + " Logitech" });
                    }
            } catch { }
        }
        return list;
    }

    // Retorna 0-100, ou -1 se não conseguiu ler.
    public static int ReadBattery(Device d) {
        string sp, lp;
        if (!Pair(d.Receiver, out sp, out lp)) return -1;
        try {
            using (var s = new Logi(sp, lp)) {
                byte[] r;
                if ((r = s.Req(Msg(0x11, d.Slot, 0, 0x00, 0x10, 0x04))) != null && r[4] != 0 &&
                    (r = s.Req(Msg(0x11, d.Slot, r[4], 0x10))) != null) return Math.Min((int)r[4], 100);
                if ((r = s.Req(Msg(0x11, d.Slot, 0, 0x00, 0x10, 0x00))) != null && r[4] != 0 &&
                    (r = s.Req(Msg(0x11, d.Slot, r[4], 0x00))) != null) return Math.Min((int)r[4], 100);
            }
        } catch { }
        return -1;
    }
}

static class Ccd {
    [StructLayout(LayoutKind.Sequential)] public struct LUID { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] public struct Rational { public uint Num, Den; }
    [StructLayout(LayoutKind.Sequential)] public struct SourceInfo { public LUID Adapter; public uint Id, ModeIdx, Status; }
    [StructLayout(LayoutKind.Sequential)] public struct TargetInfo {
        public LUID Adapter; public uint Id, ModeIdx, Tech, Rotation, Scaling; public Rational Refresh;
        public uint ScanLine; public int Available; public uint Status;
    }
    [StructLayout(LayoutKind.Sequential)] public struct PathInfo { public SourceInfo Src; public TargetInfo Tgt; public uint Flags; }
    [StructLayout(LayoutKind.Explicit, Size = 64)] public struct ModeInfo {
        [FieldOffset(0)] public uint Type; [FieldOffset(4)] public uint Id; [FieldOffset(8)] public LUID Adapter;
        [FieldOffset(16)] public uint Width; [FieldOffset(20)] public uint Height; [FieldOffset(28)] public int X; [FieldOffset(32)] public int Y;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct TargetName {
        public uint Type, Size; public LUID Adapter; public uint Id;
        public uint Flags, Tech; public ushort Mfg, Product; public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Friendly;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
    }
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out uint np, out uint nm);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref uint np, [Out] PathInfo[] p, ref uint nm, [Out] ModeInfo[] m, IntPtr topo);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TargetName t);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint np, PathInfo[] p, uint nm, ModeInfo[] m, uint flags);

    public const uint QDC_ALL = 1, QDC_ACTIVE = 2, ACTIVE = 1, INVALID = 0xffffffff;
    const uint TOPOLOGY_SUPPLIED = 0x10, USE_SUPPLIED = 0x20, APPLY = 0x80, SAVE = 0x200, ALLOW_CHANGES = 0x400, PATH_ORDER = 0x2000;

    public static void Query(uint flags, out PathInfo[] p, out ModeInfo[] m) {
        for (int tries = 0; ; tries++) {
            uint np, nm;
            int r = GetDisplayConfigBufferSizes(flags, out np, out nm);
            if (r != 0) throw new Exception("GetDisplayConfigBufferSizes " + r);
            p = new PathInfo[np]; m = new ModeInfo[nm];
            r = QueryDisplayConfig(flags, ref np, p, ref nm, m, IntPtr.Zero);
            if (r == 122 && tries < 5) continue; // a configuração mudou no meio
            if (r != 0) throw new Exception("QueryDisplayConfig " + r);
            Array.Resize(ref p, (int)np); Array.Resize(ref m, (int)nm);
            return;
        }
    }

    public static string FriendlyName(LUID a, uint id, out uint tech) {
        var n = new TargetName { Type = 2, Size = (uint)Marshal.SizeOf(typeof(TargetName)), Adapter = a, Id = id };
        tech = 0;
        if (DisplayConfigGetDeviceInfo(ref n) != 0) return null;
        tech = n.Tech;
        return n.Friendly;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct SourceNameInfo {
        public uint Type, Size; public LUID Adapter; public uint Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Gdi;
    }
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SourceNameInfo t);

    // Nome GDI da origem (\.\DISPLAY1...), usado pra achar o monitor físico do brilho
    public static string SourceName(LUID a, uint id) {
        var n = new SourceNameInfo { Type = 1, Size = (uint)Marshal.SizeOf(typeof(SourceNameInfo)), Adapter = a, Id = id };
        return DisplayConfigGetDeviceInfo(ref n) == 0 ? n.Gdi : null;
    }

    public static bool Same(LUID a, LUID b) { return a.Low == b.Low && a.High == b.High; }

    // Liga um alvo: mantém os caminhos ativos e acrescenta um caminho livre para o alvo.
    public static int Enable(LUID adapter, uint target) {
        PathInfo[] all, act; ModeInfo[] _, am;
        Query(QDC_ALL, out all, out _);
        Query(QDC_ACTIVE, out act, out am);
        int pick = -1;
        for (int i = 0; i < all.Length && pick < 0; i++) {
            var p = all[i];
            if (!Same(p.Tgt.Adapter, adapter) || p.Tgt.Id != target || p.Tgt.Available == 0) continue;
            bool srcBusy = act.Any(a => Same(a.Src.Adapter, p.Src.Adapter) && a.Src.Id == p.Src.Id);
            if (!srcBusy) pick = i;
        }
        if (pick < 0) return -1;
        var np = all[pick];
        np.Flags = ACTIVE; np.Src.ModeIdx = INVALID; np.Tgt.ModeIdx = INVALID;

        // 1º: pede ao Windows a disposição que ele lembra pra esse conjunto de telas (posição e resolução)
        var topo = act.Concat(new[] { np }).ToArray();
        for (int i = 0; i < topo.Length; i++) { topo[i].Src.ModeIdx = INVALID; topo[i].Tgt.ModeIdx = INVALID; }
        int r = SetDisplayConfig((uint)topo.Length, topo, 0, null, TOPOLOGY_SUPPLIED | APPLY | PATH_ORDER);
        if (r == 0) return 0;

        // 2º: conjunto novo, sem lembrança: mantém as telas atuais e deixa o Windows escolher o modo da nova
        var paths = act.Concat(new[] { np }).ToArray();
        return SetDisplayConfig((uint)paths.Length, paths, (uint)am.Length, am, USE_SUPPLIED | APPLY | SAVE | ALLOW_CHANGES);
    }

    // Deixa ligados exatamente esses alvos, numa troca só, usando a disposição que o Windows lembra pra esse conjunto.
    // Diferente de 0 se o Windows não tiver disposição salva (aí quem chama faz uma tela de cada vez).
    public static int SetOnly(IList<KeyValuePair<LUID, uint>> want) {
        PathInfo[] all, act; ModeInfo[] _, am;
        Query(QDC_ALL, out all, out _);
        Query(QDC_ACTIVE, out act, out am);
        var paths = new List<PathInfo>();
        var used = new HashSet<string>();
        Func<SourceInfo, string> key = s => s.Adapter.Low + ":" + s.Adapter.High + ":" + s.Id;
        foreach (var a in act)
            if (want.Any(w => Same(w.Key, a.Tgt.Adapter) && w.Value == a.Tgt.Id)) { paths.Add(a); used.Add(key(a.Src)); }
        foreach (var w in want) {
            if (paths.Any(p => Same(p.Tgt.Adapter, w.Key) && p.Tgt.Id == w.Value)) continue;
            int pick = -1;
            for (int i = 0; i < all.Length && pick < 0; i++) {
                var p = all[i];
                if (!Same(p.Tgt.Adapter, w.Key) || p.Tgt.Id != w.Value || p.Tgt.Available == 0 || used.Contains(key(p.Src))) continue;
                pick = i; used.Add(key(p.Src));
            }
            if (pick < 0) return -1;
            var np = all[pick]; np.Flags = ACTIVE; paths.Add(np);
        }
        if (paths.Count == 0) return -2;
        var topo = paths.ToArray();
        for (int i = 0; i < topo.Length; i++) { topo[i].Src.ModeIdx = INVALID; topo[i].Tgt.ModeIdx = INVALID; }
        return SetDisplayConfig((uint)topo.Length, topo, 0, null, TOPOLOGY_SUPPLIED | APPLY | PATH_ORDER);
    }

    // Desliga um alvo: aplica os caminhos ativos sem ele, com só os modos que eles usam.
    public static int Disable(LUID adapter, uint target) {
        PathInfo[] act; ModeInfo[] am;
        Query(QDC_ACTIVE, out act, out am);
        var keep = act.Where(p => !(Same(p.Tgt.Adapter, adapter) && p.Tgt.Id == target)).ToArray();
        if (keep.Length == act.Length) return 0;
        if (keep.Length == 0) return -2;

        // 1º: disposição que o Windows lembra pra esse conjunto de telas
        var topo = (PathInfo[])keep.Clone();
        for (int i = 0; i < topo.Length; i++) { topo[i].Src.ModeIdx = INVALID; topo[i].Tgt.ModeIdx = INVALID; }
        if (SetDisplayConfig((uint)topo.Length, topo, 0, null, TOPOLOGY_SUPPLIED | APPLY | PATH_ORDER) == 0) return 0;

        // 2º: mantém as outras telas como estão
        var modes = new List<ModeInfo>();
        var map = new Dictionary<uint, uint>();
        Func<uint, uint> remap = idx => {
            if (idx == INVALID || idx >= am.Length) return INVALID;
            uint n;
            if (!map.TryGetValue(idx, out n)) { n = (uint)modes.Count; modes.Add(am[idx]); map[idx] = n; }
            return n;
        };
        for (int i = 0; i < keep.Length; i++) {
            keep[i].Src.ModeIdx = remap(keep[i].Src.ModeIdx);
            keep[i].Tgt.ModeIdx = remap(keep[i].Tgt.ModeIdx);
        }
        var ma = modes.ToArray();
        return SetDisplayConfig((uint)keep.Length, keep, (uint)ma.Length, ma, USE_SUPPLIED | APPLY | SAVE | ALLOW_CHANGES);
    }
}

class Tela {
    public Ccd.LUID Adapter; public uint Target; public string Name, Conn, Gdi; public bool Active, Primary; public int X, W, H;

    public static List<Tela> Listar() {
        Ccd.PathInfo[] all, act; Ccd.ModeInfo[] _, am;
        Ccd.Query(Ccd.QDC_ALL, out all, out _);
        Ccd.Query(Ccd.QDC_ACTIVE, out act, out am);
        var list = new List<Tela>();
        foreach (var p in all) {
            if (p.Tgt.Available == 0) continue;
            if (list.Any(x => Ccd.Same(x.Adapter, p.Tgt.Adapter) && x.Target == p.Tgt.Id)) continue;
            uint tech;
            string name = Ccd.FriendlyName(p.Tgt.Adapter, p.Tgt.Id, out tech);
            var t = new Tela { Adapter = p.Tgt.Adapter, Target = p.Tgt.Id, Conn = Conexao(tech), X = int.MaxValue };
            t.Name = string.IsNullOrEmpty(name) ? (tech == 0x80000000 ? "Tela do notebook" : "Tela " + p.Tgt.Id) : name;
            foreach (var a in act) {
                if (!Ccd.Same(a.Tgt.Adapter, t.Adapter) || a.Tgt.Id != t.Target) continue;
                t.Active = true;
                t.Gdi = Ccd.SourceName(a.Src.Adapter, a.Src.Id);
                if (a.Src.ModeIdx < am.Length) {
                    var sm = am[a.Src.ModeIdx];
                    t.X = sm.X; t.W = (int)sm.Width; t.H = (int)sm.Height; t.Primary = sm.X == 0 && sm.Y == 0;
                }
            }
            list.Add(t);
        }
        // nomes repetidos ganham um número
        foreach (var g in list.GroupBy(t => t.Name).Where(g => g.Count() > 1)) {
            int n = 1; foreach (var t in g) t.Name += " " + n++;
        }
        // ligadas da esquerda pra direita, depois as desligadas
        return list.OrderBy(t => t.Active ? 0 : 1).ThenBy(t => t.X).ToList();
    }

    static string Conexao(uint tech) {
        switch (tech) {
            case 0: return "VGA";
            case 4: return "DVI";
            case 5: return "HDMI";
            case 10: case 11: return "DisplayPort";
            case 15: return "Miracast";
            case 16: case 17: return "USB-C";
            case 0x80000000: return "interna";
            default: return null;
        }
    }
}


// Brilho por DDC/CI (código VCP 0x10). Cada chamada leva ~50 ms: nunca chamar na thread da interface.
static class Brilho {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PHYS { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string desc; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MI { public int cb; public int l, t, r, b, wl, wt, wr, wb; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dev; }
    delegate bool EnumProc(IntPtr hm, IntPtr hdc, IntPtr rc, IntPtr d);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, EnumProc f, IntPtr d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hm, ref MI mi);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hm, out uint n);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hm, uint n, [Out] PHYS[] p);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint cur, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PHYS[] p);

    static readonly object gate = new object();
    static readonly Dictionary<string, uint> maxes = new Dictionary<string, uint>();

    // Roda f em cada monitor físico ligado à saída gdi (\.\DISPLAYn).
    static bool With(string gdi, Func<IntPtr, bool> f) {
        bool ok = false;
        lock (gate) {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hm, hdc, rc, d) => {
                var mi = new MI { cb = Marshal.SizeOf(typeof(MI)) };
                if (!GetMonitorInfo(hm, ref mi) || !string.Equals(mi.dev, gdi, StringComparison.OrdinalIgnoreCase)) return true;
                uint n;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out n) || n == 0) return true;
                var p = new PHYS[n];
                if (!GetPhysicalMonitorsFromHMONITOR(hm, n, p)) return true;
                try { foreach (var x in p) ok |= f(x.h); } finally { DestroyPhysicalMonitors(n, p); }
                return true;
            }, IntPtr.Zero);
        }
        return ok;
    }

    // 0-100, ou -1 se o monitor não aceita DDC/CI
    public static int Ler(string gdi) {
        if (gdi == null) return -1;
        int v = -1;
        With(gdi, h => {
            uint cur, max;
            for (int i = 0; i < 2; i++) // DDC às vezes falha de primeira
                if (GetVCPFeatureAndVCPFeatureReply(h, 0x10, IntPtr.Zero, out cur, out max) && max > 0) {
                    lock (maxes) maxes[gdi] = max;
                    v = (int)Math.Round(cur * 100.0 / max); return true;
                }
            return false;
        });
        return v;
    }

    public static bool Gravar(string gdi, int pct) {
        if (gdi == null) return false;
        uint max; lock (maxes) if (!maxes.TryGetValue(gdi, out max)) max = 100;
        uint val = (uint)Math.Round(Math.Max(0, Math.Min(100, pct)) * max / 100.0);
        return With(gdi, h => SetVCPFeature(h, 0x10, val));
    }
}
