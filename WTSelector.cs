// 워썬더 모드 매니저 (2026-12-18): 격납고 선택기 + 사운드 선택기를 하나로 합침
//  격납고\hangars\<폴더>\hangar.txt (name=, blk=) + files\  -> 게임 폴더에 복사, config.blk 의 hangarBlk 줄
//  사운드\sounds\<폴더>\sound.txt (name=, cfg=) + files\*.bank -> 게임 sound\mod, config.blk 의 sound{ enable_mod }
//  사운드\격추음 후보\*.wav -> aircraft_gui bank 의 격추음 자리 (KillPatch)
//  스킨 zip -> 게임 UserSkins\<기체>_<이름> (SkinCore, 2026-12-21)
//  새 스킨 알림 화면과 작업 표시줄 아이콘은 SkinAlert.cs
// C# 5 (Windows 기본 .NET Framework csc) 로 빌드: source\build.bat
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

class Hangar
{
    public string Name, Blk, Dir;
    public bool Stock, Current;
    public override string ToString() { return Name; }
}

class SoundMod
{
    public string Name, Dir, Folder;
    public bool On, Stock;   // Stock = 맨 위 "게임 기본 소리" 줄 (켠 모드가 하나도 없을 때 체크)
    public List<string> Banks = new List<string>();   // files\ 안의 파일 이름
    public List<string> Cfg = new List<string>();     // config.blk sound{} 에 넣을 줄 (예: useLoopsForGunSound:b=yes)
    public string FilesDir { get { return Path.Combine(Dir, "files"); } }
    public override string ToString() { return Name; }
}

class KillItem
{
    public int Kind;          // 0 = 워썬더 기본음, 1 = 사운드팩 기본음, 2 = 추가한 wav
    public string Name, File; // File = 격추음 후보 폴더 안 파일 이름
    public double Sec;
    public override string ToString() { return Name; }
}

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main()
    {
        var args = Environment.GetCommandLineArgs(); Lang.Load(AppDomain.CurrentDomain.BaseDirectory);
        // 점검용: --check <zip> <결과.txt>  (격납고 zip 안에서 어떤 설정 파일을 고르는지)
        if (args.Length == 4 && args[1] == "--check") { HangarCore.Check(args[2], args[3]); return; }
        // 점검용: --hangar-apply-test <가짜 게임 폴더> <백업 폴더> <격납고 폴더 | stock>
        if (args.Length == 5 && args[1] == "--hangar-apply-test")
        {
            var h = args[4] == "stock" ? new Hangar { Stock = true, Name = "stock" } : new Hangar { Dir = args[4], Name = "test", Blk = File.ReadAllLines(Path.Combine(args[4], "hangar.txt")).First(l => l.StartsWith("blk=")).Substring(4) };
            File.WriteAllText(Path.Combine(args[3], "_result.txt"), HangarCore.ApplyCore(args[2], args[3], h).ToString());
            return;
        }
        // 점검용: --sound-apply-test <가짜 게임 폴더> <사운드 폴더>  (사운드 폴더의 sounds\ , enabled.txt, killsound.txt 대로 적용, 결과는 _result.txt)
        if (args.Length == 4 && args[1] == "--sound-apply-test")
        {
            var mods = SoundCore.LoadMods(args[3]);
            string kw; double kg; SoundCore.LoadKill(args[3], out kw, out kg);
            string r = SoundCore.ApplyCore(args[2], Path.Combine(args[3], "backup"), mods, kw, kg, SoundCore.LoadMuteCm(args[3]));
            File.WriteAllText(Path.Combine(args[3], "_result.txt"), r, new UTF8Encoding(false));
            return;
        }
        // 점검용: --skin-test <zip|폴더> <가짜 UserSkins> <결과.txt> [go]
        if (args.Length >= 5 && args[1] == "--skin-test") { SkinCore.Test(args[2], args[3], args[4], args.Length >= 6 && args[5] == "go"); return; }
        // 점검용: --alert-test <자료 폴더> <결과.txt> [api 주소 | -] [사진 수]
        if (args.Length >= 4 && args[1] == "--alert-test")
        {
            int th = 0; if (args.Length >= 6) int.TryParse(args[5], out th);
            AlertCore.Test(args[2], args[3], args.Length >= 5 ? args[4] : null, th); return;
        }
        // 점검용: --download-test <주소> <저장할 파일> <결과.txt>
        if (args.Length == 5 && args[1] == "--download-test")
        {
            string dr; try { AlertCore.Download(args[2], args[3], 100000000, null); dr = "ok " + new FileInfo(args[3]).Length; } catch (Exception ex) { dr = AlertCore.ErrText(ex); }
            File.WriteAllText(args[4], dr, new UTF8Encoding(false)); return;
        }
        // 점검용: --replace-test <결과.txt> <yes|no>  (이전 버전이 켜져 있을 때 바꾸기)
        if (args.Length == 4 && args[1] == "--replace-test")
        {
            bool asked = false; MainForm.AskReplace = delegate { asked = true; return args[3] == "yes"; };
            bool got = MainForm.TakeSingleInstance(false); File.WriteAllText(args[2], "물어봄=" + asked + " 새 버전이 켜짐=" + got, new UTF8Encoding(false)); return;
        }
        // 점검용: --shortcut-test <만들 바로 가기>
        if (args.Length == 3 && args[1] == "--shortcut-test") { AlertCore.MakeShortcut(args[2], Application.ExecutablePath); return; }
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // 점검용: --screenshot <png> [화면 번호]  (화면 밖에서 창을 그려 사진으로 저장, 포커스를 뺏지 않음)
        if (args.Length >= 3 && args[1] == "--screenshot")
        {
            MainForm.NoActivate = true;
            var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-6000, -6000), ShowInTaskbar = false };
            f.Shown += delegate
            {
                // 점검용: --screenshot <결과.txt> foldertest <yes|no> <게임|-> <격납고|-> <사운드팩|-> <격추음|->
                if (args.Length >= 9 && args[3] == "foldertest")
                {
                    MainForm.AutoAnswer = args[4] == "yes" ? DialogResult.Yes : DialogResult.No;
                    string res;
                    try { res = f.TestSaveFolders(args[5], args[6], args[7], args[8]); } catch (Exception ex) { res = "error " + ex; }
                    File.WriteAllText(args[2], res, new UTF8Encoding(false));
                    f.Close(); return;
                }
                if (args.Length >= 4 && args[3] == "folders")
                {
                    // 폴더 설정 창 사진
                    var d = f.MakeFolderForm(); d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-6000, -5000); d.ShowInTaskbar = false;
                    d.Show(); Application.DoEvents();
                    using (var bmp = new Bitmap(d.Width, d.Height)) { d.DrawToBitmap(bmp, new Rectangle(0, 0, d.Width, d.Height)); bmp.Save(args[2]); }
                    d.Close(); f.Close(); return;
                }
                if (args.Length >= 4) f.ShowPage(int.Parse(args[3]));
                Application.DoEvents();
                using (var bmp = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); bmp.Save(args[2]); }
                f.Close();
            };
            Application.Run(f);
            return;
        }
        // 점검용: --tray-test <결과.txt>  (화면 밖에서: 닫기 -> 숨기기 -> 두 번째 실행 -> 다시 보이기 -> 종료)
        // --full-test <결과.txt> <유닛>: 전체화면
        if (args.Length == 4 && args[1] == "--full-test")
        {
            MainForm.NoActivate = MainForm.TrayTest = true; string res = "";
            var ff = new MainForm { ShowInTaskbar = false };
            ff.Shown += delegate { try { res = ff.TestFull(args[2], args[3]); } catch (Exception ex) { res = "예외 " + ex; } ff.TestExit(); };
            Application.Run(ff); File.WriteAllText(args[2], res, new UTF8Encoding(false)); return;
        }
        // --older-test <결과.txt> <유닛> <몇 개까지> <new|dl>: 이전 글 불러오기만
        if (args.Length == 6 && args[1] == "--older-test")
        {
            MainForm.NoActivate = MainForm.TrayTest = true; string res = "";
            var of = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-6000, -6000), ShowInTaskbar = false };
            of.Shown += delegate { try { res = of.TestOlder(args[2], args[3], int.Parse(args[4]), args[5] == "dl"); } catch (Exception ex) { res = "예외 " + ex; } of.TestExit(); };
            Application.Run(of); File.WriteAllText(args[2], res, new UTF8Encoding(false)); return;
        }
        if (args.Length == 3 && args[1] == "--tray-test")
        {
            MainForm.NoActivate = MainForm.TrayTest = MainForm.StartHidden = true;
            var log = new StringBuilder("하나만 켜기 " + MainForm.TakeSingleInstance(false) + "\r\n");
            var tf = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-6000, -6000), ShowInTaskbar = false, Opacity = 0 };
            tf.Shown += delegate
            {
                log.AppendLine("숨긴 채 시작: 보임=" + tf.Visible); tf.Show();
                tf.Close(); log.AppendLine("닫은 뒤 보임=" + tf.Visible + " 없어짐=" + tf.IsDisposed);
                var p2 = Process.Start(Application.ExecutablePath); log.AppendLine("두 번째 실행이 스스로 끝남=" + p2.WaitForExit(10000));
                var until = DateTime.Now.AddSeconds(3); while (DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
                log.AppendLine("다시 보임=" + tf.Visible); log.AppendLine("클릭 " + tf.TestClick()); log.AppendLine("다시 클릭 " + tf.TestClick()); log.AppendLine(tf.TestThumbs(args[2])); try { log.AppendLine(tf.TestView(args[2])); } catch (Exception ex) { log.AppendLine("예외 " + ex); }
                tf.TestExit();
            };
            Application.Run(tf); log.AppendLine("종료됨");
            File.WriteAllText(args[2], log.ToString(), new UTF8Encoding(false)); return;
        }
        // 점검용: --lang-test <결과.txt>  (언어를 바꾸고 스스로 다시 켜지는지. 다시 켜진 쪽이 --lang-test2)
        if (args.Length == 3 && args[1].StartsWith("--lang-test"))
        {
            bool second = args[1] == "--lang-test2"; MainForm.NoActivate = MainForm.TrayTest = true; MainForm.RestartArgs = "--lang-test2 \"" + args[2] + "\"";
            bool got = MainForm.TakeSingleInstance(false, second);
            var lf = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-6000, -6000), ShowInTaskbar = false };
            lf.Shown += delegate { File.AppendAllText(args[2], (second ? "다시 켜짐=" : "처음 켜짐=") + got + " 제목=" + lf.Text + "\r\n", new UTF8Encoding(false)); if (second) lf.TestExit(); else lf.SwitchLang(!Lang.En); };
            Application.Run(lf); return;
        }
        // --tray: 창 없이 작업 표시줄 아이콘으로 시작 (윈도우를 켤 때 같이 켜기)
        bool hidden = args.Length >= 2 && args[1] == "--tray";
        if (!MainForm.TakeSingleInstance(hidden, args.Length >= 2 && args[1] == "--restart")) return;
        MainForm.StartHidden = hidden;
        Application.Run(hidden ? new MainForm { Opacity = 0, ShowInTaskbar = false } : new MainForm());
    }
}

// ---------- 격추음 바꾸기 ----------
// 워썬더 격추 이벤트 2개(공중/지상, 가이진 공식 FMOD 프로젝트와 같은 GUID)가 쓰는 소리를 찾아
// 그 자리를 새 PCM16 소리로 바꾼 aircraft_gui bank 를 만든다.
//  - 이벤트(EVTB) -> timeline GUID(+32) -> TLNB(52바이트, 악기 GUID +22, 길이 +42, 48kHz 단위) -> WAIB(악기 -> 소리 GUID) -> WAV 항목(fsb +18, 번호 +22)
//  - 새 소리는 FSB5(PCM16, 1개)로 만들어 SND 덩어리로 파일 끝에 붙이고, SNDH 표에 추가한 뒤 WAV 항목이 그것을 가리키게 한다.
//  - 사운드팩이 한 파일(aircraft_gui.bank)에 다 넣은 경우와, 기본 게임처럼 .bank + .assets.bank 로 나눈 경우 모두 된다.
static class KillPatch
{
    public static readonly string[] KillEvents = { "201979821cee9a4f85c82554fcfcf815", "fe548f36b09ef445a5dc7b9faa5dd50b" };
    public const string MetaName = "aircraft_gui.bank", AssetsName = "aircraft_gui.assets.bank";
    public const float EventDb = 10f;   // 추가한 격추음의 이벤트 볼륨 (FMOD 최대값 +10dB)
    const string GuiBus = "83e98d2c41eafa45b1bc87cd31edc8ad", MasterBus = "84ed6e477b1ec44ea1f9f5e7aa8de064";   // masterbank 의 인터페이스 묶음 / 마스터 버스 (기본 게임, OPEX 같음)

    class Ck { public string Id; public int Off, Len; public int Data { get { return Off + 8; } } }

    static int I32(byte[] b, int o) { return BitConverter.ToInt32(b, o); }
    static void W32(byte[] b, int o, int v) { var x = BitConverter.GetBytes(v); Buffer.BlockCopy(x, 0, b, o, 4); }
    static void W16(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
    static string Hex(byte[] b, int o, int n) { var sb = new StringBuilder(n * 2); for (int i = 0; i < n; i++) sb.Append(b[o + i].ToString("x2")); return sb.ToString(); }

    static List<Ck> Chunks(byte[] b)
    {
        var r = new List<Ck>();
        if (b.Length < 12 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "FEV ") throw new Exception(Lang.T("FMOD 사운드 파일이 아닙니다", "This is not an FMOD sound file"));
        Walk(b, 12, b.Length, r);
        return r;
    }
    static void Walk(byte[] b, int off, int end, List<Ck> r)
    {
        while (off + 8 <= end)
        {
            string id = Encoding.ASCII.GetString(b, off, 4); int len = I32(b, off + 4);
            if (len < 0 || off + 8 + len > b.Length) break;
            if (id == "LIST") { if (Encoding.ASCII.GetString(b, off + 8, 4) != "SND ") Walk(b, off + 12, off + 8 + len, r); }
            else r.Add(new Ck { Id = id, Off = off, Len = len });
            off += 8 + len + (len & 1);
        }
    }

    public static void ReadWav(string p, double gain, out int rate, out int ch, out short[] pcm)
    {
        var b = File.ReadAllBytes(p);
        if (b.Length < 12 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE") throw new Exception(Lang.T("wav 파일이 아닙니다 (mp3 등은 wav 로 바꿔서 넣어 주세요)", "This is not a wav file (convert mp3 and other formats to wav first)"));
        int pos = 12; rate = 0; ch = 0; int bits = 0, fmt = 0, off = -1, len = 0;
        while (pos + 8 <= b.Length)
        {
            string id = Encoding.ASCII.GetString(b, pos, 4); int l = I32(b, pos + 4);
            if (id == "fmt ") { fmt = BitConverter.ToInt16(b, pos + 8); ch = BitConverter.ToInt16(b, pos + 10); rate = I32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); if (fmt == -2 && l >= 26) fmt = BitConverter.ToInt16(b, pos + 32); }
            if (id == "data") { off = pos + 8; len = Math.Min(l, b.Length - off); break; }
            pos += 8 + l + (l & 1);
        }
        if (off < 0 || (fmt != 1 && fmt != 3) || ch < 1 || ch > 2) throw new Exception(Lang.T("이 wav 형식은 쓸 수 없습니다 (모노/스테레오 PCM wav 만 됩니다)", "This wav format can't be used (only mono/stereo PCM wav)"));
        int bps = bits / 8, n = len / bps; pcm = new short[n];
        for (int i = 0; i < n; i++)
        {
            int o = off + i * bps; double v;
            if (fmt == 3 && bits == 32) v = BitConverter.ToSingle(b, o);
            else if (bits == 16) v = BitConverter.ToInt16(b, o) / 32768.0;
            else if (bits == 24) v = (b[o] | (b[o + 1] << 8) | ((sbyte)b[o + 2] << 16)) / 8388608.0;
            else if (bits == 32) v = I32(b, o) / 2147483648.0;
            else if (bits == 8) v = (b[o] - 128) / 128.0;
            else throw new Exception(Lang.T("이 wav 비트 수는 쓸 수 없습니다", "This wav bit depth can't be used"));
            double y = gain <= 1 ? v * gain : Math.Tanh(v * gain);   // 100% 넘으면 부드럽게 눌러서 찢어지지 않게
            pcm[i] = (short)Math.Max(-32768, Math.Min(32767, Math.Round(y * 32767)));
        }
        if (Array.IndexOf(Freqs, rate) < 0) throw new Exception(Lang.T("이 wav 의 샘플레이트(", "This wav's sample rate (") + rate + Lang.T("Hz)는 쓸 수 없습니다 (44100 또는 48000 Hz 로 바꿔 주세요)", " Hz) can't be used (convert it to 44100 or 48000 Hz)"));
    }
    public static MemoryStream WavStream(int rate, int ch, short[] pcm)
    {
        var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + pcm.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(pcm.Length * 2);
        foreach (var x in pcm) w.Write(x);
        ms.Position = 0; return ms;
    }
    static readonly int[] Freqs = { 4000, 8000, 11000, 11025, 16000, 22050, 24000, 32000, 44100, 48000, 96000 };

    static byte[] MakeFsb(byte[] tmplHeader, int rate, int ch, short[] pcm)
    {
        int fi = Array.IndexOf(Freqs, rate); long frames = pcm.Length / ch;
        int dataSize = pcm.Length * 2, padded = (dataSize + 31) / 32 * 32;
        ulong sh = ((ulong)fi << 1) | ((ulong)(ch - 1) << 5) | ((ulong)frames << 34);
        var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes("FSB5")); w.Write(1); w.Write(1); w.Write(8); w.Write(0); w.Write(padded); w.Write(2);   // 버전1, 소리1개, PCM16
        // 0x1C: 표시값 (Vorbis 묶음은 1, 압축 안 한 묶음은 0), 0x20~0x2B: 0, 0x2C~0x3B: 묶음 고유 번호(해시)
        // 고유 번호를 다른 묶음에서 베끼면 게임이 같은 묶음으로 착각해서 엉뚱한 소리를 낸다 -> 소리 내용으로 새로 만든다
        w.Write(0); w.Write(new byte[12]);
        var raw = new byte[pcm.Length * 2]; Buffer.BlockCopy(pcm, 0, raw, 0, raw.Length);
        using (var md5 = System.Security.Cryptography.MD5.Create()) w.Write(md5.ComputeHash(raw));
        w.Write(sh);
        foreach (var s in pcm) w.Write(s);
        for (int i = dataSize; i < padded; i++) w.Write((byte)0);
        return ms.ToArray();
    }

    // 채프·플레어 음성 경고 (F-35 등 "Chaff, Flare"): 기본 게임 소리 vws_chaff_flare 2개를 쓰는 이벤트. OPEX 도 같은 이벤트 번호
    public static readonly string[] CmVoiceEvents = { "408c310372328f40a4d344b342734323", "e7d4df64d6751a4fb7cbf79f1bbaf650" };

    // 이벤트 버스 볼륨을 -80dB(소리 없음)로. 이벤트 안에 든 GUID 중 GBSB 머리인 것이 그 이벤트의 버스. 바꾼 개수를 돌려준다
    public static int MuteEvents(byte[] meta, string[] events)
    {
        var mc = Chunks(meta); int n = 0;
        var gbsb = new Dictionary<string, int>();
        for (int i = 0; i < mc.Count; i++) if (mc[i].Id == "GBSB" && mc[i].Len >= 16) gbsb[Hex(meta, mc[i].Data, 16)] = i;
        foreach (var ev in events)
        {
            var e = mc.FirstOrDefault(c => c.Id == "EVTB" && c.Len >= 48 && Hex(meta, c.Data, 16) == ev);
            if (e == null) continue;
            for (int p = e.Data + 16; p + 16 <= e.Data + e.Len; p++)
            {
                int gi; if (!gbsb.TryGetValue(Hex(meta, p, 16), out gi) || gi + 1 >= mc.Count) continue;
                var bk = mc[gi + 1]; if (bk.Id != "BUS ") continue;
                // 볼륨 자리: 효과(페이더) 항목이 있으면 +32, 없으면 +14 (둘 다 바로 앞 u16 = 8)
                int vo = -1;
                if (bk.Len >= 36 && BitConverter.ToUInt16(meta, bk.Data + 12) == 16 && BitConverter.ToUInt16(meta, bk.Data + 30) == 8) vo = bk.Data + 32;
                else if (bk.Len >= 18 && BitConverter.ToUInt16(meta, bk.Data + 12) == 8) vo = bk.Data + 14;
                if (vo < 0) continue;
                float db = BitConverter.ToSingle(meta, vo);
                if (db > -80 && db <= 20) { Buffer.BlockCopy(BitConverter.GetBytes(-80f), 0, meta, vo, 4); n++; }
                break;
            }
        }
        return n;
    }

    // 원래 격추음이 들어 있는 파일(meta 이면 true)과 vgmstream 번호(1부터)를 찾는다
    public static bool FindOriginal(byte[] meta, byte[] assets, out bool inMeta, out int subsong)
    {
        inMeta = false; subsong = 0;
        var mc = Chunks(meta);
        string wave = null;
        foreach (var ev in KillEvents)
        {
            var e = mc.FirstOrDefault(c => c.Id == "EVTB" && c.Len >= 48 && Hex(meta, c.Data, 16) == ev); if (e == null) continue;
            string tl = Hex(meta, e.Data + 32, 16);
            var t = mc.FirstOrDefault(c => c.Id == "TLNB" && c.Len == 52 && Hex(meta, c.Data, 16) == tl); if (t == null) continue;
            string inst = Hex(meta, t.Data + 22, 16);
            var wi = mc.FirstOrDefault(c => c.Id == "WAIB" && c.Len == 32 && Hex(meta, c.Data, 16) == inst); if (wi == null) continue;
            wave = Hex(meta, wi.Data + 16, 16); break;
        }
        if (wave == null) return false;
        byte[] wb = meta; var wc = mc;
        var w = wc.FirstOrDefault(c => c.Id == "WAV " && c.Len == 30 && Hex(wb, c.Data, 16) == wave);
        if (w != null) inMeta = true;
        else { if (assets == null) return false; wb = assets; wc = Chunks(wb); w = wc.FirstOrDefault(c => c.Id == "WAV " && c.Len == 30 && Hex(wb, c.Data, 16) == wave); if (w == null) return false; }
        int fsb = BitConverter.ToUInt16(wb, w.Data + 18), sub = BitConverter.ToUInt16(wb, w.Data + 22);
        var sh = wc.FirstOrDefault(c => c.Id == "SNDH"); if (sh == null) return false;
        int before = 0;
        for (int i = 0; i < fsb; i++) { int fo = I32(wb, sh.Data + 4 + i * 8); before += I32(wb, fo + 8); }
        subsong = before + sub + 1;
        return true;
    }

    // meta = aircraft_gui.bank, assets = aircraft_gui.assets.bank (없으면 null). 바뀐 파일을 돌려준다 (assets 를 안 건드리면 outAssets = null)
    public static string Make(byte[] meta, byte[] assets, string wavPath, double gain, out byte[] outMeta, out byte[] outAssets, bool openFader = true)
    {
        meta = (byte[])meta.Clone(); outAssets = null;
        var mc = Chunks(meta);
        // 1) 격추 이벤트 -> timeline -> 악기 -> 소리
        var waves = new HashSet<string>(); var tlLen = new List<int>();
        foreach (var ev in KillEvents)
        {
            var e = mc.FirstOrDefault(c => c.Id == "EVTB" && c.Len >= 48 && Hex(meta, c.Data, 16) == ev);
            if (e == null) continue;
            string tl = Hex(meta, e.Data + 32, 16);
            var t = mc.FirstOrDefault(c => c.Id == "TLNB" && c.Len == 52 && Hex(meta, c.Data, 16) == tl);
            if (t == null) throw new Exception(Lang.T("이 사운드팩은 격추음 구조가 달라서 바꿀 수 없습니다 (timeline)", "This sound pack stores the kill sound differently, so it can't be changed (timeline)"));
            string inst = Hex(meta, t.Data + 22, 16);
            var wi = mc.FirstOrDefault(c => c.Id == "WAIB" && c.Len == 32 && Hex(meta, c.Data, 16) == inst);
            if (wi == null) throw new Exception(Lang.T("이 사운드팩은 격추음 구조가 달라서 바꿀 수 없습니다 (악기)", "This sound pack stores the kill sound differently, so it can't be changed (instrument)"));
            waves.Add(Hex(meta, wi.Data + 16, 16));
            tlLen.Add(t.Data + 42);
        }
        if (waves.Count == 0) throw new Exception(Lang.T("격추음 이벤트를 찾지 못했습니다", "Kill sound event not found"));
        // 같은 소리를 쓰는 다른 이벤트도 있다 (OPEX: 격추 알림 이벤트 8794d199…). 그 소리를 쓰는 악기가 놓인 timeline 을 모두 늘린다
        var insts = new HashSet<string>(mc.Where(c => c.Id == "WAIB" && c.Len == 32 && waves.Contains(Hex(meta, c.Data + 16, 16))).Select(c => Hex(meta, c.Data, 16)));
        tlLen.Clear();
        foreach (var t in mc.Where(c => c.Id == "TLNB" && c.Len == 52 && insts.Contains(Hex(meta, c.Data + 22, 16)))) tlLen.Add(t.Data + 42);

        // 2) WAV 항목이 있는 파일 (한 파일짜리 팩이면 meta, 기본 게임처럼 나뉜 경우 assets)
        bool inMeta = mc.Any(c => c.Id == "WAV " && c.Len == 30 && waves.Contains(Hex(meta, c.Data, 16)));
        byte[] wb = inMeta ? meta : assets;
        if (wb == null) throw new Exception(AssetsName + Lang.T(" 파일이 없습니다", " is missing"));
        if (!inMeta) wb = (byte[])wb.Clone();
        var wc = inMeta ? mc : Chunks(wb);
        var wavs = wc.Where(c => c.Id == "WAV " && c.Len == 30 && waves.Contains(Hex(wb, c.Data, 16))).ToList();
        if (wavs.Count == 0) throw new Exception(Lang.T("격추음 소리 항목을 찾지 못했습니다", "Kill sound entry not found"));

        // 3) 새 소리
        int rate, ch; short[] pcm; ReadWav(wavPath, gain, out rate, out ch, out pcm);
        long frames = pcm.Length / ch;
        int units = (int)Math.Ceiling(frames / (double)rate * 48000);
        foreach (var p in tlLen) W32(meta, p, units);   // meta 안 timeline 길이 (wb 가 meta 면 같은 배열)
        // 3-1) 이벤트 볼륨: 팩이 격추 이벤트 볼륨을 낮춰 둔 경우가 있다 (OPEX: -10dB, 알림 이벤트 -6dB).
        //      추가한 소리일 때는 0dB 로 올린다 -> 크기는 선택기의 크기 값으로만 정해진다
        //      구조: EVTB +32 timeline, +119 이벤트 버스 GUID -> GBSB(같은 GUID) 다음 BUS chunk, +12 u16 16, +30 u16 8, +32 float dB
        if (openFader)
        {
            var tlSet = new HashSet<string>(mc.Where(c => c.Id == "TLNB" && c.Len == 52 && insts.Contains(Hex(meta, c.Data + 22, 16))).Select(c => Hex(meta, c.Data, 16)));
            foreach (var e in mc.Where(c => c.Id == "EVTB" && c.Len >= 135 && tlSet.Contains(Hex(meta, c.Data + 32, 16))).ToList())
            {
                string bus = Hex(meta, e.Data + 119, 16);
                int gi = mc.FindIndex(c => c.Id == "GBSB" && c.Len >= 16 && Hex(meta, c.Data, 16) == bus);
                if (gi < 0 || gi + 1 >= mc.Count) continue;
                var bk = mc[gi + 1];
                if (bk.Id != "BUS " || bk.Len < 36 || BitConverter.ToUInt16(meta, bk.Data + 12) != 16 || BitConverter.ToUInt16(meta, bk.Data + 30) != 8) continue;
                float db = BitConverter.ToSingle(meta, bk.Data + 32);
                // 게임 믹서의 인터페이스 묶음(GUI 그룹 버스, masterbank)이 -10dB 라서 이벤트를 +10dB 로 두어야 전체가 0dB 가 된다
                if (db < EventDb && db >= -80) Buffer.BlockCopy(BitConverter.GetBytes(EventDb), 0, meta, bk.Data + 32, 4);
                // 인터페이스 묶음(GUI 그룹 버스)에는 -10dB 와 컴프레서(-6dB 넘으면 1/4 로 누름)가 있어서 키워도 눌린다.
                // 격추 이벤트만 그 묶음을 건너뛰고 마스터 버스로 바로 보낸다 (EVTB +48 = 입력 버스, IBSB +18 = 나가는 곳)
                string ib = Hex(meta, e.Data + 48, 16);
                var ibc = mc.FirstOrDefault(c => c.Id == "IBSB" && c.Len >= 34 && Hex(meta, c.Data, 16) == ib);
                if (ibc != null && Hex(meta, ibc.Data + 18, 16) == GuiBus)
                    for (int k = 0; k < 16; k++) meta[ibc.Data + 18 + k] = Convert.ToByte(MasterBus.Substring(k * 2, 2), 16);
            }
        }

        // 4) wb 다시 짜기: 최상위 chunk, PROJ 안 SNDH, SND 덩어리들
        var top = new List<int[]>();
        for (int o = 12; o + 8 <= wb.Length; ) { int l = I32(wb, o + 4); if (l < 0) break; top.Add(new[] { o, l }); o += 8 + l + (l & 1); }
        int projIdx = top.FindIndex(t => Encoding.ASCII.GetString(wb, t[0], 4) == "LIST" && Encoding.ASCII.GetString(wb, t[0] + 8, 4) == "PROJ");
        var snds = top.Where(t => Encoding.ASCII.GetString(wb, t[0], 4) == "SND ").ToList();
        if (projIdx < 0 || snds.Count == 0) throw new Exception(Lang.T("소리 덩어리를 찾지 못했습니다", "Sound data not found"));
        int pOff = top[projIdx][0], pLen = top[projIdx][1];
        var sndhCk = wc.FirstOrDefault(c => c.Id == "SNDH" && c.Off > pOff && c.Off < pOff + 8 + pLen);
        if (sndhCk == null) throw new Exception(Lang.T("SNDH 없음", "SNDH missing"));
        int nFsb = (sndhCk.Len - 4) / 8;
        // SNDH 머리: u16 (묶음 수*2+1), u16 8(한 칸 크기). 이것을 안 고치면 게임이 새 묶음을 못 찾는다 (bankIndex < mSoundBankOffsets.count() 오류)
        if (nFsb != snds.Count || BitConverter.ToUInt16(wb, sndhCk.Data) != nFsb * 2 + 1 || BitConverter.ToUInt16(wb, sndhCk.Data + 2) != 8) throw new Exception(Lang.T("소리 표가 맞지 않습니다", "The sound table does not match"));
        foreach (var w in wavs) { W16(wb, w.Data + 18, nFsb); W16(wb, w.Data + 22, 0); }
        // 기존 FSB 들
        var fsbs = new List<byte[]>();
        for (int i = 0; i < nFsb; i++)
        {
            int fo = I32(wb, sndhCk.Data + 4 + i * 8), fs = I32(wb, sndhCk.Data + 4 + i * 8 + 4);
            if (fo <= 0 || fo + fs > wb.Length || Encoding.ASCII.GetString(wb, fo, 4) != "FSB5") throw new Exception(Lang.T("소리 덩어리 위치가 이상합니다", "The sound data position is wrong"));
            var fb = new byte[fs]; Buffer.BlockCopy(wb, fo, fb, 0, fs); fsbs.Add(fb);
        }
        var tmpl = new byte[60]; Buffer.BlockCopy(fsbs[0], 0, tmpl, 0, 60);
        fsbs.Add(MakeFsb(tmpl, rate, ch, pcm));
        // 새 PROJ (SNDH 가 8바이트 늘어남)
        int sRel = sndhCk.Off - pOff;
        var proj = new MemoryStream();
        proj.Write(wb, pOff, sRel);
        proj.Write(Encoding.ASCII.GetBytes("SNDH"), 0, 4); proj.Write(BitConverter.GetBytes(sndhCk.Len + 8), 0, 4);
        proj.Write(wb, sndhCk.Data, sndhCk.Len); proj.Write(new byte[8], 0, 8);
        int after = sndhCk.Data + sndhCk.Len + (sndhCk.Len & 1);
        proj.Write(wb, after, pOff + 8 + pLen - after);
        var p2 = proj.ToArray(); W32(p2, 4, p2.Length - 8);
        W16(p2, sRel + 8, (nFsb + 1) * 2 + 1);
        // 파일
        var outMs = new MemoryStream();
        outMs.Write(wb, 0, 12);
        int projOut = -1;
        for (int i = 0; i < top.Count; i++)
        {
            var t = top[i];
            if (i == projIdx) { projOut = (int)outMs.Position; outMs.Write(p2, 0, p2.Length); if ((p2.Length & 1) != 0) outMs.WriteByte(0); continue; }
            if (Encoding.ASCII.GetString(wb, t[0], 4) == "SND ") continue;
            outMs.Write(wb, t[0], 8 + t[1] + (t[1] & 1));
        }
        var pos = new List<int>();
        foreach (var fb in fsbs)
        {
            int dataStart = (int)outMs.Position + 8, pad = (32 - dataStart % 32) % 32;
            outMs.Write(Encoding.ASCII.GetBytes("SND "), 0, 4); outMs.Write(BitConverter.GetBytes(pad + fb.Length), 0, 4); outMs.Write(new byte[pad], 0, pad);
            pos.Add((int)outMs.Position); outMs.Write(fb, 0, fb.Length); if ((fb.Length & 1) != 0) outMs.WriteByte(0);
        }
        var ob = outMs.ToArray(); W32(ob, 4, ob.Length - 8);
        int sh = projOut + sRel;
        for (int i = 0; i < fsbs.Count; i++) { W32(ob, sh + 8 + 4 + i * 8, pos[i]); W32(ob, sh + 8 + 4 + i * 8 + 4, fsbs[i].Length); }
        if (inMeta) { outMeta = ob; }
        else { outMeta = meta; outAssets = ob; }
        return Lang.KillName(Path.GetFileNameWithoutExtension(wavPath)) + " (" + (frames / (double)rate).ToString("0.0") + Lang.T("초", " s");
    }
}

static class SoundCore
{
    public static readonly Regex SoundOpen = new Regex(@"^\s*sound\s*\{\s*$", RegexOptions.IgnoreCase);
    public static readonly Regex EnableLine = new Regex(@"^\s*enable_mod:b\s*=\s*(\w+)", RegexOptions.IgnoreCase);
    public static readonly Regex CfgInText = new Regex(@"(useLoopsForGunSound|useLoopsForGMGunSound)\s*:\s*b\s*=\s*(yes|no)", RegexOptions.IgnoreCase);
    public static readonly string[] ManagedKeys = { "useLoopsForGunSound", "useLoopsForGMGunSound" };
    public static readonly string[] DocExt = { ".txt", ".md", ".ini", ".cfg", ".blk" };

    // config.blk 의 sound{ enable_mod } 값: true / false / null(줄 없음)
    public static bool? ConfigEnabled(string gameDir)
    {
        var lines = File.ReadAllLines(Path.Combine(gameDir, "config.blk"), Encoding.UTF8);
        int s, e; if (!SoundBlock(lines, out s, out e)) return null;
        for (int i = s + 1; i < e; i++)
        {
            var m = EnableLine.Match(lines[i]);
            if (m.Success) return m.Groups[1].Value.ToLowerInvariant() == "yes";
        }
        return null;
    }

    static bool SoundBlock(IList<string> lines, out int start, out int end)
    {
        start = end = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (!SoundOpen.IsMatch(lines[i])) continue;
            int depth = 0;
            for (int j = i; j < lines.Count; j++)
            {
                depth += lines[j].Count(c => c == '{') - lines[j].Count(c => c == '}');
                if (depth <= 0) { start = i; end = j; return true; }
            }
            return false;
        }
        return false;
    }

    // ---------- 목록 ----------
    public static List<SoundMod> LoadMods(string toolDir, string soundsDir = null)
    {
        string sdir = soundsDir ?? Path.Combine(toolDir, "sounds");
        var on = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string ep = Path.Combine(toolDir, "enabled.txt");
        if (File.Exists(ep)) foreach (var l in File.ReadAllLines(ep, Encoding.UTF8)) if (l.Trim() != "") on.Add(l.Trim());
        var res = new List<SoundMod>();
        if (!Directory.Exists(sdir)) return res;
        foreach (var d in Directory.GetDirectories(sdir).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
        {
            string folder = Path.GetFileName(d);
            if (folder.StartsWith("_")) continue;
            string ini = Path.Combine(d, "sound.txt");
            if (!File.Exists(ini)) continue;
            var m = new SoundMod { Dir = d, Folder = folder, Name = folder, On = on.Contains(folder) };
            foreach (var l in File.ReadAllLines(ini, Encoding.UTF8))
            {
                int i = l.IndexOf('='); if (i < 0) continue;
                string k = l.Substring(0, i).Trim().ToLowerInvariant(), v = l.Substring(i + 1).Trim();
                if (k == "name" && v != "") m.Name = v;
                if (k == "cfg" && v != "") m.Cfg.Add(v);
            }
            if (Directory.Exists(m.FilesDir))
                m.Banks = Directory.GetFiles(m.FilesDir).Select(Path.GetFileName).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            if (m.Banks.Count == 0) continue;
            res.Add(m);
        }
        return res;
    }

    public static string Category(string bank)
    {
        string b = Path.GetFileNameWithoutExtension(bank).ToLowerInvariant().Replace(".assets", "").Replace(".strings", "").TrimStart('_');
        var map = new[] {
            new[] { "aircraft_engines", Lang.T("항공기 엔진", "Aircraft engines") }, new[] { "aircraft_guns", Lang.T("항공기 기관포·기관총", "Aircraft guns") }, new[] { "aircraft_effects", Lang.T("항공기 효과음 (피격·폭발 등)", "Aircraft effects (hits, explosions)") },
            new[] { "aircraft_ambient", Lang.T("항공기 주변음 (바람 등)", "Aircraft ambience (wind)") }, new[] { "aircraft_common", Lang.T("항공기 공통", "Aircraft common") }, new[] { "aircraft_gui", Lang.T("항공기 경고음·조작음", "Aircraft warnings and controls") },
            new[] { "aircraft_music", Lang.T("음악", "Music") }, new[] { "tanks_engines", Lang.T("전차 엔진", "Tank engines") }, new[] { "tanks_weapons", Lang.T("전차 포·무기", "Tank guns and weapons") }, new[] { "tanks_effects_radio", Lang.T("전차 무전 효과", "Tank radio effects") },
            new[] { "tanks_effects", Lang.T("전차 효과음", "Tank effects") }, new[] { "tanks_explosions", Lang.T("전차 폭발", "Tank explosions") }, new[] { "tanks_ambient", Lang.T("전차 주변음", "Tank ambience") }, new[] { "tanks_object_crash", Lang.T("전차 충돌음", "Tank collisions") },
            new[] { "ships_", Lang.T("함선", "Ships") }, new[] { "crew_dialogs", Lang.T("승무원 음성", "Crew voices") }, new[] { "dialogs_chat", Lang.T("무전 채팅 음성", "Radio chat voices") }, new[] { "dialogs", Lang.T("음성", "Voices") },
            new[] { "masterbank", Lang.T("마스터 뱅크 (전체 소리 목록)", "Master bank (list of all sounds)") }, new[] { "showroom", Lang.T("격납고 소리", "Hangar sounds") }, new[] { "event", Lang.T("이벤트", "Events") }, new[] { "infantry_", Lang.T("보병", "Infantry") }, new[] { "football", Lang.T("축구 이벤트", "Football event") } };
        foreach (var p in map) if (b.StartsWith(p[0])) return p[1];
        return Lang.T("기타", "Other");
    }

    // 켠 모드들의 파일을 sound\mod 에 맞추고 config.blk 의 sound{} 를 바꾼다. 결과 설명 한 줄을 돌려준다.
    // - 목록에 없는 파일이 sound\mod 에 있으면 지우지 않고 backup\<시각>\mod 로 옮긴다.
    // - 보관함 파일과 똑같은 사본은 그냥 지운다 (보관함에 원본이 있으므로).
    public static string ApplyCore(string gameDir, string backupDir, List<SoundMod> mods, string killWav, double killGain, bool muteCm = false)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string bdir = Path.Combine(backupDir, stamp);
        string modDir = Path.Combine(gameDir, "sound", "mod");
        var want = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods.Where(x => x.On))
            foreach (var b in m.Banks) want[b] = Path.Combine(m.FilesDir, b);
        // 보관함에 있는 모든 파일 (이름 → 경로들): 지울 파일이 보관함 사본인지 확인용
        var store = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods)
            foreach (var b in m.Banks)
            {
                List<string> l;
                if (!store.TryGetValue(b, out l)) store[b] = l = new List<string>();
                l.Add(Path.Combine(m.FilesDir, b));
            }

        // 격추음: 바꾼 aircraft_gui 파일을 만든다 (켠 팩의 것, 없으면 게임 기본 파일을 바탕으로)
        var gen = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        // 결과 문구: 격추음 / 채프·플레어 음성
        string killMsg = killWav == StockKill ? Lang.T("워썬더 기본음", "War Thunder default") : string.IsNullOrEmpty(killWav) ? (want.ContainsKey(KillPatch.MetaName) ? Lang.T("사운드팩 기본음", "Sound pack default") : Lang.T("워썬더 기본음", "War Thunder default")) : "";
        string cmMsg = muteCm ? "" : Lang.T("켜기 (원래대로)", "On (default)");
        string toolDir0 = Path.GetDirectoryName(backupDir);
        if (killWav == StockKill)
        {
            // 워썬더 기본음: 켠 팩이 aircraft_gui 를 바꿀 때만 기본 격추음을 다시 넣는다 (팩이 없으면 이미 기본음)
            killWav = null;
            if (want.ContainsKey(KillPatch.MetaName))
            {
                try
                {
                    string gs0 = Path.Combine(gameDir, "sound");
                    killWav = ExtractKill(toolDir0, Path.Combine(gs0, KillPatch.MetaName), Path.Combine(gs0, KillPatch.AssetsName), "워썬더기본");
                    killGain = 1.0;
                }
                catch (Exception ex) { killMsg = Lang.T("⚠ 워썬더 기본음을 꺼내지 못했습니다 (", "⚠ Could not extract the War Thunder default sound (") + ex.Message + ")"; }
            }
        }
        if (!string.IsNullOrEmpty(killWav))
        {
            try
            {
                string gs = Path.Combine(gameDir, "sound");
                string ms = want.ContainsKey(KillPatch.MetaName) ? want[KillPatch.MetaName] : Path.Combine(gs, KillPatch.MetaName);
                string asrc = want.ContainsKey(KillPatch.AssetsName) ? want[KillPatch.AssetsName] : Path.Combine(gs, KillPatch.AssetsName);
                byte[] om, oa;
                bool orig = killWav.StartsWith(Path.Combine(toolDir0, "_cache"), StringComparison.OrdinalIgnoreCase);   // 원래 격추음(기본음/팩 기본음)은 볼륨 그대로
                killMsg = KillPatch.Make(File.ReadAllBytes(ms), File.Exists(asrc) ? File.ReadAllBytes(asrc) : null, killWav, killGain, out om, out oa, !orig)
                    + ")";
                if (orig) killMsg = Lang.T("워썬더 기본음", "War Thunder default");
                gen[KillPatch.MetaName] = om;
                if (oa != null) gen[KillPatch.AssetsName] = oa;
            }
            catch (Exception ex) { gen.Clear(); killMsg = Lang.T("⚠ 바꾸지 못했습니다 (", "⚠ Could not change it (") + ex.Message + ")"; }
        }
        // 채프·플레어 음성 끄기: 격추음으로 만든 파일이 있으면 그것에, 없으면 켠 팩(또는 게임 기본) aircraft_gui.bank 에
        if (muteCm)
        {
            try
            {
                byte[] mb;
                if (gen.ContainsKey(KillPatch.MetaName)) mb = gen[KillPatch.MetaName];
                else mb = (byte[])File.ReadAllBytes(want.ContainsKey(KillPatch.MetaName) ? want[KillPatch.MetaName] : Path.Combine(gameDir, "sound", KillPatch.MetaName)).Clone();
                int n = KillPatch.MuteEvents(mb, KillPatch.CmVoiceEvents);
                if (n > 0) { gen[KillPatch.MetaName] = mb; cmMsg = Lang.T("끄기", "Off"); }
                else cmMsg = Lang.T("⚠ 음성을 찾지 못했습니다", "⚠ Voice not found");
            }
            catch (Exception ex) { cmMsg = Lang.T("⚠ 끄지 못했습니다 (", "⚠ Could not turn it off (") + ex.Message + ")"; }
        }
        // 지난번에 만든 격추음 파일 기록 (이름|md5) - 그 파일은 백업 없이 지우거나 덮어쓴다
        string genRec = Path.Combine(Path.GetDirectoryName(backupDir), "generated.txt");
        var oldGen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(genRec)) foreach (var l in File.ReadAllLines(genRec, Encoding.UTF8)) { int i = l.IndexOf('|'); if (i > 0) oldGen[l.Substring(0, i)] = l.Substring(i + 1); }
        Func<string, bool> isOldGen = delegate (string path) { string h; return oldGen.TryGetValue(Path.GetFileName(path), out h) && Md5(path) == h; };

        int copied = 0, removed = 0, moved = 0;
        // 게임이 사운드 모드를 막아 둔 기록 (소리 오류가 나면 게임이 만듦): 적용할 때 풀어 준다
        string prohibited = Path.Combine(gameDir, "cache", "prohibitedMods");
        bool unblocked = false;
        if ((want.Count > 0 || gen.Count > 0) && File.Exists(prohibited))
        {
            Directory.CreateDirectory(bdir);
            string pb = Path.Combine(bdir, "prohibitedMods");
            if (File.Exists(pb)) File.Delete(pb);
            File.Move(prohibited, pb);
            unblocked = true;
        }
        if (Directory.Exists(modDir))
        {
            foreach (var f in Directory.GetFiles(modDir, "*", System.IO.SearchOption.AllDirectories))
            {
                string rel = f.Substring(modDir.Length + 1);
                bool top = !rel.Contains('\\');
                if (top && (want.ContainsKey(rel) || gen.ContainsKey(rel))) continue;
                if (top && isOldGen(f)) { File.Delete(f); removed++; continue; }
                List<string> cands;
                if (top && store.TryGetValue(rel, out cands) && cands.Any(c => SameFile(c, f))) { File.Delete(f); removed++; continue; }
                string t = Path.Combine(bdir, "mod", rel);
                Directory.CreateDirectory(Path.GetDirectoryName(t));
                File.Move(f, t);
                moved++;
            }
            foreach (var d in Directory.GetDirectories(modDir, "*", System.IO.SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
        }
        if (want.Count > 0 || gen.Count > 0) Directory.CreateDirectory(modDir);
        foreach (var kv in want)
        {
            if (gen.ContainsKey(kv.Key)) continue;
            string t = Path.Combine(modDir, kv.Key);
            if (File.Exists(t))
            {
                if (SameFile(kv.Value, t)) continue;
                List<string> cands;
                // 지난번에 선택기가 만든 파일(격추음/음성 끄기)은 백업하지 않고 덮어쓴다
                if (!isOldGen(t) && !(store.TryGetValue(kv.Key, out cands) && cands.Any(c => SameFile(c, t))))
                {
                    string b = Path.Combine(bdir, "mod", kv.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(b));
                    File.Copy(t, b, true);
                    moved++;
                }
            }
            File.Copy(kv.Value, t, true);
            copied++;
        }
        var newRec = new List<string>();
        foreach (var kv in gen)
        {
            string t = Path.Combine(modDir, kv.Key);
            if (File.Exists(t) && !isOldGen(t))
            {
                List<string> cands;
                if (!(store.TryGetValue(kv.Key, out cands) && cands.Any(c => SameFile(c, t))))
                {
                    string b = Path.Combine(bdir, "mod", kv.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(b));
                    File.Copy(t, b, true);
                    moved++;
                }
            }
            File.WriteAllBytes(t, kv.Value);
            newRec.Add(kv.Key + "|" + Md5(t));
        }
        File.WriteAllLines(genRec, newRec, new UTF8Encoding(false));
        if (Directory.Exists(modDir) && want.Count == 0 && gen.Count == 0 && !Directory.EnumerateFileSystemEntries(modDir).Any())
            try { Directory.Delete(modDir); } catch { }

        // config.blk
        string cfgPath = Path.Combine(gameDir, "config.blk");
        Directory.CreateDirectory(bdir);
        File.Copy(cfgPath, Path.Combine(bdir, "config.blk"), true);
        var lines = new List<string>(File.ReadAllLines(cfgPath, Encoding.UTF8));
        int s, e;
        if (!SoundBlock(lines, out s, out e))
        {
            lines.Add("");
            lines.Add("sound{");
            lines.Add("  fmod_sound_enable:b=yes");
            lines.Add("}");
            SoundBlock(lines, out s, out e);
        }
        var wantCfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods.Where(x => x.On))
            foreach (var c in m.Cfg)
            {
                int i = c.IndexOf(':'); if (i > 0) wantCfg[c.Substring(0, i)] = c;
            }
        // sound{} 안의 enable_mod 와 관리하는 키 줄을 지우고 다시 넣는다
        for (int i = e - 1; i > s; i--)
        {
            string t = lines[i].Trim();
            if (EnableLine.IsMatch(lines[i]) || ManagedKeys.Any(k => t.StartsWith(k + ":", StringComparison.OrdinalIgnoreCase))) { lines.RemoveAt(i); e--; }
        }
        var add = new List<string> { "  enable_mod:b=" + (want.Count > 0 || gen.Count > 0 ? "yes" : "no") };
        foreach (var c in wantCfg.Values) add.Add("  " + c);
        lines.InsertRange(e, add);
        File.WriteAllLines(cfgPath, lines, new UTF8Encoding(false));
        PruneBackups(backupDir, 20);

        var r = new List<string>();
        // 한 줄에 하나씩 "항목 - 값". 마지막 줄은 참고 (파일 수 등)
        r.Add(Lang.T("격추음 - ", "Kill sound - ") + killMsg);
        r.Add(Lang.T("채프/플레어 음성 - ", "Chaff/flare voice - ") + cmMsg);
        var note = new List<string>();
        if (copied > 0) note.Add(Lang.T("파일 ", "files copied: ") + copied + Lang.T("개 복사", ""));
        if (removed > 0) note.Add(removed + Lang.T("개 뺌", " removed"));
        if (moved > 0) note.Add(Lang.T("목록에 없던 파일 ", "unlisted files moved to the backup folder: ") + moved + Lang.T("개는 backup 폴더로 옮김", ""));
        if (unblocked) note.Add(Lang.T("게임이 막아 둔 사운드 모드 기록을 풀었음", "cleared the game's block on sound mods"));
        if (note.Count > 0) r.Add("(" + string.Join(", ", note) + ")");
        return string.Join("\n", r);
    }

    static string Md5(string p) { using (var md5 = MD5.Create()) using (var s = File.OpenRead(p)) return BitConverter.ToString(md5.ComputeHash(s)).Replace("-", ""); }

    // 격추음 설정: killsound.txt (file=격추음 후보 폴더 안 파일 이름, volume=%)
    public static string KillDirOverride;   // 설정 창에서 다른 폴더를 고르면 여기에 (null = 기본 "사운드\격추음 후보")
    public static string KillDir(string toolDir) { return !string.IsNullOrEmpty(KillDirOverride) ? KillDirOverride : Path.Combine(toolDir, "격추음 후보"); }
    public static void LoadKill(string toolDir, out string wav, out double gain)
    {
        wav = null; gain = FixedKillGain; string f = null;
        string p = Path.Combine(toolDir, "killsound.txt");
        if (File.Exists(p))
            foreach (var l0 in File.ReadAllLines(p, Encoding.UTF8))
            {
                string l = l0.TrimStart((char)0xFEFF);
                if (l.StartsWith("file=")) f = l.Substring(5).Trim();
                // volume= 줄은 더 이상 쓰지 않는다 (크기 조절 없앰, 항상 100)
            }
        if (f == StockKill) wav = StockKill;
        else if (!string.IsNullOrEmpty(f) && File.Exists(Path.Combine(KillDir(toolDir), f))) wav = Path.Combine(KillDir(toolDir), f);
    }
    public const string StockKill = "@워썬더기본음";
    // 2026-12-18 사용자 기준: 이 크기(예전 크기 8)로 넣은 게임 소리가 마음에 든다고 함 -> 모든 추가 격추음을 이 크기로 넣는다
    public const double FixedKillGain = 0.08;

    // 사운드 파일에서 원래 격추음을 wav 로 꺼낸다 (tools\vgmstream 사용, _cache 에 저장해 두고 다시 씀)
    public static string ExtractKill(string toolDir, string metaPath, string assetsPath, string tag)
    {
        var fi = new FileInfo(metaPath);
        string akey = File.Exists(assetsPath) ? "_" + new FileInfo(assetsPath).Length : "";
        string cache = Path.Combine(toolDir, "_cache");
        Directory.CreateDirectory(cache);
        string outWav = Path.Combine(cache, tag + "_" + fi.Length + akey + "_" + fi.LastWriteTimeUtc.Ticks + ".wav");
        if (File.Exists(outWav)) return outWav;
        byte[] meta = File.ReadAllBytes(metaPath), assets = File.Exists(assetsPath) ? File.ReadAllBytes(assetsPath) : null;
        bool inMeta; int sub;
        if (!KillPatch.FindOriginal(meta, assets, out inMeta, out sub)) throw new Exception(Lang.T("원래 격추음을 찾지 못했습니다", "Original kill sound not found"));
        string exe = Path.Combine(toolDir, "tools", "vgmstream", "vgmstream-cli.exe");
        if (!File.Exists(exe)) throw new Exception(Lang.T("tools\\vgmstream 이 없습니다", "tools\\vgmstream is missing"));
        foreach (var old in Directory.GetFiles(cache, tag + "_*.wav")) try { File.Delete(old); } catch { }
        var psi = new ProcessStartInfo(exe, "-s " + sub + " -o \"" + outWav + "\" \"" + (inMeta ? metaPath : assetsPath) + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden };
        using (var pr = Process.Start(psi)) { if (!pr.WaitForExit(30000)) { try { pr.Kill(); } catch { } } }
        if (!File.Exists(outWav)) throw new Exception(Lang.T("소리를 꺼내지 못했습니다", "Could not extract the sound"));
        return outWav;
    }
    public static void SaveKill(string toolDir, string file, int volume, bool muteCm)
    {
        File.WriteAllText(Path.Combine(toolDir, "killsound.txt"), "file=" + (file ?? "") + "\r\nvolume=" + volume + "\r\nmutecm=" + (muteCm ? 1 : 0) + "\r\n", new UTF8Encoding(false));
    }
    public static bool LoadMuteCm(string toolDir)
    {
        string p = Path.Combine(toolDir, "killsound.txt");
        return File.Exists(p) && File.ReadAllLines(p, Encoding.UTF8).Any(l => l.Trim() == "mutecm=1");
    }

    static bool SameFile(string a, string b)
    {
        var fa = new FileInfo(a); var fb = new FileInfo(b);
        if (fa.Length != fb.Length) return false;
        using (var md5 = MD5.Create())
        using (var sa = File.OpenRead(a))
        using (var sb = File.OpenRead(b))
            return md5.ComputeHash(sa).SequenceEqual(md5.ComputeHash(sb));
    }

    static void PruneBackups(string backupDir, int keep)
    {
        var dirs = Directory.GetDirectories(backupDir).OrderByDescending(x => x).Skip(keep).ToList();
        foreach (var d in dirs)
            try { FileSystem.DeleteDirectory(d, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); } catch { }
    }
}

static class HangarCore
{
    public static readonly Regex HangarLine = new Regex(@"^\s*hangarBlk:t\s*=", RegexOptions.IgnoreCase);
    public static readonly Regex HangarValue = new Regex(@"^\s*hangarBlk:t\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);
    public static readonly Regex MissionLine = new Regex(@"^\s*hangarMission:t\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Multiline);
    public static readonly string[] DocExt = { ".txt", ".md", ".pdf", ".doc", ".docx", ".url", ".htm", ".html", ".rtf" };
    public static readonly string[] ImgExt = { ".jpg", ".jpeg", ".png", ".bmp" };

    public static string CurrentBlk(string gameDir)
    {
        foreach (var l in File.ReadAllLines(Path.Combine(gameDir, "config.blk"), Encoding.UTF8))
        {
            var m = HangarValue.Match(l);
            if (m.Success) return m.Groups[1].Value;
        }
        return null;
    }

    public static string Norm(string blk) { return blk == null ? "" : blk.Replace('\\', '/').Trim().ToLowerInvariant(); }

    public static List<Hangar> LoadHangars(string hangarsDir, string gameDir)
    {
        var res = new List<Hangar>();
        string cur = Norm(CurrentBlk(gameDir));
        res.Add(new Hangar { Name = Lang.T("기본 격납고 (게임 기본)", "Default hangar"), Stock = true, Current = cur == "" });
        foreach (var d in Directory.GetDirectories(hangarsDir).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
        {
            if (Path.GetFileName(d).StartsWith("_")) continue;
            string ini = Path.Combine(d, "hangar.txt");
            if (!File.Exists(ini)) continue;
            var h = new Hangar { Dir = d, Name = Path.GetFileName(d) };
            foreach (var l in File.ReadAllLines(ini, Encoding.UTF8))
            {
                int i = l.IndexOf('='); if (i < 0) continue;
                string k = l.Substring(0, i).Trim().ToLowerInvariant(), v = l.Substring(i + 1).Trim();
                if (k == "name" && v != "") h.Name = v;
                if (k == "blk") h.Blk = v;
            }
            if (string.IsNullOrEmpty(h.Blk)) continue;
            h.Current = Norm(h.Blk) == cur;
            res.Add(h);
        }
        return res;
    }

    // 다른 파일만 게임 폴더로 복사 (덮어쓰는 파일은 backup\<시각>\files 에), config.blk 의 hangarBlk 줄 변경
    public static int ApplyCore(string gameDir, string backupDir, Hangar h)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string bdir = Path.Combine(backupDir, stamp);
        int copied = 0;
        {
            if (!h.Stock)
            {
                string fdir = Path.Combine(h.Dir, "files");
                foreach (var f in Directory.GetFiles(fdir, "*", System.IO.SearchOption.AllDirectories))
                {
                    string rel = f.Substring(fdir.Length + 1), t = Path.Combine(gameDir, rel);
                    if (File.Exists(t))
                    {
                        if (SameFile(f, t)) continue;
                        string b = Path.Combine(bdir, "files", rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(b));
                        File.Copy(t, b, true);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(t));
                    File.Copy(f, t, true);
                    copied++;
                }
            }
            string cfg = Path.Combine(gameDir, "config.blk");
            Directory.CreateDirectory(bdir);
            File.Copy(cfg, Path.Combine(bdir, "config.blk"), true);
            var lines = new List<string>(File.ReadAllLines(cfg, Encoding.UTF8));
            int idx = lines.FindIndex(x => HangarLine.IsMatch(x));
            if (h.Stock) { if (idx >= 0) lines.RemoveAt(idx); }
            else
            {
                string ln = "hangarBlk:t=\"" + h.Blk + "\"";
                if (idx >= 0) lines[idx] = ln; else lines.Insert(0, ln);
            }
            File.WriteAllLines(cfg, lines, new UTF8Encoding(false));
            PruneBackups(backupDir, 20);
        }
        return copied;
    }

    static bool SameFile(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        using (var md5 = MD5.Create())
        using (var fa = File.OpenRead(a))
        using (var fb = File.OpenRead(b))
            return md5.ComputeHash(fa).SequenceEqual(md5.ComputeHash(fb));
    }

    static void PruneBackups(string backupDir, int keep)
    {
        var dirs = Directory.GetDirectories(backupDir).OrderByDescending(x => x).Skip(keep).ToList();
        foreach (var d in dirs)
            try { FileSystem.DeleteDirectory(d, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); } catch { }
    }

    // 점검용: 격납고선택기.exe --check <zip> <결과.txt>  (zip 을 풀어 어떤 설정 파일 / 위치를 고르는지만 기록)
    public static void Check(string zip, string outTxt)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "hangar_check_" + DateTime.Now.Ticks);
        try
        {
            ZipFile.ExtractToDirectory(zip, tmp, Encoding.GetEncoding(936));
            string src = Path.GetFullPath(tmp).TrimEnd('\\');
            var cands = FindHangarBlks(src);
            var sb = new StringBuilder();
            foreach (var c in cands)
            {
                string root = FindRoot(src, c.Key, c.Value);
                sb.AppendLine("blk=" + c.Key.Substring(root.Length + 1).Replace('\\', '/') + "  root=" + (root.Length > src.Length ? root.Substring(src.Length + 1) : "(zip 맨 위)") + "  files=" + Directory.GetFiles(root, "*", System.IO.SearchOption.AllDirectories).Length);
            }
            if (cands.Count == 0) sb.AppendLine("찾지 못함");
            File.WriteAllText(outTxt, sb.ToString(), new UTF8Encoding(false));
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
    }

    public static List<KeyValuePair<string, string>> FindHangarBlks(string src)
    {
        var cands = new List<KeyValuePair<string, string>>();
        foreach (var f in Directory.GetFiles(src, "*.blk", System.IO.SearchOption.AllDirectories))
        {
            string rel = f.Substring(src.Length + 1);
            if (rel.Split('\\').Any(p => p.Equals("content", StringComparison.OrdinalIgnoreCase))) continue;
            if (new FileInfo(f).Length > 4000000) continue;
            var m = MissionLine.Match(File.ReadAllText(f, Encoding.UTF8));
            if (m.Success) cands.Add(new KeyValuePair<string, string>(f, m.Groups[1].Value));
        }
        return cands;
    }

    // 게임 폴더에 해당하는 위치: 설정 파일이 가리키는 hangarMission 파일이 실제로 있는 곳
    public static string FindRoot(string src, string blk, string mission)
    {
        mission = mission.Replace('/', '\\');
        for (string d = Path.GetDirectoryName(blk); d != null && d.Length >= src.Length; d = Path.GetDirectoryName(d))
            if (File.Exists(Path.Combine(d, mission))) return d;
        return Path.GetDirectoryName(blk);
    }
}

// ======================= 스킨 추가 =======================
// zip(또는 폴더) 안의 스킨을 기체별 폴더 "<기체>_<이름>" 으로 나눠 게임 UserSkins 에 넣는다 (2026-12-21).
//  - 스킨 폴더 = .blk 가 들어 있는 폴더. 그 안의 blk 를 기체(유닛 이름 -> 기체 계열)별로 묶어 계열마다 폴더 하나
//  - 텍스처 등 나머지 파일은 첫 폴더에 복사하고 다른 계열 폴더에는 하드 링크 (디스크 자리 한 번만)
//  - blk 가 없는 스킨은 폴더 하나 그대로 (텍스처 이름으로 기체를 알 수 있으면 앞에 붙임)
class SkinEntry
{
    public string Name, Dir;
    public List<string> Units = new List<string>(), Fams = new List<string>();
    public override string ToString() { return Name; }
}

static class SkinCore
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string target, IntPtr sa);

    // 유닛 이름(blk 파일 이름) -> 기체 계열. D:\WT_Skins\skin_rename.ps1 과 같은 표
    static readonly string[,] Map = {
        { "^f_15ex$", "F-15EX" }, { "^f_15ia$", "F-15IA" }, { "^f_15e$", "F-15E" }, { "^f_15i_raam", "F-15I" }, { "^f_15c", "F-15C" }, { "^f_15j", "F-15J" }, { "^f_15a", "F-15A" },
        { "^f_14a", "F-14A" }, { "^f_14b", "F-14B" }, { "^f_14d", "F-14D" }, { "^f_16c", "F-16C" }, { "^f_16a", "F-16A" }, { "^f_35i", "F-35I" }, { "^f_35a", "F-35A" },
        { "^cf_188", "CF-188A" }, { "^fa_18a", "FA-18A" }, { "^fa_18c", "FA-18C" }, { "^ef_2000", "EF-2000" },
        { "^j_11", "J-11" }, { "^j_16", "J-16" }, { "^su_27", "Su-27" }, { "^su_30", "Su-30" }, { "^su_33", "Su-33" }, { "^su_35s", "Su-35S" },
        { "^mig_29", "MiG-29" }, { "^mirage_f1c", "Mirage-F1C" }, { "^rafale_c", "Rafale-C" }, { "^rafale_eg", "Rafale-EG" }, { "^saab_ja37", "JA37DI" },
        { "^us_m1a1_aim", "M1A1-AIM" }, { "^us_m1a1_hc_usmc", "M1A1-HC-USMC" }, { "^us_m1a1_hc", "M1A1-HC" }, { "^us_m1a1", "M1A1" },
        { "^us_m1a2_sep2", "M1A2-SEPv2" }, { "^us_m1a2_sep", "M1A2-SEP" }, { "^us_m1a2", "M1A2" }, { "^us_hstv_l", "HSTV-L" } };
    static readonly string[] Countries = { "us", "germ", "ger", "ussr", "rus", "uk", "fr", "it", "jp", "cn", "ch", "sw", "il", "isr" };
    static readonly Dictionary<string, string> Pretty = new Dictionary<string, string> { { "su", "Su" }, { "mig", "MiG" }, { "yak", "Yak" }, { "tu", "Tu" }, { "jas", "JAS" }, { "jf", "JF" }, { "av", "AV" } };
    public static readonly string[] DocExt = { ".txt", ".md", ".pdf", ".doc", ".docx", ".url", ".htm", ".html", ".rtf", ".lnk" };

    public static readonly string[] RunExt = { ".exe", ".dll", ".bat", ".cmd", ".com", ".scr", ".msi", ".ps1", ".vbs", ".js", ".jar", ".lnk" };

    public static string KnownFamily(string unit)
    {
        unit = unit.ToLowerInvariant();
        for (int i = 0; i < Map.GetLength(0); i++) if (Regex.IsMatch(unit, Map[i, 0])) return Map[i, 1];
        return null;
    }
    // 표에 없는 기체: su_57 -> Su-57, ussr_t_90m -> T-90M, 그래도 모르면 유닛 이름 그대로
    public static string Family(string unit)
    {
        string k = KnownFamily(unit); if (k != null) return k;
        var p = unit.ToLowerInvariant().Split('_').Where(x => x != "").ToList();
        if (p.Count > 2 && Countries.Contains(p[0])) p.RemoveAt(0);
        if (p.Count >= 2 && char.IsDigit(p[1][0]))
        {
            string a; if (!Pretty.TryGetValue(p[0], out a)) a = p[0].Length <= 2 ? p[0].ToUpperInvariant() : char.ToUpperInvariant(p[0][0]) + p[0].Substring(1);
            return a + "-" + p[1].ToUpperInvariant();
        }
        return unit;
    }

    public static string CleanName(string s)
    {
        s = (s ?? "").Replace('+', '_').Replace(' ', '_').Replace("'", "").Replace("\"", "");
        s = new string(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        s = Regex.Replace(s, "_{2,}", "_").Trim('_', '-', '.');
        return s == "" ? "skin" : s;
    }
    static string Norm(string s) { return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
    public static string FolderName(string fam, string name, int famCount)
    {
        if (fam == null) return name;
        if (famCount == 1 && Norm(name).StartsWith(Norm(fam))) return name;   // 이름에 이미 기체가 들어 있음
        var m = Regex.Match(name, @"^[A-Za-z]{1,6}-?\d{1,4}[A-Za-z]*[_\-]+(.+)$");   // "F-15E_Hitman" -> "Hitman"
        if (m.Success) name = m.Groups[1].Value;
        return fam + "_" + name;
    }

    public class Part { public string SrcDir, Name, Family, Folder; public List<string> Blks = new List<string>(); }

    static bool SameDir(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
    static bool Under(string d, string parent) { return d.StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

    public static List<Part> Plan(string src, string baseName)
    {
        src = Path.GetFullPath(src).TrimEnd('\\');
        var parts = new List<Part>();
        // 모드 묶음 안에 UserSkins 폴더가 따로 있으면 그 안만 본다
        var us = Directory.GetDirectories(src, "UserSkins", System.IO.SearchOption.AllDirectories).FirstOrDefault();
        string scan = us ?? src;
        string[] skip = { "content", "usermissions", "missions", "levels", "sound", "config" };
        var blks = Directory.GetFiles(scan, "*.blk", System.IO.SearchOption.AllDirectories).Where(f =>
        {
            if (f.Substring(src.Length).Split('\\').Any(x => skip.Contains(x.ToLowerInvariant()))) return false;
            if (new FileInfo(f).Length > 2000000) return false;
            string txt = File.ReadAllText(f);
            if (HangarCore.MissionLine.IsMatch(txt)) return false;   // 격납고 모드 설정 파일
            if (KnownFamily(Path.GetFileNameWithoutExtension(f)) != null || txt.IndexOf("replace_tex", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            // 표에 없는 기체: 같은 폴더에 텍스처가 있고 임무 파일이 아니면 스킨으로 본다
            string dd = Path.GetDirectoryName(f);
            bool tex = Directory.GetFiles(dd, "*.dds").Length + Directory.GetFiles(dd, "*.tga").Length > 0;
            return tex && txt.IndexOf("mission", StringComparison.OrdinalIgnoreCase) < 0;
        }).ToList();
        var dirs = blks.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (dirs.Count == 0)
        {
            var tex = Directory.GetFiles(scan, "*", System.IO.SearchOption.AllDirectories).Where(f => { string e = Path.GetExtension(f).ToLowerInvariant(); return e == ".dds" || e == ".tga"; }).ToList();
            if (tex.Count == 0) return parts;
            string d = tex.GroupBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).First().Key;
            string fam = null;
            foreach (var t in tex)
            {
                string stem = Regex.Replace(Path.GetFileNameWithoutExtension(t).ToLowerInvariant(), @"_(c|n|ao|dmg|c_uhq|n_uhq|c_hq|n_hq)$", "");
                fam = KnownFamily(stem); if (fam != null) break;
            }
            string nm = CleanName(SameDir(d, src) ? baseName : Path.GetFileName(d));
            parts.Add(new Part { SrcDir = d, Name = nm, Family = fam, Folder = FolderName(fam, nm, 1) });
            return parts;
        }
        foreach (var d in dirs.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            string nm = CleanName(SameDir(d, src) ? baseName : Path.GetFileName(d));
            var groups = blks.Where(b => SameDir(Path.GetDirectoryName(b), d)).GroupBy(b => Family(Path.GetFileNameWithoutExtension(b))).ToList();
            foreach (var g in groups)
                parts.Add(new Part { SrcDir = d, Name = nm, Family = g.Key, Blks = g.ToList(), Folder = FolderName(g.Key, nm, groups.Count) });
        }
        // 다른 스킨 폴더끼리 이름이 같아지면 번호
        foreach (var g in parts.GroupBy(p => p.Folder, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            int i = 1; foreach (var p in g) { if (i > 1) p.Folder += "_" + i; i++; }
        }
        return parts;
    }

    // replace = 같은 이름 폴더가 있으면 휴지통으로 보내고 바꿈, 아니면 "_2" 같은 새 이름
    public static void Install(List<Part> parts, string userSkins, bool replace)
    {
        Directory.CreateDirectory(userSkins);
        var first = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // 원본 파일 -> 처음 복사한 곳 (하드 링크 원본)
        var allDirs = parts.Select(p => p.SrcDir).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var moves = new List<KeyValuePair<string, string>>();
        try
        {
            foreach (var p in parts)
            {
                string dst = Path.Combine(userSkins, p.Folder);
                if (Directory.Exists(dst))
                {
                    if (replace) FileSystem.DeleteDirectory(dst, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    else { int i = 2; while (Directory.Exists(dst + "_" + i) || moves.Any(m => SameDir(m.Value, dst + "_" + i))) i++; dst += "_" + i; p.Folder = Path.GetFileName(dst); }
                }
                string stage = dst + ".tmp_install";
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
                Directory.CreateDirectory(stage);
                moves.Add(new KeyValuePair<string, string>(stage, dst));
                foreach (var f in Directory.GetFiles(p.SrcDir, "*", System.IO.SearchOption.AllDirectories))
                {
                    string fd = Path.GetDirectoryName(f);
                    if (allDirs.Any(o => !SameDir(o, p.SrcDir) && Under(o, p.SrcDir) && (SameDir(fd, o) || Under(fd, o)))) continue;   // 안에 들어 있는 다른 스킨
                    bool atRoot = SameDir(fd, p.SrcDir);
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (atRoot && ext == ".blk" && p.Blks.Count > 0 && !p.Blks.Contains(f, StringComparer.OrdinalIgnoreCase)) continue;   // 다른 기체 blk
                    if (atRoot && DocExt.Contains(ext)) continue;   // 설명서
                    if (RunExt.Contains(ext)) continue;   // 스킨에 필요 없는 실행 파일은 넣지 않는다
                    string t = Path.Combine(stage, f.Substring(p.SrcDir.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(t));
                    string src0;
                    if (ext != ".blk" && first.TryGetValue(f, out src0) && CreateHardLink(t, src0, IntPtr.Zero)) continue;
                    File.Copy(f, t, true);
                    if (ext != ".blk" && !first.ContainsKey(f)) first[f] = t;
                }
            }
            foreach (var m in moves) Directory.Move(m.Key, m.Value);
        }
        catch
        {
            foreach (var m in moves) try { if (Directory.Exists(m.Key)) Directory.Delete(m.Key, true); } catch { }
            throw;
        }
    }

    public static List<SkinEntry> Load(string userSkins)
    {
        var res = new List<SkinEntry>();
        if (!Directory.Exists(userSkins)) return res;
        foreach (var d in Directory.GetDirectories(userSkins))
        {
            string n = Path.GetFileName(d);
            if (n.StartsWith("_") || n.EndsWith(".tmp_install") || n.EndsWith(".tmp_rename")) continue;
            var e = new SkinEntry { Name = n, Dir = d };
            try
            {
                foreach (var b in Directory.GetFiles(d, "*.blk", System.IO.SearchOption.AllDirectories))
                {
                    string u = Path.GetFileNameWithoutExtension(b);
                    if (!e.Units.Contains(u)) e.Units.Add(u);
                    string f = Family(u); if (!e.Fams.Contains(f)) e.Fams.Add(f);
                }
            }
            catch { }
            res.Add(e);
        }
        return res.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // 점검용: --skin-test <zip|폴더> <가짜 UserSkins> <결과.txt> [go]
    public static void Test(string input, string userSkins, string outTxt, bool go)
    {
        var sb = new StringBuilder();
        string tmp = null, src = input, baseName = Path.GetFileName(input.TrimEnd('\\'));
        try
        {
            if (File.Exists(input))
            {
                baseName = Path.GetFileNameWithoutExtension(input);
                tmp = Path.Combine(Path.GetTempPath(), "wtsel_skintest_" + DateTime.Now.Ticks);
                try { ZipFile.ExtractToDirectory(input, tmp, Encoding.GetEncoding(936)); }
                catch { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); ZipFile.ExtractToDirectory(input, tmp, Encoding.Default); }
                src = tmp;
            }
            var parts = Plan(src, baseName);
            foreach (var p in parts) sb.AppendLine(p.Folder + "  <- " + (p.SrcDir.Length > src.Length ? p.SrcDir.Substring(src.Length + 1) : "(맨 위)") + "  [" + string.Join(",", p.Blks.Select(Path.GetFileNameWithoutExtension)) + "]");
            if (parts.Count == 0) sb.AppendLine("찾지 못함");
            if (go && parts.Count > 0)
            {
                Install(parts, userSkins, false);
                foreach (var p in parts) sb.AppendLine("설치 " + p.Folder + " 파일 " + Directory.GetFiles(Path.Combine(userSkins, p.Folder), "*", System.IO.SearchOption.AllDirectories).Length);
            }
        }
        catch (Exception ex) { sb.AppendLine("오류 " + ex); }
        finally { if (tmp != null) try { Directory.Delete(tmp, true); } catch { } }
        File.WriteAllText(outTxt, sb.ToString(), new UTF8Encoding(false));
    }
}

// ======================= 화면 부품 =======================
static class Gfx
{
    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    public static void Fill(Graphics g, Color c, RectangleF r, float rad)
    {
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        g.SmoothingMode = sm;
    }
    // 작은 꼬리표. x = 왼쪽 끝 (alignRight 면 오른쪽 끝), yc = 세로 가운데. 너비를 돌려준다
    public static int Pill(Graphics g, string text, Font f, Color bg, Color fg, int x, int yc, float sc, bool alignRight)
    {
        var sz = TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding);
        int w = sz.Width + (int)(16 * sc), h = sz.Height + (int)(6 * sc);
        if (alignRight) x -= w;
        var r = new Rectangle(x, yc - h / 2, w, h);
        Fill(g, bg, r, h / 2f);
        TextRenderer.DrawText(g, text, f, r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        return w;
    }
    public static Font IconFont(float size)
    {
        foreach (var n in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
        {
            var f = new Font(n, size);
            if (f.Name == n) return f;
            f.Dispose();
        }
        return new Font("맑은 고딕", size);
    }
}

// 왼쪽 메뉴 한 줄
class NavItem : Control
{
    public string Glyph; public bool Selected; bool hover; readonly float sc; readonly Font iconFont;
    int S(int v) { return (int)(v * sc + 0.5f); }
    public NavItem(string text, string glyph, float sc)
    {
        this.sc = sc; Text = text; Glyph = glyph;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top; Height = S(46); Cursor = Cursors.Hand;
        Font = new Font("맑은 고딕", 10.5f); iconFont = Gfx.IconFont(13f);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var r = new Rectangle(S(10), S(3), Width - S(20), Height - S(6));
        if (Selected) Gfx.Fill(g, MainForm.CNavSel, r, S(7));
        else if (hover) Gfx.Fill(g, MainForm.CHover, r, S(7));
        if (Selected) Gfx.Fill(g, MainForm.CAccent, new Rectangle(r.X, r.Y + S(10), S(3), r.Height - S(20)), S(2));
        Color fg = Selected ? MainForm.CAccentText : (hover ? MainForm.CFg : MainForm.CSub);
        TextRenderer.DrawText(g, Glyph, iconFont, new Rectangle(r.X + S(14), r.Y, S(24), r.Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(r.X + S(48), r.Y, r.Width - S(52), r.Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

// 오른쪽 위 제목 + 꼬리표
class Header : Control
{
    public string Pill; public Color PillBg, PillFg; readonly float sc;
    public Header(float sc)
    {
        this.sc = sc;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Font = new Font("맑은 고딕", 14f, FontStyle.Bold); Height = (int)(40 * sc); ForeColor = MainForm.CFg; BackColor = MainForm.CBg;
    }
    public void Set(string text, string pill, Color bg, Color fg) { Text = text; Pill = pill; PillBg = bg; PillFg = fg; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var sz = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        int maxW = Width - (Pill != null ? (int)(110 * sc) : 0);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Math.Max(10, maxW), Height), ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        if (Pill != null)
            using (var pf = new Font("맑은 고딕", 9.5f))
                Gfx.Pill(g, Pill, pf, PillBg, PillFg, Math.Min(sz.Width, maxW) + (int)(12 * sc), Height / 2, sc, false);
    }
}

// 아래 상태줄: 1줄 = 항목들 (이름 흐리게 + 값), 2줄 = 안내
class StatusPanel : Control
{
    public List<string[]> Items = new List<string[]>(); public string Line2 = ""; public Color Line2Color = MainForm.CSub; readonly float sc;
    readonly Font small = new Font("맑은 고딕", 9.5f), val = new Font("맑은 고딕", 10f, FontStyle.Bold);
    public StatusPanel(float sc)
    {
        this.sc = sc;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int x = 0, y1 = 0, h1 = Height / 2, gap = (int)(22 * sc);
        foreach (var it in Items)
        {
            var a = TextRenderer.MeasureText(g, it[0], small, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, it[0], small, new Rectangle(x, y1, a.Width + 2, h1), MainForm.CMuted, TextFormatFlags.Bottom | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            x += a.Width + (int)(7 * sc);
            Color c = it.Length > 2 && it[2] == "warn" ? MainForm.CWarn : MainForm.CFg;
            var b = TextRenderer.MeasureText(g, it[1], val, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int w = Math.Min(b.Width + 2, Math.Max(20, Width - x));
            TextRenderer.DrawText(g, it[1], val, new Rectangle(x, y1, w, h1), c, TextFormatFlags.Bottom | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            x += w + gap;
        }
        TextRenderer.DrawText(g, Line2, small, new Rectangle(0, h1 + (int)(4 * sc), Width, h1 - (int)(4 * sc)), Line2Color, TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

// 크기 슬라이더 (정해진 값들 사이에서 고름)
class StepSlider : Control
{
    public int[] Steps; int idx; bool drag; readonly float sc;
    public event EventHandler Changed, Committed;
    int S(int v) { return (int)(v * sc + 0.5f); }
    public StepSlider(int[] steps, float sc)
    {
        Steps = steps; this.sc = sc;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Height = S(34); TabStop = true; Cursor = Cursors.Hand; BackColor = MainForm.CBg;
    }
    public int Index
    {
        get { return idx; }
        set { int v = Math.Max(0, Math.Min(Steps.Length - 1, value)); if (v == idx) return; idx = v; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
    }
    public int Value { get { return Steps[idx]; } }
    public void SetNearest(int v) { int best = 0; for (int i = 0; i < Steps.Length; i++) if (Math.Abs(Steps[i] - v) < Math.Abs(Steps[best] - v)) best = i; Index = best; }
    int Pad { get { return S(10); } }
    int XOf(int i) { return Pad + (Width - 2 * Pad) * i / Math.Max(1, Steps.Length - 1); }
    void SetFromX(int x) { int best = 0; for (int i = 0; i < Steps.Length; i++) if (Math.Abs(XOf(i) - x) < Math.Abs(XOf(best) - x)) best = i; Index = best; }
    protected override void OnMouseDown(MouseEventArgs e) { if (!Enabled || e.Button != MouseButtons.Left) return; drag = true; Focus(); SetFromX(e.X); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFromX(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (drag) { drag = false; if (Committed != null) Committed(this, EventArgs.Empty); } base.OnMouseUp(e); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)) { Index += e.KeyCode == Keys.Left ? -1 : 1; if (Committed != null) Committed(this, EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        int y = Height / 2, th = S(4), x = XOf(idx);
        Color on = Enabled ? MainForm.CAccent : MainForm.COff;
        Gfx.Fill(g, MainForm.COff, new Rectangle(Pad, y - th / 2, Width - 2 * Pad, th), th / 2f);
        Gfx.Fill(g, on, new Rectangle(Pad, y - th / 2, Math.Max(th, x - Pad), th), th / 2f);
        int r = S(9);
        using (var b = new SolidBrush(Enabled ? MainForm.CAccent : MainForm.CMuted)) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        using (var b = new SolidBrush(BackColor)) g.FillEllipse(b, x - r / 3, y - r / 3, 2 * (r / 3), 2 * (r / 3));
    }
}

// 목록: 특정 위치 클릭을 기본 동작(줄 고르기) 전에 가로챌 수 있게
static class DarkTheme
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string idList);
    // 스크롤 막대를 어둡게 (윈도우 10 1809 이상)
    public static void Apply(Control c) { c.HandleCreated += delegate { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } }; }
}

class DarkList : ListBox
{
    public DarkList() { DarkTheme.Apply(this); }
    int wheel;
    // 깜빡임 막기: 한 줄을 안 보이는 곳에 다 그린 다음 한 번에 옮긴다
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
        var r = new Rectangle(0, 0, e.Bounds.Width, e.Bounds.Height);   // 글자(TextRenderer)는 옮긴 좌표를 모르므로 (0,0) 에 그린다
        using (var buf = BufferedGraphicsManager.Current.Allocate(e.Graphics, r))
        {
            using (var b = new SolidBrush(BackColor)) buf.Graphics.FillRectangle(b, r);
            base.OnDrawItem(new DrawItemEventArgs(buf.Graphics, e.Font, r, e.Index, e.State, e.ForeColor, e.BackColor));
            IntPtr to = e.Graphics.GetHdc(), from = buf.Graphics.GetHdc();
            try { BitBlt(to, e.Bounds.X, e.Bounds.Y, r.Width, r.Height, from, 0, 0, 0xCC0020); }
            finally { buf.Graphics.ReleaseHdc(from); e.Graphics.ReleaseHdc(to); }
        }
    }
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int op);    public Func<int, int, bool> Intercept;   // (줄 번호, x) -> true 면 기본 동작 안 함
    protected override void WndProc(ref Message m)
    {
        if ((m.Msg == 0x201 || m.Msg == 0x203) && Intercept != null)
        {
            int x = (short)(m.LParam.ToInt64() & 0xFFFF), y = (short)((m.LParam.ToInt64() >> 16) & 0xFFFF);
            int i = IndexFromPoint(x, y);
            if (i >= 0 && GetItemRectangle(i).Contains(x, y) && Intercept(i, x)) { Focus(); return; }
        }
        if (m.Msg == 0x14 && DrawMode != DrawMode.Normal)   // 배경 지우기: 줄이 있는 곳은 건너뛴다
        {
            int bottom = Items.Count == 0 ? 0 : Math.Max(0, GetItemRectangle(Items.Count - 1).Bottom);
            if (bottom < ClientSize.Height) using (var g = Graphics.FromHdc(m.WParam)) using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, bottom, ClientSize.Width, ClientSize.Height - bottom);
            m.Result = (IntPtr)1; return;
        }
        if (m.Msg == 0x20A && ItemHeight >= 120 && Items.Count > 0)   // 줄이 큰 목록은 휠 한 칸에 한 줄씩
        {
            wheel += (short)((m.WParam.ToInt64() >> 16) & 0xFFFF); int n = wheel / 120; wheel -= n * 120;
            if (n != 0) { int to = Math.Max(0, Math.Min(Items.Count - 1, TopIndex - n)); if (to != TopIndex) TopIndex = to; }
            return;
        }
        base.WndProc(ref m);
    }
}

class DarkMenuColors : ProfessionalColorTable
{
    public override Color MenuItemSelected { get { return MainForm.CSel; } }
    public override Color MenuItemSelectedGradientBegin { get { return MainForm.CSel; } }
    public override Color MenuItemSelectedGradientEnd { get { return MainForm.CSel; } }
    public override Color MenuItemBorder { get { return MainForm.CSel; } }
    public override Color MenuBorder { get { return MainForm.CLine; } }
    public override Color ToolStripDropDownBackground { get { return MainForm.CField; } }
    public override Color ImageMarginGradientBegin { get { return MainForm.CField; } }
    public override Color ImageMarginGradientMiddle { get { return MainForm.CField; } }
    public override Color ImageMarginGradientEnd { get { return MainForm.CField; } }
}

// ======================= 본 창 =======================
partial class MainForm : Form
{
    // ---- 색: WT HUD 설정 창과 같은 검정 + 초록 ----
    public static readonly Color CBg = Color.FromArgb(22, 25, 29), CPanel = Color.FromArgb(27, 32, 38), CLine = Color.FromArgb(42, 47, 54),
        CFg = Color.FromArgb(223, 227, 232), CSub = Color.FromArgb(154, 163, 173), CMuted = Color.FromArgb(111, 120, 130),
        CAccent = Color.FromArgb(60, 255, 110), CAccentText = Color.FromArgb(127, 227, 154), CField = Color.FromArgb(30, 35, 41),
        CHover = Color.FromArgb(32, 38, 45), CSel = Color.FromArgb(36, 46, 60), COff = Color.FromArgb(58, 65, 74), CWarn = Color.FromArgb(255, 170, 70),
        CNav = Color.FromArgb(18, 21, 25), CNavSel = Color.FromArgb(28, 52, 37), CDark = Color.FromArgb(11, 42, 20), CPillOff = Color.FromArgb(44, 50, 58);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    readonly string root, hangarBackup, soundRoot, soundBackup, settingsPath;
    readonly string defHangars, defSounds, defKill;   // 기본 보관 폴더
    string gameDir, hangarsDir, soundsDir;            // 톱니바퀴 설정 창에서 바꿀 수 있음 (settings.txt)
    string folderWarn;
    readonly float sc;
    public static bool NoActivate;
    protected override bool ShowWithoutActivation { get { return NoActivate || StartHidden; } }

    NavItem[] navs; Panel[] pages; int curPage = -1;
    StatusPanel status; Button applyBtn; Timer timer;
    readonly Font smallFont = new Font("맑은 고딕", 9f);

    // 격납고
    DarkList hList; Header hHead; Label hInfo; PictureBox hPic; Button hChooseBtn, hDelBtn, hOpenBtn;
    Hangar hChosen;   // 적용할 격납고 (null = 아직 모름)
    // 사운드
    DarkList sList; Header sHead; Label sInfo; Button sToggleBtn, sDelBtn, sOpenBtn; bool sPending;
    readonly SoundMod stockItem = new SoundMod { Name = Lang.T("게임 기본 소리 (모드 없음)", "Game default sound (no mod)"), Stock = true };
    // 격추음
    DarkList kList; StepSlider kVol; Label kVolLbl; CheckBox kMuteCm; bool loadingKill;
    static readonly int[] VolSteps = { 2, 3, 4, 5, 6, 8, 10, 12, 18, 25, 30, 35, 40, 50, 60, 65, 70, 75, 80, 90, 100, 120, 150, 200 };
    System.Media.SoundPlayer player;
    // 미리듣기 크기를 게임에 맞추는 값. 기준: 이벤트 -10dB + GUI 버스 -10dB(= 전체 -20dB) 일 때 0.28 이 게임과 맞았다.
    // 추가한 소리는 이벤트 +10dB 라서 전체 0dB -> 2.8 (1 을 넘으면 부드럽게 눌려서 아주 크게는 못 들려 준다)
    // 원래 격추음(워썬더/팩)은 전체 -20dB 그대로 -> 0.28
    // 2026-12-18: 격추음을 인터페이스 묶음(-10dB)을 건너뛰어 마스터로 보내서 전체 +10dB -> 8.9 (크기 12 정도부터 미리듣기는 더 못 커진다)
    // 2026-12-18 사용자 요청으로 크기 조절을 없앰: 게임에는 항상 파일 원래 크기(100), 미리듣기도 파일 그대로
    // 미리듣기: 게임(크기 0.08, 마스터 직행 +10dB) = 예전 미리듣기 크기 2 (파일 x 0.178) 라고 사용자가 확인.
    //  추가한 소리 = 파일 x 0.178, 원래 격추음(전체 -20dB) = 그보다 30dB 작게 -> 파일 x 0.07 (같은 기준으로 계산, 직접 확인 안 함)
    const double PreviewAdded = 0.178, PreviewOrig = 0.07;

    // 테두리 없는 창: 그림자, 작업 표시줄 클릭으로 최소화
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; cp.Style |= 0x20000; return cp; }
    }
    // 창 가장자리(안쪽 6px)를 잡으면 크기 조절
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x24)   // 전체화면 크기: 작업 표시줄은 가리지 않는다
        {
            var sr = Screen.FromHandle(m.HWnd); var wk = sr.WorkingArea;
            Marshal.WriteInt32(m.LParam, 8, wk.Width); Marshal.WriteInt32(m.LParam, 12, wk.Height);
            Marshal.WriteInt32(m.LParam, 16, wk.X - sr.Bounds.X); Marshal.WriteInt32(m.LParam, 20, wk.Y - sr.Bounds.Y);
        }
        if (m.Msg == 0x84 && WindowState == FormWindowState.Normal)
        {
            var pt = PointToClient(new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
            int e = S(6);
            bool l = pt.X < e, r = pt.X >= ClientSize.Width - e, t = pt.Y < e, b = pt.Y >= ClientSize.Height - e;
            if (t && l) m.Result = (IntPtr)13; else if (t && r) m.Result = (IntPtr)14; else if (b && l) m.Result = (IntPtr)16; else if (b && r) m.Result = (IntPtr)17;
            else if (l) m.Result = (IntPtr)10; else if (r) m.Result = (IntPtr)11; else if (t) m.Result = (IntPtr)12; else if (b) m.Result = (IntPtr)15;
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pn = new Pen(CLine)) e.Graphics.DrawRectangle(pn, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); PaintFullBtn(); Invalidate(); }
    // 전체화면: 제목줄 단추, F11, 제목줄 두 번 누르기. Esc = 돌아가기
    Button fullBtn; readonly ToolTip fullTip = new ToolTip();
    void ToggleFull() { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
    void PaintFullBtn()
    {
        if (fullBtn == null || WindowState == FormWindowState.Minimized) return;
        bool on = WindowState == FormWindowState.Maximized; fullBtn.Text = on ? "\uE73F" : "\uE740"; fullTip.SetToolTip(fullBtn, on ? Lang.T("원래 크기로 (F11 또는 Esc)", "Restore size (F11 or Esc)") : Lang.T("전체화면 (F11)", "Full screen (F11)"));
    }
    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        if (k == Keys.F11 || (k == Keys.Escape && WindowState == FormWindowState.Maximized)) { ToggleFull(); return true; }
        return base.ProcessCmdKey(ref m, k);
    }
    void DragWindow(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
    }
    Button TitleBtn(string text, Action a, bool close)
    {
        var b = new Button { Text = text, Dock = DockStyle.Right, Width = S(46), FlatStyle = FlatStyle.Flat, ForeColor = CSub, BackColor = CBg, Font = new Font("맑은 고딕", 11f), TabStop = false };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = close ? Color.FromArgb(196, 43, 28) : CHover;
        b.FlatAppearance.MouseDownBackColor = close ? Color.FromArgb(150, 30, 20) : CSel;
        b.Click += delegate { a(); };
        return b;
    }

    int S(int v) { return (int)(v * sc + 0.5f); }

    public MainForm()
    {
        root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        string hangarRoot = Path.Combine(root, "격납고");
        defHangars = Path.Combine(hangarRoot, "hangars"); hangarBackup = Path.Combine(hangarRoot, "backup");
        soundRoot = Path.Combine(root, "사운드");
        defSounds = Path.Combine(soundRoot, "sounds"); soundBackup = Path.Combine(soundRoot, "backup");
        defKill = Path.Combine(soundRoot, "격추음 후보");
        settingsPath = Path.Combine(root, "settings.txt");
        // 직접 지정한 보관 폴더 (없거나 만들 수 없으면 기본 폴더)
        var bad = new List<string>();
        hangarsDir = UseFolder(ReadSetting("hangarsDir"), defHangars, Lang.T("격납고 보관 폴더", "Hangar folder"), bad);
        soundsDir = UseFolder(ReadSetting("soundsDir"), defSounds, Lang.T("사운드팩 보관 폴더", "Sound pack folder"), bad);
        string kd = UseFolder(ReadSetting("killDir"), defKill, Lang.T("격추음 폴더", "Kill sound folder"), bad);
        SoundCore.KillDirOverride = SamePath(kd, defKill) ? null : kd;
        if (bad.Count > 0) folderWarn = Lang.T("설정한 폴더를 열 수 없어서 기본 폴더를 씁니다:\n\n", "These folders can't be opened, so the default ones are used:\n\n") + string.Join("\n", bad) + Lang.T("\n\n오른쪽 위 톱니바퀴에서 다시 고를 수 있습니다.", "\n\nYou can choose them again with the gear button at the top right.");
        foreach (var d in new[] { hangarsDir, hangarBackup, soundsDir, soundBackup, SoundCore.KillDir(soundRoot) }) Directory.CreateDirectory(d);
        using (var g = CreateGraphics()) sc = g.DpiX / 96f;

        Text = Lang.T("워썬더 모드 매니저", "War Thunder Mod Manager");
        Font = new Font("맑은 고딕", 10f);
        FormBorderStyle = FormBorderStyle.None;
        BackColor = CBg; ForeColor = CFg;
        Padding = new Padding(1);
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        // 위 제목줄: 끌어서 옮기기 · 더블클릭 = 최대화/되돌리기 · ─ ✕
        var titleBar = new Panel { Dock = DockStyle.Top, Height = S(42), BackColor = CBg };
        var titleLbl = new Label { Text = Text, Dock = DockStyle.Fill, ForeColor = CFg, Font = new Font("맑은 고딕", 11f), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(12), 0, 0, 0) };
        var dot = new Panel { Dock = DockStyle.Left, Width = S(4), BackColor = CAccent };
        MouseEventHandler drag = delegate (object s, MouseEventArgs e) { DragWindow(e); };
        titleBar.MouseDown += drag; titleLbl.MouseDown += drag;
        EventHandler maxToggle = delegate { ToggleFull(); };
        titleLbl.DoubleClick += maxToggle; titleBar.DoubleClick += maxToggle;
        titleBar.Controls.Add(titleLbl);
        titleBar.Controls.Add(dot);
        var gear = TitleBtn("\uE713", delegate { Safe(ShowFolderSettings); }, false);
        gear.Font = new Font("Segoe MDL2 Assets", 11f);
        new ToolTip().SetToolTip(gear, Lang.T("설정", "Settings"));
        titleBar.Controls.Add(gear);
        titleBar.Controls.Add(TitleBtn("─", delegate { WindowState = FormWindowState.Minimized; }, false));
        fullBtn = TitleBtn("", ToggleFull, false); fullBtn.Font = new Font("Segoe MDL2 Assets", 11f); PaintFullBtn(); titleBar.Controls.Add(fullBtn);
        titleBar.Controls.Add(TitleBtn("✕", Close, true));
        var titleLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = CLine };
        var wa = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new Size(Math.Min(S(1707), wa.Width * 95 / 100), Math.Min(S(1086), wa.Height * 95 / 100));   // 2026-12-21 사용자가 직접 맞춘 크기 (화면보다 크지 않게)
        MinimumSize = new Size(S(860), S(560));
        StartPosition = FormStartPosition.Manual;   // 항상 주 모니터 가운데에 띄움
        Location = new Point(wa.X + Math.Max(0, (wa.Width - Width) / 2), wa.Y + Math.Max(0, (wa.Height - Height) / 2));

        // 왼쪽 메뉴
        var nav = new Panel { Dock = DockStyle.Left, Width = S(176), BackColor = CNav, Padding = new Padding(0, S(12), 0, S(10)) };
        navs = new[] { new NavItem(Lang.T("격납고", "Hangar"), "\uE80F", sc), new NavItem(Lang.T("사운드팩", "Sound Packs"), "\uE767", sc), new NavItem(Lang.T("격추음", "Kill Sound"), "\uE945", sc), new NavItem(Lang.T("스킨", "Skins"), "\uE790", sc), new NavItem(Lang.T("새 스킨 알림", "Skin Alerts"), "\uEA8F", sc) };
        for (int i = navs.Length - 1; i >= 0; i--) { int k = i; navs[i].BackColor = CNav; navs[i].Click += delegate { ShowPage(k); }; nav.Controls.Add(navs[i]); }
        var help = new NavItem(Lang.T("사용법", "Help"), "\uE897", sc) { Dock = DockStyle.Bottom, BackColor = CNav };
        help.Click += delegate { ShowHelp(); };
        var gameBtn = new NavItem(Lang.T("게임 폴더", "Game Folder"), "\uE8B7", sc) { Dock = DockStyle.Bottom, BackColor = CNav };
        gameBtn.Click += delegate { if (gameDir != null) Process.Start("explorer.exe", "\"" + gameDir + "\""); };
        nav.Controls.Add(gameBtn); nav.Controls.Add(help);
        var navLine = new Panel { Dock = DockStyle.Left, Width = 1, BackColor = CLine };

        // 아래 상태줄 + [적용]
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = S(64), BackColor = CPanel, Padding = new Padding(S(20), S(12), S(14), S(12)) };
        applyBtn = Btn(Lang.T("적용", "Apply"), ApplyAll, S(150));
        applyBtn.Dock = DockStyle.Right; applyBtn.Font = new Font("맑은 고딕", 11.5f, FontStyle.Bold);
        MakePrimary(applyBtn);
        status = new StatusPanel(sc) { Dock = DockStyle.Fill, BackColor = CPanel };
        var gapP = new Panel { Dock = DockStyle.Right, Width = S(14), BackColor = CPanel };
        bottom.Controls.Add(status); bottom.Controls.Add(gapP); bottom.Controls.Add(applyBtn);
        var bottomLine = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = CLine };

        var content = new Panel { Dock = DockStyle.Fill, BackColor = CBg };
        pages = new Panel[] { BuildHangarPage(), BuildSoundPage(), BuildKillPage(), BuildSkinPage(), BuildAlertPage() };
        HookDrop(this); HookDrop(content);
        foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; content.Controls.Add(p); }

        Controls.Add(content);
        Controls.Add(navLine);
        Controls.Add(nav);
        Controls.Add(bottomLine);
        Controls.Add(bottom);
        Controls.Add(titleLine);
        Controls.Add(titleBar);

        timer = new Timer { Interval = 2000 };
        timer.Tick += delegate { if (Visible) try { UpdateStatus(); } catch { } };
        Load += delegate
        {
            if (!FindGameDir()) { Close(); return; }
            if (folderWarn != null && !NoActivate && !StartHidden) BeginInvoke((Action)delegate { MessageBox.Show(this, folderWarn, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); });
            RefreshHangars(null);
            RefreshSounds(null);
            LoadKillList();
            RefreshSkins(null);
            ShowPage(LoadLastPage());
            UpdateStatus();
            if (!NoActivate && !StartHidden) BeginInvoke((Action)OfferImportExisting);
            InitAlert();
            timer.Start();
        };
        Shown += delegate { if (StartHidden) Hide(); };
        FormClosing += delegate (object s, FormClosingEventArgs e)
        {
            try { if (player != null) player.Stop(); } catch { }
            if (!NoActivate && curPage >= 0) try { File.WriteAllText(Path.Combine(root, "ui.txt"), "page=" + curPage + "\r\n", new UTF8Encoding(false)); } catch { }
            if (HideInsteadOfClose(e.CloseReason)) { e.Cancel = true; return; }
            DisposeAlert();
        };
    }

    int LoadLastPage()
    {
        try { foreach (var l in File.ReadAllLines(Path.Combine(root, "ui.txt"))) { int v; if (l.StartsWith("page=") && int.TryParse(l.Substring(5), out v) && v >= 0 && v < 5) return v; } } catch { }
        return 0;
    }

    public void ShowPage(int i)
    {
        if (i < 0 || i >= pages.Length) return;
        if (i != curPage) ReadAll();
        curPage = i;
        for (int j = 0; j < pages.Length; j++) { pages[j].Visible = j == i; navs[j].Selected = j == i; navs[j].Invalidate(); }
        Control lst = i == 0 ? hList : i == 1 ? sList : i == 2 ? kList : i == 3 ? skList : bigView ? (Control)grid : pList;
        if (!NoActivate) lst.Focus();
    }

    // ---------- 공통 부품 ----------
    Button Btn(string text, Action a, int w)
    {
        var b = new Button { Text = text, Size = new Size(w, S(38)), Margin = new Padding(0, 0, S(8), S(6)), FlatStyle = FlatStyle.Flat, BackColor = CBg, ForeColor = CFg, Cursor = Cursors.Hand, Font = new Font("맑은 고딕", 10f) };
        if (Lang.En) b.Width = Math.Max(w, TextRenderer.MeasureText(text, b.Font).Width + S(18));   // 영어는 글이 길어서
        b.FlatAppearance.BorderColor = COff; b.FlatAppearance.MouseOverBackColor = CHover; b.FlatAppearance.MouseDownBackColor = CSel;
        b.Click += delegate { Safe(a); };
        return b;
    }
    void MakePrimary(Button b)
    {
        b.BackColor = CAccent; b.ForeColor = CDark;
        b.FlatAppearance.BorderColor = CAccent; b.FlatAppearance.MouseOverBackColor = Color.FromArgb(120, 255, 155); b.FlatAppearance.MouseDownBackColor = Color.FromArgb(40, 200, 85);
    }
    void Safe(Action a)
    {
        try { a(); }
        catch (Exception ex) { Cursor = Cursors.Default; MessageBox.Show(this, Lang.T("오류가 났습니다:\n\n", "An error occurred:\n\n") + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    DarkList NewList(int itemH)
    {
        return new DarkList { Dock = DockStyle.Fill, Font = new Font("맑은 고딕", 11f), IntegralHeight = false, BorderStyle = BorderStyle.None,
            BackColor = CPanel, ForeColor = CFg, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = itemH };
    }
    // 목록 아래 "+ 추가" 줄
    Button AddRow(string text, Action<Control> onClick)
    {
        var b = new Button { Text = text, Dock = DockStyle.Bottom, Height = S(48), FlatStyle = FlatStyle.Flat, BackColor = CPanel, ForeColor = CAccentText, TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(S(14), 0, 0, 0), Cursor = Cursors.Hand, Font = new Font("맑은 고딕", 10.5f) };
        b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = CHover; b.FlatAppearance.MouseDownBackColor = CSel;
        b.Click += delegate { onClick(b); };
        return b;
    }
    void ShowAddMenu(Control anchor, Action zip, Action folder)
    {
        var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = CField, ForeColor = CFg, Font = new Font("맑은 고딕", 10.5f), ShowImageMargin = false };
        m.Items.Add(Lang.T("zip 파일에서 추가", "Add from a zip file"), null, delegate { Safe(zip); });
        m.Items.Add(Lang.T("압축을 푼 폴더에서 추가", "Add from an extracted folder"), null, delegate { Safe(folder); });
        foreach (ToolStripItem it in m.Items) { it.ForeColor = CFg; it.Padding = new Padding(S(8), S(7), S(8), S(7)); }
        m.Show(anchor, new Point(S(8), -m.PreferredSize.Height));
    }
    static Panel LineV(DockStyle dock) { return new Panel { Dock = dock, Width = 1, BackColor = CLine }; }
    static Panel LineH(DockStyle dock) { return new Panel { Dock = dock, Height = 1, BackColor = CLine }; }
    TableLayoutPanel DetailTable(int rows)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows, Padding = new Padding(S(24), S(18), S(24), S(16)), BackColor = CBg };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    // ---------- 게임 폴더 ----------
    bool FindGameDir()
    {
        Func<string, string> read = delegate (string p)
        {
            if (File.Exists(p)) foreach (var l in File.ReadAllLines(p, Encoding.UTF8)) if (l.StartsWith("gameDir=")) return l.Substring(8).Trim();
            return null;
        };
        Func<string, bool> ok = delegate (string d) { return !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "config.blk")); };
        gameDir = read(settingsPath);
        string parent = Path.GetDirectoryName(root) ?? root;
        if (!ok(gameDir)) gameDir = read(Path.Combine(parent, "워썬더 사운드 선택기", "settings.txt"));
        if (!ok(gameDir)) gameDir = read(Path.Combine(parent, "워썬더 격납고 선택기", "settings.txt"));
        if (!ok(gameDir)) gameDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WarThunder");
        while (!ok(gameDir))
        {
            using (var fb = new FolderBrowserDialog { Description = Lang.T("워썬더 설치 폴더(config.blk 파일이 있는 폴더)를 골라 주세요.", "Choose your War Thunder folder (the one that contains config.blk).") })
            {
                if (fb.ShowDialog(this) != DialogResult.OK) return false;
                gameDir = fb.SelectedPath;
            }
        }
        SaveSettings();
        return true;
    }

    // ---------- settings.txt (gameDir=, 직접 지정한 보관 폴더) ----------
    string ReadSetting(string key)
    {
        try
        {
            if (File.Exists(settingsPath))
                foreach (var l0 in File.ReadAllLines(settingsPath, Encoding.UTF8))
                {
                    string l = l0.TrimStart((char)0xFEFF);
                    if (l.StartsWith(key + "=")) { string v = l.Substring(key.Length + 1).Trim(); return v == "" ? null : v; }
                }
        }
        catch { }
        return null;
    }
    static string UseFolder(string want, string def, string title, List<string> bad)
    {
        if (string.IsNullOrEmpty(want)) return def;
        try { Directory.CreateDirectory(want); return Path.GetFullPath(want).TrimEnd('\\'); }
        catch { bad.Add("  • " + title + ": " + want); return def; }
    }
    static bool SamePath(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
    void SaveSettings()
    {
        var sb = new StringBuilder("gameDir=" + gameDir + "\r\nlang=" + (wantEn ? "en" : "ko") + "\r\n");
        if (!SamePath(hangarsDir, defHangars)) sb.Append("hangarsDir=" + hangarsDir + "\r\n");
        if (!SamePath(soundsDir, defSounds)) sb.Append("soundsDir=" + soundsDir + "\r\n");
        string kd = SoundCore.KillDir(soundRoot);
        if (!SamePath(kd, defKill)) sb.Append("killDir=" + kd + "\r\n");
        File.WriteAllText(settingsPath, sb.ToString(), new UTF8Encoding(false));
    }

    // ---------- 톱니바퀴: 폴더 설정 창 ----------
    class FolderRow
    {
        public string Title, Desc, Old, Cur, Def, What;   // Def == null: 게임 폴더 (기본값 없음)
        public TextBox Box; public Label State;
    }
    FolderRow[] folderRows;
    bool wantEn = Lang.En, pickEn;   // 저장할 언어 / 설정 창에서 고르고 있는 언어
    public static string RestartArgs = "--restart";
    // 언어를 저장하고 프로그램을 다시 켠다 (화면 글을 처음부터 새로 만들어야 해서)
    public void SwitchLang(bool en)
    {
        wantEn = en; SaveSettings(); if (en == Lang.En) return;
        if (downloading != null || ready.Count > 0)
        {
            MessageBox.Show(this, Lang.T("스킨을 받는 중이라 지금은 다시 켜지 않았어요.\n언어는 다음에 켤 때 바뀝니다.", "A skin is still being downloaded, so the program was not restarted.\nThe language will change the next time you start it."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (viewer != null) viewer.Close();
        Process.Start(Application.ExecutablePath, RestartArgs); ExitApp();
    }
    public static DialogResult? AutoAnswer;   // 점검용 (--folders-test): 옮길지 묻지 않고 이 답을 씀
    public static string LastFolderReport;
    // 점검용: 설정 창의 새 폴더를 정하고 [저장]을 누른 것처럼
    public string TestSaveFolders(string game, string hangars, string sounds, string kill)
    {
        using (var f = MakeFolderForm())
        {
            if (game != "-") folderRows[0].Cur = game;
            if (hangars != "-") folderRows[1].Cur = hangars;
            if (sounds != "-") folderRows[2].Cur = sounds;
            if (kill != "-") folderRows[3].Cur = kill;
            bool ok = SaveFolderSettings(f);
            return (ok ? "saved" : "cancelled") + "\n" + LastFolderReport + "\nhangars=" + hList.Items.Count + " sounds=" + sList.Items.Count + " kill=" + kList.Items.Count;
        }
    }

    void ShowFolderSettings()
    {
        try { if (player != null) player.Stop(); } catch { }
        using (var f = MakeFolderForm()) f.ShowDialog(this);
    }

    public Form MakeFolderForm()
    {
        folderRows = new[]
        {
            new FolderRow { Title = Lang.T("워썬더 게임 폴더", "War Thunder game folder"), Desc = Lang.T("워썬더가 설치된 폴더 (config.blk 파일이 있는 곳)", "Where War Thunder is installed (contains config.blk)"), Old = gameDir, Def = null },
            new FolderRow { Title = Lang.T("격납고 보관 폴더", "Hangar folder"), Desc = Lang.T("[+ 격납고 추가]로 넣은 격납고들이 저장되는 곳", "Where hangars added with [+ Add hangar] are kept"), Old = hangarsDir, Def = defHangars, What = Lang.T("격납고", "hangars") },
            new FolderRow { Title = Lang.T("사운드팩 보관 폴더", "Sound pack folder"), Desc = Lang.T("[+ 사운드팩 추가]로 넣은 사운드팩들이 저장되는 곳", "Where sound packs added with [+ Add sound pack] are kept"), Old = soundsDir, Def = defSounds, What = Lang.T("사운드팩", "sound packs") },
            new FolderRow { Title = Lang.T("격추음 폴더", "Kill sound folder"), Desc = Lang.T("격추음 wav 파일들이 들어 있는 곳", "Where the kill sound wav files are"), Old = SoundCore.KillDir(soundRoot), Def = defKill, What = Lang.T("격추음 파일", "kill sound files") },
        };
        foreach (var r in folderRows) r.Cur = r.Old;

        int W = S(700), pad = S(24), rowH = S(100), top = S(43) + S(14);
        var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterParent, BackColor = CBg, ForeColor = CFg, Font = new Font("맑은 고딕", 10f),
            ShowInTaskbar = false, KeyPreview = true, Text = Lang.T("설정", "Settings") };
        f.ClientSize = new Size(W, top + S(58) + rowH * folderRows.Length + S(4) + S(64));
        f.Paint += delegate (object s, PaintEventArgs e) { using (var pn = new Pen(CLine)) e.Graphics.DrawRectangle(pn, 0, 0, f.ClientSize.Width - 1, f.ClientSize.Height - 1); };
        f.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) f.Close(); };

        // 제목줄
        var tb = new Panel { Location = new Point(1, 1), Size = new Size(W - 2, S(42)), BackColor = CBg };
        var tdot = new Panel { Dock = DockStyle.Left, Width = S(4), BackColor = CAccent };
        var tl = new Label { Text = "\uE713", Dock = DockStyle.Left, Width = S(40), Font = new Font("Segoe MDL2 Assets", 11f), ForeColor = CAccentText, TextAlign = ContentAlignment.MiddleCenter };
        var tt = new Label { Text = Lang.T("설정", "Settings"), Dock = DockStyle.Fill, Font = new Font("맑은 고딕", 11f), ForeColor = CFg, TextAlign = ContentAlignment.MiddleLeft };
        MouseEventHandler drag = delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };
        tb.MouseDown += drag; tt.MouseDown += drag; tl.MouseDown += drag;
        tb.Controls.Add(tt); tb.Controls.Add(tl); tb.Controls.Add(tdot);
        tb.Controls.Add(TitleBtn("✕", f.Close, true));
        f.Controls.Add(tb);
        f.Controls.Add(new Panel { Location = new Point(1, S(43)), Size = new Size(W - 2, 1), BackColor = CLine });

        int btnH = S(32), y = top;
        // 언어: 고르고 [저장]을 누르면 프로그램이 다시 켜진다
        pickEn = wantEn;
        var lt = new Label { Text = "언어 / Language", Location = new Point(pad, y + S(6)), AutoSize = true, Font = new Font("맑은 고딕", 10.5f, FontStyle.Bold), ForeColor = CFg };
        var ln = new Label { AutoSize = true, Font = smallFont, ForeColor = CWarn }; Button[] lb = null;
        Action paintLang = delegate
        {
            for (int i = 0; i < 2; i++) { bool on = (i == 1) == pickEn; lb[i].BackColor = on ? CNavSel : CBg; lb[i].ForeColor = on ? CAccentText : CSub; lb[i].FlatAppearance.BorderColor = on ? CAccent : COff; }
            ln.Text = pickEn == Lang.En ? "" : pickEn ? "Press Save to restart in English" : "저장을 누르면 한국어로 다시 켜집니다";
        };
        lb = new[] { Btn("한국어", delegate { pickEn = false; paintLang(); }, S(86)), Btn("English", delegate { pickEn = true; paintLang(); }, S(86)) };
        for (int i = 0; i < 2; i++) { lb[i].Size = new Size(lb[i].Width, btnH); lb[i].Margin = Padding.Empty; lb[i].Location = new Point(pad + S(150) + i * S(92), y); f.Controls.Add(lb[i]); }
        ln.Location = new Point(pad + S(150) + 2 * S(92) + S(8), y + S(7)); f.Controls.Add(lt); f.Controls.Add(ln); paintLang();
        y += S(58);
        foreach (var r0 in folderRows)
        {
            var r = r0;
            var title = new Label { Text = r.Title, Location = new Point(pad, y), AutoSize = true, Font = new Font("맑은 고딕", 10.5f, FontStyle.Bold), ForeColor = CFg };
            r.State = new Label { AutoSize = true, Font = smallFont, ForeColor = CMuted };
            var desc = new Label { Text = r.Desc, Location = new Point(pad, y + S(25)), AutoSize = true, Font = smallFont, ForeColor = CSub };
            int bx = W - pad;
            var bDef = r.Def == null ? null : Btn(Lang.T("기본값", "Default"), delegate { r.Cur = r.Def; UpdateFolderRow(r); }, S(76));
            var bOpen = Btn(Lang.T("열기", "Open"), delegate { if (Directory.Exists(r.Cur)) Process.Start("explorer.exe", "\"" + r.Cur + "\""); }, S(64));
            var bPick = Btn(Lang.T("바꾸기", "Change"), delegate { PickFolder(f, r); }, S(80));
            foreach (var b in new[] { bDef, bOpen, bPick })
            {
                if (b == null) continue;
                b.Size = new Size(b.Width, btnH); b.Margin = Padding.Empty;
                bx -= b.Width; b.Location = new Point(bx, y + S(50)); bx -= S(6);
                f.Controls.Add(b);
            }
            r.Box = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, BackColor = CField, ForeColor = CFg, Font = new Font("맑은 고딕", 10f), TabStop = false,
                Location = new Point(pad, y + S(50) + S(3)), Width = bx - S(4) - pad };
            f.Controls.Add(title); f.Controls.Add(r.State); f.Controls.Add(desc); f.Controls.Add(r.Box);
            r.State.Location = new Point(pad + title.PreferredWidth + S(8), y + S(3));
            UpdateFolderRow(r);
            y += rowH;
        }

        // 아래: [저장] [취소]
        var bottom = new Panel { Location = new Point(1, f.ClientSize.Height - S(64) - 1), Size = new Size(W - 2, S(64)), BackColor = CPanel };
        f.Controls.Add(new Panel { Location = new Point(1, bottom.Top - 1), Size = new Size(W - 2, 1), BackColor = CLine });
        var note = new Label { Text = Lang.T("보관 폴더를 바꾸면 들어 있던 것을 새 폴더로 옮길지 물어봅니다.", "If you change a folder, you will be asked whether to move its contents."), AutoSize = true, Font = smallFont, ForeColor = CMuted, Location = new Point(pad, S(23)) };
        var cancel = Btn(Lang.T("취소", "Cancel"), f.Close, S(90));
        var save = Btn(Lang.T("저장", "Save"), delegate { if (!SaveFolderSettings(f)) return; f.Close(); if (pickEn != wantEn) BeginInvoke((Action)delegate { Safe(delegate { SwitchLang(pickEn); }); }); }, S(110));
        MakePrimary(save); save.Font = new Font("맑은 고딕", 10.5f, FontStyle.Bold);
        cancel.Location = new Point(bottom.Width - S(14) - cancel.Width, S(13));
        save.Location = new Point(cancel.Left - S(8) - save.Width, S(13));
        bottom.Controls.Add(note); bottom.Controls.Add(save); bottom.Controls.Add(cancel);
        f.Controls.Add(bottom);
        f.CancelButton = cancel; f.ActiveControl = save;
        return f;
    }

    void UpdateFolderRow(FolderRow r)
    {
        r.Box.Text = r.Cur ?? "";
        r.Box.Select(0, 0);
        bool changed = !SamePath(r.Cur, r.Old);
        if (changed) { r.State.Text = Lang.T("바뀜 (저장을 눌러야 적용)", "Changed (press Save to apply)"); r.State.ForeColor = CWarn; }
        else if (r.Def == null) { r.State.Text = ""; }
        else if (SamePath(r.Cur, r.Def)) { r.State.Text = Lang.T("기본 위치", "Default location"); r.State.ForeColor = CMuted; }
        else { r.State.Text = Lang.T("직접 지정", "Custom"); r.State.ForeColor = CAccentText; }
    }

    void PickFolder(Form owner, FolderRow r)
    {
        using (var fb = new FolderBrowserDialog { Description = r.Title + Lang.T("를 골라 주세요.", ": choose a folder.") + (r.Def == null ? Lang.T("\n(config.blk 파일이 있는 워썬더 설치 폴더)", "\n(the War Thunder folder that contains config.blk)") : ""), ShowNewFolderButton = r.Def != null })
        {
            if (Directory.Exists(r.Cur)) fb.SelectedPath = r.Cur;
            if (fb.ShowDialog(owner) != DialogResult.OK) return;
            string p = fb.SelectedPath.TrimEnd('\\');
            if (r.Def == null)
            {
                if (!File.Exists(Path.Combine(p, "config.blk")))
                {
                    MessageBox.Show(owner, Lang.T("이 폴더에는 config.blk 파일이 없습니다.\n워썬더가 설치된 폴더를 골라 주세요.\n\n", "There is no config.blk in this folder.\nChoose the folder where War Thunder is installed.\n\n") + p, Lang.T("설정", "Settings"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            else
            {
                if (p.Length <= 3) { MessageBox.Show(owner, Lang.T("드라이브 맨 위(", "The top of a drive (") + p + Lang.T(")는 고를 수 없습니다. 그 안에 폴더를 하나 만들어서 골라 주세요.", ") can't be used. Create a folder inside it and choose that."), Lang.T("설정", "Settings"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                foreach (var o in folderRows)
                {
                    if (o == r) continue;
                    if (SamePath(o.Cur, p) || (o.Def != null && (IsInside(p, o.Cur) || IsInside(o.Cur, p))))
                    {
                        MessageBox.Show(owner, "'" + o.Title + Lang.T("'와 같거나 겹치는 폴더입니다. 다른 폴더를 골라 주세요.\n\n", "' is the same as, or overlaps, this folder. Choose another one.\n\n") + p, Lang.T("설정", "Settings"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
                if (folderRows[0].Cur != null && IsInside(p, folderRows[0].Cur))
                {
                    MessageBox.Show(owner, Lang.T("워썬더 게임 폴더 안은 고를 수 없습니다 (게임 업데이트 때 지워질 수 있음). 다른 폴더를 골라 주세요.", "Folders inside the War Thunder folder can't be used (a game update could delete them). Choose another one."), Lang.T("설정", "Settings"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            r.Cur = p;
            UpdateFolderRow(r);
        }
    }
    // a 가 b 안(또는 같음)에 있는지
    static bool IsInside(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        string fa = Path.GetFullPath(a).TrimEnd('\\') + "\\", fb = Path.GetFullPath(b).TrimEnd('\\') + "\\";
        return fa.StartsWith(fb, StringComparison.OrdinalIgnoreCase);
    }

    bool SaveFolderSettings(Form owner)
    {
        var report = new List<string>();
        // 1) 옮길지 먼저 모두 물어본다 (취소하면 아무것도 바꾸지 않음)
        var moveIt = new bool[folderRows.Length];
        for (int i = 1; i < folderRows.Length; i++)
        {
            var r = folderRows[i];
            if (SamePath(r.Cur, r.Old) || !Directory.Exists(r.Old)) continue;
            int n = Directory.EnumerateFileSystemEntries(r.Old).Count(x => !IsInside(r.Cur, x));
            if (n == 0) continue;
            var a = AutoAnswer.HasValue ? AutoAnswer.Value : MessageBox.Show(owner, r.Title + Lang.T("를 바꿉니다.\n\n지금 폴더: ", " will change.\n\nCurrent folder: ") + r.Old + Lang.T("\n새 폴더: ", "\nNew folder: ") + r.Cur + Lang.T("\n\n지금 폴더에 들어 있는 ", "\n\nMove what is in the current folder (") + r.What + Lang.T(" 등 ", ", items: ") + n + Lang.T("개를 새 폴더로 옮길까요?\n\n", ") to the new folder?\n\n") +
                Lang.T("  예 - 새 폴더로 옮기기 (추천)\n  아니요 - 옮기지 않기 (지금 폴더에 그대로 남고, 모드 매니저에는 새 폴더에 있는 것만 나옵니다)", "  Yes - move them (recommended)\n  No - don't move them (they stay where they are, and only what is in the new folder is listed)"),
                Lang.T("설정", "Settings"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (a == DialogResult.Cancel) return false;
            moveIt[i] = a == DialogResult.Yes;
        }
        Cursor.Current = Cursors.WaitCursor;
        // 2) 새 폴더 만들고 옮기기
        for (int i = 1; i < folderRows.Length; i++)
        {
            var r = folderRows[i];
            if (SamePath(r.Cur, r.Old)) continue;
            Directory.CreateDirectory(r.Cur);
            string line = "• " + r.Title + " → " + r.Cur;
            if (moveIt[i])
            {
                int ok = 0, skip = 0, fail = 0;
                foreach (var src in Directory.GetFileSystemEntries(r.Old))
                {
                    if (IsInside(r.Cur, src)) continue;
                    string dst = Path.Combine(r.Cur, Path.GetFileName(src));
                    if (File.Exists(dst) || Directory.Exists(dst)) { skip++; continue; }
                    try
                    {
                        if (Directory.Exists(src)) FileSystem.MoveDirectory(src, dst);
                        else FileSystem.MoveFile(src, dst);
                        ok++;
                    }
                    catch { fail++; }
                }
                line += "\n    " + ok + Lang.T("개 옮김", " moved") + (skip > 0 ? Lang.T(", 새 폴더에 같은 이름이 있어 ", ", ") + skip + Lang.T("개는 그대로 둠", " left in place (same name already in the new folder)") : "") + (fail > 0 ? ", " + fail + Lang.T("개는 옮기지 못함 (사용 중일 수 있음)", " could not be moved (may be in use)") : "");
            }
            report.Add(line);
        }
        if (!SamePath(folderRows[0].Cur, folderRows[0].Old)) report.Insert(0, Lang.T("• 워썬더 게임 폴더 → ", "• War Thunder game folder → ") + folderRows[0].Cur);
        // 3) 적용
        gameDir = folderRows[0].Cur;
        hangarsDir = folderRows[1].Cur;
        soundsDir = folderRows[2].Cur;
        SoundCore.KillDirOverride = SamePath(folderRows[3].Cur, defKill) ? null : folderRows[3].Cur;
        SaveSettings();
        Cursor.Current = Cursors.Default;
        RefreshHangars(null);
        RefreshSounds(null);
        LoadKillList();
        UpdateStatus();
        LastFolderReport = string.Join("\n", report);
        if (report.Count > 0 && !AutoAnswer.HasValue)
            MessageBox.Show(owner, Lang.T("폴더 설정을 저장했습니다.\n\n", "Folder settings saved.\n\n") + string.Join("\n", report), Lang.T("설정", "Settings"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        return true;
    }

    static bool GameRunning() { return Process.GetProcessesByName("aces").Length > 0; }
    string ModDir { get { return Path.Combine(gameDir, "sound", "mod"); } }

    // =================================================================
    // 격납고 화면
    // =================================================================
    Panel BuildHangarPage()
    {
        var page = new Panel { BackColor = CBg };
        var left = new Panel { Dock = DockStyle.Left, Width = S(310), BackColor = CPanel };
        hList = NewList(S(48));
        hList.DrawItem += DrawHangarItem;
        hList.SelectedIndexChanged += delegate { ShowHangar(); };
        hList.DoubleClick += delegate { ChooseHangar(hList.SelectedItem as Hangar); };
        hList.Intercept = delegate (int i, int x) { if (x < S(46)) { hList.SelectedIndex = i; ChooseHangar(hList.Items[i] as Hangar); return true; } return false; };
        var add = AddRow(Lang.T("+   격납고 추가", "+   Add hangar"), delegate (Control c) { ShowAddMenu(c, AddHangarZip, AddHangarFolder); });
        left.Controls.Add(hList); left.Controls.Add(LineH(DockStyle.Bottom)); left.Controls.Add(add);

        var t = DetailTable(4);
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        hHead = new Header(sc) { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0) };
        hInfo = new Label { AutoSize = true, ForeColor = CSub, Margin = new Padding(0, S(6), 0, S(14)) };
        hPic = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = CField, Margin = new Padding(0) };
        hPic.Paint += delegate (object s, PaintEventArgs e)
        {
            if (hPic.Image != null) return;
            TextRenderer.DrawText(e.Graphics, Lang.T("미리보기 사진 없음\n(격납고 폴더에 preview.jpg 를 넣으면 여기 나옵니다)", "No preview picture\n(put a preview.jpg in the hangar's folder to show one)"), Font, hPic.ClientRectangle, CMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };
        var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, S(14), 0, 0) };
        hChooseBtn = Btn(Lang.T("이 격납고로 고르기", "Choose this hangar"), delegate { ChooseHangar(hList.SelectedItem as Hangar); }, S(180));
        hOpenBtn = Btn(Lang.T("폴더 열기", "Open folder"), OpenHangarFolder, S(110));
        hDelBtn = Btn(Lang.T("목록에서 삭제", "Remove from list"), RemoveHangar, S(130));
        btns.Controls.Add(hChooseBtn); btns.Controls.Add(hOpenBtn); btns.Controls.Add(hDelBtn);
        t.Controls.Add(hHead, 0, 0); t.Controls.Add(hInfo, 0, 1); t.Controls.Add(hPic, 0, 2); t.Controls.Add(btns, 0, 3);
        t.Resize += delegate { hInfo.MaximumSize = new Size(Math.Max(S(200), t.ClientSize.Width - S(52)), 0); };

        page.Controls.Add(t); page.Controls.Add(LineV(DockStyle.Left)); page.Controls.Add(left);
        return page;
    }

    static bool SameHangar(Hangar a, Hangar b)
    {
        if (a == null || b == null) return false;
        if (a.Stock || b.Stock) return a.Stock && b.Stock;
        return string.Equals(a.Dir, b.Dir, StringComparison.OrdinalIgnoreCase);
    }

    void DrawHangarItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var h = (Hangar)hList.Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0, chosen = SameHangar(hChosen, h);
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(sel ? CSel : CPanel)) g.FillRectangle(bg, e.Bounds);
        int d = S(18), cx = e.Bounds.X + S(16), cy = e.Bounds.Y + (e.Bounds.Height - d) / 2;
        using (var pn = new Pen(chosen ? CAccent : CMuted, Math.Max(1f, S(2) * 0.8f))) g.DrawEllipse(pn, cx, cy, d, d);
        if (chosen) using (var b = new SolidBrush(CAccent)) g.FillEllipse(b, cx + S(5), cy + S(5), d - S(10), d - S(10));
        int tx = cx + d + S(14), right = e.Bounds.Right - S(12);
        if (h.Current) right -= Gfx.Pill(g, Lang.T("사용 중", "In use"), smallFont, CNavSel, CAccentText, right, e.Bounds.Y + e.Bounds.Height / 2, sc, true) + S(8);
        TextRenderer.DrawText(g, h.Name, hList.Font, new Rectangle(tx, e.Bounds.Y, Math.Max(10, right - tx), e.Bounds.Height), chosen ? CAccentText : CFg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (h.Stock) using (var pn = new Pen(CLine)) g.DrawLine(pn, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    void RefreshHangars(string selectDir)
    {
        var hs = HangarCore.LoadHangars(hangarsDir, gameDir);
        var keep = hChosen; int keepSel = hList.SelectedIndex;
        hChosen = null;
        hList.BeginUpdate(); hList.Items.Clear();
        int sel = -1;
        for (int i = 0; i < hs.Count; i++)
        {
            hList.Items.Add(hs[i]);
            if (keep != null && SameHangar(keep, hs[i])) hChosen = hs[i];
            if (selectDir != null && string.Equals(hs[i].Dir, selectDir, StringComparison.OrdinalIgnoreCase)) sel = i;
        }
        if (hChosen == null) hChosen = hs.FirstOrDefault(x => x.Current);
        hList.EndUpdate();
        if (sel < 0 && keepSel >= 0 && keepSel < hList.Items.Count && selectDir == null && keep != null) sel = keepSel;
        if (sel < 0 && hChosen != null) sel = hList.Items.IndexOf(hChosen);
        hList.SelectedIndex = sel >= 0 ? sel : 0;
        ShowHangar();
    }

    bool HangarDirty()
    {
        if (hChosen == null) return false;
        return HangarCore.Norm(hChosen.Stock ? "" : hChosen.Blk) != HangarCore.Norm(HangarCore.CurrentBlk(gameDir));
    }

    void ShowHangar()
    {
        var h = hList.SelectedItem as Hangar;
        if (hPic.Image != null) { var old = hPic.Image; hPic.Image = null; old.Dispose(); }
        hPic.Invalidate();
        if (h == null) { hHead.Set("", null, CBg, CFg); hInfo.Text = ""; return; }
        bool chosen = SameHangar(hChosen, h);
        if (h.Current) hHead.Set(h.Name, Lang.T("사용 중", "In use"), CNavSel, CAccentText);
        else if (chosen) hHead.Set(h.Name, Lang.T("적용 대기", "Not applied yet"), Color.FromArgb(70, 50, 20), CWarn);
        else hHead.Set(h.Name, null, CBg, CFg);
        if (h.Stock) hInfo.Text = Lang.T("모드 없이 게임 원래 격납고를 씁니다.\n설치된 모드 파일은 그대로 두고 설정만 되돌립니다.", "Uses the game's own hangar, without a mod.\nInstalled mod files stay; only the setting goes back.");
        else
        {
            string fdir = Path.Combine(h.Dir, "files");
            var files = Directory.Exists(fdir) ? Directory.GetFiles(fdir, "*", System.IO.SearchOption.AllDirectories) : new string[0];
            long size = files.Sum(f => new FileInfo(f).Length);
            hInfo.Text = Lang.T("설정 파일  ", "Config file  ") + h.Blk + Lang.T("\n파일 ", "\nFiles: ") + files.Length + Lang.T("개 · ", "  ·  ") + (size / 1048576.0).ToString("0.0") + " MB";
            foreach (var e in HangarCore.ImgExt)
            {
                string p = Path.Combine(h.Dir, "preview" + e);
                if (File.Exists(p)) { using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read)) hPic.Image = Image.FromStream(fs); break; }
            }
        }
        hChooseBtn.Enabled = !chosen; hChooseBtn.Text = chosen ? Lang.T("고른 격납고", "Chosen") : Lang.T("이 격납고로 고르기", "Choose this hangar");
        hDelBtn.Enabled = !h.Stock; hOpenBtn.Enabled = !h.Stock;
    }

    void ChooseHangar(Hangar h)
    {
        if (h == null) return;
        hChosen = h;
        hList.Invalidate(); ShowHangar(); UpdateStatus();
    }

    void OpenHangarFolder()
    {
        var h = hList.SelectedItem as Hangar;
        Process.Start("explorer.exe", "\"" + (h != null && !h.Stock ? h.Dir : hangarsDir) + "\"");
    }

    void RemoveHangar()
    {
        var h = hList.SelectedItem as Hangar;
        if (h == null || h.Stock) return;
        if (MessageBox.Show(this, "'" + h.Name + Lang.T("' 을(를) 목록에서 지울까요?\n\n보관함의 이 격납고 폴더가 휴지통으로 갑니다.\n(게임 폴더에 이미 깔린 파일은 그대로 둡니다.)", "' - remove it from the list?\n\nIts folder goes to the Recycle Bin.\n(Files already installed in the game folder stay.)"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (SameHangar(hChosen, h)) hChosen = null;
        FileSystem.DeleteDirectory(h.Dir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        RefreshHangars(null);
        UpdateStatus();
    }

    void AddHangarZip()
    {
        string zip;
        using (var od = new OpenFileDialog { Title = Lang.T("격납고 모드 zip 파일 고르기", "Choose a hangar mod zip file"), Filter = Lang.T("zip 압축 파일 (*.zip)|*.zip", "Zip files (*.zip)|*.zip") })
        {
            if (od.ShowDialog(this) != DialogResult.OK) return;
            zip = od.FileName;
        }
        string tmp = Path.Combine(hangarsDir, "_tmp_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Cursor = Cursors.WaitCursor;
        try
        {
            try { ZipFile.ExtractToDirectory(zip, tmp, Encoding.GetEncoding(936)); }   // 중국 모드: 이름이 GBK
            catch
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                ZipFile.ExtractToDirectory(zip, tmp, Encoding.Default);
            }
            Cursor = Cursors.Default;
            AddHangarFrom(tmp, Path.GetFileNameWithoutExtension(zip));
        }
        finally
        {
            Cursor = Cursors.Default;
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
        }
    }

    void AddHangarFolder()
    {
        using (var fb = new FolderBrowserDialog { Description = Lang.T("압축을 푼 격납고 모드 폴더를 골라 주세요.", "Choose the extracted hangar mod folder.") })
        {
            if (fb.ShowDialog(this) != DialogResult.OK) return;
            AddHangarFrom(fb.SelectedPath, Path.GetFileName(fb.SelectedPath));
        }
    }

    void AddHangarFrom(string src, string defName)
    {
        src = Path.GetFullPath(src).TrimEnd('\\');
        var cands = HangarCore.FindHangarBlks(src);
        if (cands.Count == 0)
        {
            MessageBox.Show(this, Lang.T("이 안에서 격납고 설정 파일을 찾지 못했습니다.\n(hangarMission 줄이 들어 있는 .blk 파일이 있어야 합니다)\n\n격납고 모드가 맞는지, rar/7z 파일이라면 먼저 압축을 풀고 '폴더에서 추가'를 써 보세요.", "No hangar config file was found in it.\n(It needs a .blk file with a hangarMission line.)\n\nCheck that this is a hangar mod. For rar/7z files, extract them first and use 'Add from an extracted folder'."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        int pick = 0;
        if (cands.Count > 1)
        {
            pick = Pick(Lang.T("격납고 설정 파일이 여러 개 있습니다. 쓸 파일을 골라 주세요.", "There is more than one hangar config file. Choose the one to use."), cands.Select(c => c.Key.Substring(src.Length + 1)).ToList());
            if (pick < 0) return;
        }
        string blk = cands[pick].Key;
        string rootDir = HangarCore.FindRoot(src, blk, cands[pick].Value);
        string blkRel = blk.Substring(rootDir.Length + 1).Replace('\\', '/');

        string name = Microsoft.VisualBasic.Interaction.InputBox(Lang.T("목록에 보일 격납고 이름을 정해 주세요.", "Enter a name for this hangar in the list."), Lang.T("격납고 추가", "Add hangar"), defName);
        if (string.IsNullOrWhiteSpace(name)) return;
        string folder = new string(name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        string dest = Path.Combine(hangarsDir, folder);
        for (int i = 2; Directory.Exists(dest); i++) dest = Path.Combine(hangarsDir, folder + " (" + i + ")");

        Cursor = Cursors.WaitCursor;
        int n = 0; string preview = null;
        try
        {
            string fdir = Path.Combine(dest, "files");
            foreach (var f in Directory.GetFiles(rootDir, "*", System.IO.SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                bool atRoot = string.Equals(Path.GetDirectoryName(f), rootDir, StringComparison.OrdinalIgnoreCase);
                if (atRoot && HangarCore.DocExt.Contains(ext)) continue;                                   // 설명서
                if (atRoot && HangarCore.ImgExt.Contains(ext)) { if (preview == null) preview = f; continue; } // 미리보기 사진
                string t = Path.Combine(fdir, f.Substring(rootDir.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(t));
                File.Copy(f, t, true);
                n++;
            }
            if (preview != null) File.Copy(preview, Path.Combine(dest, "preview" + Path.GetExtension(preview).ToLowerInvariant()), true);
            File.WriteAllText(Path.Combine(dest, "hangar.txt"), "name=" + name.Trim() + "\r\nblk=" + blkRel + "\r\n", new UTF8Encoding(false));
        }
        finally { Cursor = Cursors.Default; }
        RefreshHangars(dest);
        if (MessageBox.Show(this, "'" + name.Trim() + Lang.T("' 격납고를 목록에 추가했습니다. (파일 ", "' was added to the hangar list. (files: ") + n + Lang.T("개)\n설정 파일: ", ")\nConfig file: ") + blkRel + Lang.T("\n\n이 격납고로 골라 둘까요? (아래 [적용]을 누르면 게임에 들어갑니다)", "\n\nChoose this hangar now? (Press [Apply] below to put it in the game.)"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            ChooseHangar(hList.SelectedItem as Hangar);
    }

    // =================================================================
    // 스킨 화면: UserSkins 목록 + zip 끌어다 놓기로 기체별 폴더에 설치
    // =================================================================
    DarkList skList; Header skHead; Label skInfo; TextBox skFilter; Button skOpenBtn, skRenBtn, skDelBtn;
    List<SkinEntry> skAll = new List<SkinEntry>();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
    string UserSkinsDir { get { return Path.Combine(gameDir, "UserSkins"); } }

    void HookDrop(Control c)
    {
        c.AllowDrop = true;
        c.DragEnter += delegate (object s, DragEventArgs e) { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
        c.DragDrop += delegate (object s, DragEventArgs e)
        {
            var fs = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (fs == null || fs.Length == 0) return;
            BeginInvoke((Action)delegate { Safe(delegate { ShowPage(3); InstallSkins(fs); }); });
        };
    }

    Panel BuildSkinPage()
    {
        var page = new Panel { BackColor = CBg };
        var left = new Panel { Dock = DockStyle.Left, Width = S(310), BackColor = CPanel };
        skList = NewList(S(44));
        skList.DrawItem += DrawSkinItem;
        skList.SelectedIndexChanged += delegate { ShowSkin(); };
        skList.DoubleClick += delegate { OpenSkinFolder(); };
        var fw = new Panel { Dock = DockStyle.Top, Height = S(48), BackColor = CPanel, Padding = new Padding(S(10), S(10), S(10), S(6)) };
        skFilter = new TextBox { Dock = DockStyle.Fill, BackColor = CField, ForeColor = CFg, BorderStyle = BorderStyle.FixedSingle, Font = new Font("맑은 고딕", 10.5f) };
        skFilter.HandleCreated += delegate { SendMessage(skFilter.Handle, 0x1501, (IntPtr)1, Lang.T("검색 (이름 / 기체)", "Search (name / vehicle)")); };
        skFilter.TextChanged += delegate { FillSkinList(null); };
        fw.Controls.Add(skFilter);
        var add = AddRow(Lang.T("+   스킨 추가", "+   Add skin"), delegate (Control c) { ShowAddMenu(c, AddSkinZip, AddSkinFolder); });
        left.Controls.Add(skList); left.Controls.Add(fw); left.Controls.Add(LineH(DockStyle.Bottom)); left.Controls.Add(add);

        var t = DetailTable(4);
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        skHead = new Header(sc) { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0) };
        skInfo = new Label { AutoSize = true, ForeColor = CSub, Margin = new Padding(0, S(6), 0, S(14)) };
        var drop = new Panel { Dock = DockStyle.Fill, BackColor = CField, Margin = new Padding(0), Cursor = Cursors.Hand };
        drop.Paint += delegate (object s, PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(S(10), S(10), drop.Width - S(21), drop.Height - S(21));
            using (var pn = new Pen(COff, Math.Max(1f, S(2) * 0.8f)) { DashStyle = DashStyle.Dash }) using (var p = Gfx.Round(r, S(10))) g.DrawPath(pn, p);
            int ch = drop.Height / 2;
            using (var f = Gfx.IconFont(26f)) TextRenderer.DrawText(g, "\uE896", f, new Rectangle(0, ch - S(70), drop.Width, S(50)), CAccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using (var f = new Font("맑은 고딕", 12f, FontStyle.Bold)) TextRenderer.DrawText(g, Lang.T("스킨 zip 파일을 여기에 끌어다 놓으세요", "Drop skin zip files here"), f, new Rectangle(0, ch - S(14), drop.Width, S(30)), CFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, Lang.T("기체별 폴더(예: F-15EX_이름, F-15IA_이름)로 나눠 UserSkins 에 넣습니다.\n여러 개를 한 번에 놓아도 되고, 누르면 파일을 고를 수 있습니다.", "Skins are sorted into one folder per vehicle (e.g. F-15EX_Name) in UserSkins.\nYou can drop several at once, or click to choose files."), smallFont,
                new Rectangle(S(20), ch + S(18), drop.Width - S(40), S(50)), CSub, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        };
        drop.Resize += delegate { drop.Invalidate(); };
        drop.Click += delegate { Safe(AddSkinZip); };
        HookDrop(drop); HookDrop(skList); HookDrop(page); HookDrop(t);
        var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, S(14), 0, 0) };
        skOpenBtn = Btn(Lang.T("폴더 열기", "Open folder"), OpenSkinFolder, S(110));
        skRenBtn = Btn(Lang.T("이름 바꾸기", "Rename"), RenameSkin, S(120));
        skDelBtn = Btn(Lang.T("삭제 (휴지통)", "Delete (Recycle Bin)"), RemoveSkin, S(130));
        btns.Controls.Add(skOpenBtn); btns.Controls.Add(skRenBtn); btns.Controls.Add(skDelBtn);
        t.Controls.Add(skHead, 0, 0); t.Controls.Add(skInfo, 0, 1); t.Controls.Add(drop, 0, 2); t.Controls.Add(btns, 0, 3);
        t.Resize += delegate { skInfo.MaximumSize = new Size(Math.Max(S(200), t.ClientSize.Width - S(52)), 0); };

        page.Controls.Add(t); page.Controls.Add(LineV(DockStyle.Left)); page.Controls.Add(left);
        return page;
    }

    void DrawSkinItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var s = (SkinEntry)skList.Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(sel ? CSel : CPanel)) g.FillRectangle(bg, e.Bounds);
        if (sel) using (var b = new SolidBrush(CAccent)) g.FillRectangle(b, e.Bounds.X, e.Bounds.Y + S(8), S(3), e.Bounds.Height - S(16));
        int tx = e.Bounds.X + S(16), right = e.Bounds.Right - S(10);
        if (s.Fams.Count > 0)
        {
            string pill = s.Fams[0] + (s.Fams.Count > 1 ? " +" + (s.Fams.Count - 1) : "");
            right -= Gfx.Pill(g, pill, smallFont, CPillOff, CSub, right, e.Bounds.Y + e.Bounds.Height / 2, sc, true) + S(8);
        }
        TextRenderer.DrawText(g, s.Name, skList.Font, new Rectangle(tx, e.Bounds.Y, Math.Max(10, right - tx), e.Bounds.Height), CFg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    void RefreshSkins(string selectDir)
    {
        skAll = SkinCore.Load(UserSkinsDir);
        FillSkinList(selectDir);
    }

    void FillSkinList(string selectDir)
    {
        var keep = selectDir ?? (skList.SelectedItem is SkinEntry ? ((SkinEntry)skList.SelectedItem).Dir : null);
        string q = skFilter.Text.Trim().ToLowerInvariant().Replace("-", "").Replace("_", "");
        skList.BeginUpdate(); skList.Items.Clear();
        int sel = -1;
        foreach (var s in skAll)
        {
            if (q != "")
            {
                string hay = (s.Name + " " + string.Join(" ", s.Fams) + " " + string.Join(" ", s.Units)).ToLowerInvariant().Replace("-", "").Replace("_", "");
                if (!hay.Contains(q)) continue;
            }
            skList.Items.Add(s);
            if (keep != null && string.Equals(s.Dir, keep, StringComparison.OrdinalIgnoreCase)) sel = skList.Items.Count - 1;
        }
        skList.EndUpdate();
        if (skList.Items.Count > 0) skList.SelectedIndex = sel >= 0 ? sel : 0;
        if (sel >= 0) skList.TopIndex = Math.Max(0, sel - 3);
        ShowSkin();
    }

    void ShowSkin()
    {
        var s = skList.SelectedItem as SkinEntry;
        bool has = s != null;
        skOpenBtn.Enabled = true; skRenBtn.Enabled = has; skDelBtn.Enabled = has;
        if (!has)
        {
            skHead.Set(Lang.T("스킨", "Skins"), skAll.Count + Lang.T("개", ""), CPillOff, CSub);
            skInfo.Text = Lang.T("게임 스킨 폴더: ", "Game skin folder: ") + UserSkinsDir;
            return;
        }
        skHead.Set(s.Name, s.Fams.Count > 0 ? string.Join(", ", s.Fams) : Lang.T("기체 모름", "Unknown vehicle"), s.Fams.Count > 0 ? CNavSel : Color.FromArgb(70, 50, 20), s.Fams.Count > 0 ? CAccentText : CWarn);
        int n = 0; long size = 0;
        try { foreach (var f in Directory.GetFiles(s.Dir, "*", System.IO.SearchOption.AllDirectories)) { n++; size += new FileInfo(f).Length; } } catch { }
        skInfo.Text = Lang.T("기체 파일  ", "Vehicle files  ") + (s.Units.Count > 0 ? string.Join(", ", s.Units.Select(u => u + ".blk")) : Lang.T("없음 (텍스처 이름이 맞는 모든 기체에 쓰일 수 있음)", "None (may apply to any vehicle with matching texture names)")) +
            Lang.T("\n파일 ", "\nFiles: ") + n + Lang.T("개 · ", "  ·  ") + (size / 1048576.0).ToString("0.0") + " MB" +
            Lang.T("\n게임 도색 화면 '사용자 도색' 목록에 이 이름으로 나옵니다.", "\nIt appears under this name in the game's list of user skins.");
    }

    void OpenSkinFolder()
    {
        var s = skList.SelectedItem as SkinEntry;
        Directory.CreateDirectory(UserSkinsDir);
        Process.Start("explorer.exe", "\"" + (s != null ? s.Dir : UserSkinsDir) + "\"");
    }

    void RenameSkin()
    {
        var s = skList.SelectedItem as SkinEntry;
        if (s == null) return;
        string nm = Microsoft.VisualBasic.Interaction.InputBox(Lang.T("새 이름 (게임 목록에 보이는 이름 = 폴더 이름)", "New name (the name in the game's list = the folder name)"), Lang.T("스킨 이름 바꾸기", "Rename skin"), s.Name);
        if (string.IsNullOrWhiteSpace(nm)) return;
        nm = SkinCore.CleanName(nm.Trim());
        if (nm == s.Name) return;
        string dst = Path.Combine(UserSkinsDir, nm);
        if (Directory.Exists(dst)) { MessageBox.Show(this, "'" + nm + Lang.T("' 이름의 스킨이 이미 있습니다.", "' - a skin with this name already exists."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        Directory.Move(s.Dir, dst);
        RefreshSkins(dst);
    }

    void RemoveSkin()
    {
        var s = skList.SelectedItem as SkinEntry;
        if (s == null) return;
        if (MessageBox.Show(this, "'" + s.Name + Lang.T("' 스킨을 지울까요?\n\n폴더가 휴지통으로 갑니다. (휴지통에서 되살릴 수 있습니다)", "' - delete this skin?\n\nIts folder goes to the Recycle Bin. (You can restore it from there.)"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        FileSystem.DeleteDirectory(s.Dir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        RefreshSkins(null);
    }

    void AddSkinZip()
    {
        using (var od = new OpenFileDialog { Title = Lang.T("스킨 zip 파일 고르기 (여러 개 가능)", "Choose skin zip files (one or more)"), Filter = Lang.T("zip 압축 파일 (*.zip)|*.zip", "Zip files (*.zip)|*.zip"), Multiselect = true })
        {
            if (od.ShowDialog(this) != DialogResult.OK) return;
            InstallSkins(od.FileNames);
        }
    }

    void AddSkinFolder()
    {
        using (var fb = new FolderBrowserDialog { Description = Lang.T("압축을 푼 스킨 폴더를 골라 주세요.", "Choose the extracted skin folder.") })
        {
            if (fb.ShowDialog(this) != DialogResult.OK) return;
            InstallSkins(new[] { fb.SelectedPath });
        }
    }

    // 넣은 폴더 이름들을 돌려준다
    List<string> InstallSkins(string[] paths)
    {
        var done = new List<string>(); var problems = new List<string>(); string last = null;
        foreach (var p in paths)
        {
            string nm = Path.GetFileName(p.TrimEnd('\\'));
            if (Directory.Exists(p))
            {
                if (SamePath(Path.GetDirectoryName(Path.GetFullPath(p).TrimEnd('\\')), UserSkinsDir)) { problems.Add(nm + Lang.T(" : 이미 UserSkins 안에 있는 폴더입니다", " : this folder is already in UserSkins")); continue; }
                InstallOne(p, nm, done, problems, ref last); continue;
            }
            string ext = Path.GetExtension(p).ToLowerInvariant();
            if (ext == ".rar" || ext == ".7z") { problems.Add(nm + Lang.T(" : rar/7z 는 먼저 압축을 풀고 [+ 스킨 추가 → 폴더]로 넣어 주세요", " : extract rar/7z files first, then use [+ Add skin → folder]")); continue; }
            if (ext != ".zip") { problems.Add(nm + Lang.T(" : zip 파일이 아닙니다", " : not a zip file")); continue; }
            string tmp = Path.Combine(Path.GetTempPath(), "wtsel_skin_" + DateTime.Now.Ticks);
            Cursor = Cursors.WaitCursor;
            try
            {
                try { ZipFile.ExtractToDirectory(p, tmp, Encoding.GetEncoding(936)); }   // 중국 스킨: 이름이 GBK
                catch { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); ZipFile.ExtractToDirectory(p, tmp, Encoding.Default); }
                Cursor = Cursors.Default;
                InstallOne(tmp, Path.GetFileNameWithoutExtension(p), done, problems, ref last);
            }
            catch (Exception ex) { problems.Add(nm + " : " + ex.Message); }
            finally { Cursor = Cursors.Default; try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
        }
        RefreshSkins(last);
        if (done.Count == 0 && problems.Count == 0) return done;
        var sb = new StringBuilder();
        if (done.Count > 0) sb.Append(Lang.T("넣은 스킨 ", "Skins added: ") + done.Count + Lang.T("개:\n", "\n") + string.Join("\n", done.Select(x => "  • " + x)) + Lang.T("\n\n게임이 켜져 있으면 도색 화면에서 '사용자 도색' 옆 새로고침(↻)을 누르세요.", "\n\nIf the game is running, press refresh (↻) next to the user skins in the customization screen."));
        if (problems.Count > 0) sb.Append((sb.Length > 0 ? "\n\n" : "") + Lang.T("넣지 못한 것:\n", "Not added:\n") + string.Join("\n", problems.Select(x => "  • " + x)));
        MessageBox.Show(this, sb.ToString(), Text, MessageBoxButtons.OK, problems.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        return done;
    }

    void InstallOne(string src, string baseName, List<string> done, List<string> problems, ref string last)
    {
        var parts = SkinCore.Plan(src, baseName);
        if (parts.Count == 0) { problems.Add(baseName + Lang.T(" : 스킨 파일(.blk / .dds)을 찾지 못했습니다", " : no skin files (.blk / .dds) found")); return; }
        var sb = new StringBuilder("'" + baseName + Lang.T("' 을(를) 이렇게 넣습니다:\n\n", "' will be added like this:\n\n"));
        foreach (var x in parts) sb.Append("  • " + x.Folder + "   (" + (x.Blks.Count > 0 ? string.Join(", ", x.Blks.Select(Path.GetFileNameWithoutExtension)) : Lang.T("기체 파일 없음", "no vehicle file")) + ")\n");
        var exist = parts.Where(x => Directory.Exists(Path.Combine(UserSkinsDir, x.Folder))).Select(x => x.Folder).ToList();
        bool replace = false;
        if (exist.Count > 0)
        {
            sb.Append(Lang.T("\n같은 이름이 이미 있습니다: ", "\nThis name already exists: ") + string.Join(", ", exist) + Lang.T("\n\n[예] 새 것으로 바꾸기 (예전 것은 휴지통)\n[아니오] 이름 뒤에 번호를 붙여 따로 넣기\n[취소] 넣지 않기", "\n\n[Yes] Replace it (the old one goes to the Recycle Bin)\n[No] Add it separately with a number after the name\n[Cancel] Don't add it"));
            var r = MessageBox.Show(this, sb.ToString(), Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return;
            replace = r == DialogResult.Yes;
        }
        else
        {
            sb.Append(Lang.T("\n넣을까요?", "\nAdd it?"));
            if (MessageBox.Show(this, sb.ToString(), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        }
        Cursor = Cursors.WaitCursor;
        try { SkinCore.Install(parts, UserSkinsDir, replace); }
        finally { Cursor = Cursors.Default; }
        foreach (var x in parts) done.Add(x.Folder);
        last = Path.Combine(UserSkinsDir, parts[0].Folder);
    }

    int Pick(string prompt, List<string> items)
    {
        using (var f = new Form { Text = Text, ClientSize = new Size(S(600), S(340)), StartPosition = FormStartPosition.CenterParent, Font = Font, MinimizeBox = false, MaximizeBox = false, BackColor = CBg, ForeColor = CFg })
        {
            var lb = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BackColor = CPanel, ForeColor = CFg, BorderStyle = BorderStyle.None };
            foreach (var s in items) lb.Items.Add(s);
            lb.SelectedIndex = 0;
            var top = new Label { Text = prompt, Dock = DockStyle.Top, Height = S(52), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(8), 0, 0, 0) };
            var ok = new Button { Text = Lang.T("확인", "OK"), Dock = DockStyle.Bottom, Height = S(40), DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = CAccent, ForeColor = CDark };
            ok.FlatAppearance.BorderSize = 0;
            f.Controls.Add(lb); f.Controls.Add(top); f.Controls.Add(ok);
            f.AcceptButton = ok;
            lb.DoubleClick += delegate { f.DialogResult = DialogResult.OK; };
            return f.ShowDialog(this) == DialogResult.OK ? lb.SelectedIndex : -1;
        }
    }

    // =================================================================
    // 사운드팩 화면
    // =================================================================
    Panel BuildSoundPage()
    {
        var page = new Panel { BackColor = CBg };
        var left = new Panel { Dock = DockStyle.Left, Width = S(310), BackColor = CPanel };
        sList = NewList(S(48));
        sList.DrawItem += DrawSoundItem;
        sList.SelectedIndexChanged += delegate { ShowSound(); };
        sList.MouseDown += delegate (object s, MouseEventArgs e)
        {
            int i = sList.IndexFromPoint(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left && e.X < S(48)) Toggle(sList.Items[i] as SoundMod);
        };
        sList.DoubleClick += delegate { var p = sList.PointToClient(Cursor.Position); if (p.X >= S(48)) Toggle(sList.SelectedItem as SoundMod); };
        sList.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Space) { Toggle(sList.SelectedItem as SoundMod); e.Handled = true; } };
        var add = AddRow(Lang.T("+   사운드팩 추가", "+   Add sound pack"), delegate (Control c) { ShowAddMenu(c, AddSoundZip, AddSoundFolder); });
        left.Controls.Add(sList); left.Controls.Add(LineH(DockStyle.Bottom)); left.Controls.Add(add);

        var t = DetailTable(3);
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sHead = new Header(sc) { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 0, 0, S(10)) };
        var infoBox = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = CField, Padding = new Padding(S(16), S(14), S(16), S(14)), Margin = new Padding(0) };
        sInfo = new Label { AutoSize = true, ForeColor = CFg, BackColor = CField };
        DarkTheme.Apply(infoBox);
        infoBox.Controls.Add(sInfo);
        infoBox.Resize += delegate { sInfo.MaximumSize = new Size(Math.Max(S(200), infoBox.ClientSize.Width - S(36)), 0); };
        var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, S(14), 0, 0) };
        sToggleBtn = Btn(Lang.T("켜기", "Turn off"), delegate { Toggle(sList.SelectedItem as SoundMod); }, S(120));
        sOpenBtn = Btn(Lang.T("폴더 열기", "Open folder"), OpenSoundFolder, S(110));
        sDelBtn = Btn(Lang.T("목록에서 삭제", "Remove from list"), RemoveSound, S(130));
        btns.Controls.Add(sToggleBtn); btns.Controls.Add(sOpenBtn); btns.Controls.Add(sDelBtn); btns.Controls.Add(Btn(Lang.T("모두 끄기 (기본값)", "Turn all off (default)"), AllOff, S(170)));
        t.Controls.Add(sHead, 0, 0); t.Controls.Add(infoBox, 0, 1); t.Controls.Add(btns, 0, 2);

        page.Controls.Add(t); page.Controls.Add(LineV(DockStyle.Left)); page.Controls.Add(left);
        return page;
    }

    IEnumerable<SoundMod> Mods() { return sList.Items.Cast<SoundMod>().Where(m => !m.Stock); }

    void SaveEnabled()
    {
        File.WriteAllLines(Path.Combine(soundRoot, "enabled.txt"), Mods().Where(m => m.On).Select(m => m.Folder), new UTF8Encoding(false));
    }

    void DrawSoundItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var m = (SoundMod)sList.Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(sel ? CSel : CPanel)) g.FillRectangle(bg, e.Bounds);
        int box = S(19), bx = e.Bounds.X + S(16), by = e.Bounds.Y + (e.Bounds.Height - box) / 2;
        var r = new Rectangle(bx, by, box, box);
        bool on = m.Stock ? !Mods().Any(o => o.On) : m.On;
        if (on)
        {
            Gfx.Fill(g, CAccent, r, S(4));
            using (var pn = new Pen(CDark, S(3) * 0.8f))
                g.DrawLines(pn, new[] { new PointF(bx + box * 0.22f, by + box * 0.52f), new PointF(bx + box * 0.43f, by + box * 0.73f), new PointF(bx + box * 0.79f, by + box * 0.3f) });
        }
        else using (var pn = new Pen(CMuted, Math.Max(1f, S(2) * 0.75f))) using (var p = Gfx.Round(r, S(4))) g.DrawPath(pn, p);
        TextRenderer.DrawText(g, m.Name, sList.Font, new Rectangle(bx + box + S(14), e.Bounds.Y, e.Bounds.Width - bx - box - S(26), e.Bounds.Height), on ? CFg : CSub,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (m.Stock) using (var pn = new Pen(CLine)) g.DrawLine(pn, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    void RefreshSounds(string selectDir)
    {
        var ms = SoundCore.LoadMods(soundRoot, soundsDir);
        int keep = sList.SelectedIndex;
        sList.BeginUpdate(); sList.Items.Clear();
        sList.Items.Add(stockItem);
        int sel = -1;
        for (int i = 0; i < ms.Count; i++)
        {
            sList.Items.Add(ms[i]);
            if (selectDir != null && string.Equals(ms[i].Dir, selectDir, StringComparison.OrdinalIgnoreCase)) sel = i + 1;
        }
        sList.EndUpdate();
        if (sel < 0 && keep >= 0 && keep < sList.Items.Count) sel = keep;
        if (sel < 0) { var firstOn = Mods().FirstOrDefault(m => m.On); sel = firstOn != null ? sList.Items.IndexOf(firstOn) : 0; }
        sList.SelectedIndex = sel;
        ShowSound();
        if (kList != null) kList.Invalidate();
    }

    // 게임 sound\mod 에 실제로 들어 있는 것과 켠 목록이 같은가
    bool InstalledMatches()
    {
        var want = new HashSet<string>(Mods().Where(m => m.On).SelectMany(m => m.Banks), StringComparer.OrdinalIgnoreCase);
        string kw; double kg; SoundCore.LoadKill(soundRoot, out kw, out kg);
        string rec = Path.Combine(soundRoot, "generated.txt");
        if ((kw != null || SoundCore.LoadMuteCm(soundRoot)) && File.Exists(rec)) foreach (var l in File.ReadAllLines(rec, Encoding.UTF8)) { int i = l.IndexOf('|'); if (i > 0) want.Add(l.Substring(0, i)); }
        var have = Directory.Exists(ModDir) ? new HashSet<string>(Directory.GetFiles(ModDir).Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase) : new HashSet<string>();
        return want.SetEquals(have);
    }

    // 사운드 쪽에 [적용]이 필요한 이유 (없으면 null)
    string SoundReason()
    {
        int on = Mods().Count(m => m.On);
        if (sPending) return Lang.T("사운드 설정을 바꿨어요", "Sound settings changed");
        bool? cfg = SoundCore.ConfigEnabled(gameDir);
        if (on > 0 && cfg != true) return Lang.T("게임이 사운드 설정을 되돌린 것 같아요", "The game seems to have reset the sound settings");
        if (!InstalledMatches()) return Lang.T("게임 폴더의 사운드가 목록과 달라요", "The sounds in the game folder don't match the list");
        return null;
    }

    void ShowSound()
    {
        var m = sList.SelectedItem as SoundMod;
        if (m == null) { sHead.Set("", null, CBg, CFg); sInfo.Text = ""; return; }
        if (m.Stock)
        {
            bool none = !Mods().Any(o => o.On);
            sHead.Set(m.Name, none ? Lang.T("선택됨", "Selected") : null, CNavSel, CAccentText);
            sInfo.Text = Lang.T("모드를 모두 끄고 게임 원래 소리로 되돌립니다.\n\n네모 칸을 눌러 고른 뒤 [적용]을 누르면 게임 sound\\mod 폴더를 비우고 config.blk 의 사운드 모드를 끕니다.\n보관함의 모드는 그대로 남아서 나중에 다시 켤 수 있습니다.", "Turns off all mods and goes back to the game's own sounds.\n\nTick the box and press [Apply] to empty the game's sound\\mod folder and turn off sound mods in config.blk.\nYour stored mods stay, so you can turn them on again later.") +
                (kList != null && kList.SelectedIndex >= 2 ? Lang.T("\n\n격추음은 \"", "\n\nThe kill sound is set to \"") + kList.SelectedItem + Lang.T("\"(으)로 골라 두었으므로 격추음만 바뀝니다.", "\", so only the kill sound changes.") : "") +
                (Mods().Any() ? "" : Lang.T("\n\n목록에 사운드 모드가 아직 없습니다. 왼쪽 아래 [+ 사운드팩 추가]로 받은 사운드 모드를 넣어 주세요.", "\n\nThere are no sound mods in the list yet. Add one with [+ Add sound pack] at the bottom left."));
            sToggleBtn.Text = Lang.T("기본 소리로", "Use default"); sToggleBtn.Enabled = !none; sDelBtn.Enabled = false; sOpenBtn.Enabled = true;
            return;
        }
        sHead.Set(m.Name, m.On ? Lang.T("켜짐", "On") : Lang.T("꺼짐", "Off"), m.On ? CNavSel : CPillOff, m.On ? CAccentText : CSub);
        var sb = new StringBuilder();
        var cats = m.Banks.Select(SoundCore.Category).Distinct().ToList();
        sb.AppendLine(Lang.T("바꾸는 소리   ", "Changes   ") + string.Join(", ", cats));
        long total = m.Banks.Sum(b => new FileInfo(Path.Combine(m.FilesDir, b)).Length);
        sb.AppendLine(Lang.T("파일   ", "Files   ") + m.Banks.Count + Lang.T("개 · ", "  ·  ") + (total / 1048576.0).ToString("0.0") + " MB");
        if (m.Cfg.Count > 0) sb.AppendLine(Lang.T("추가 설정   ", "Extra settings   ") + string.Join(", ", m.Cfg) + Lang.T("  (켜면 config.blk 에 자동으로 넣습니다)", "  (added to config.blk automatically)"));
        var others = Mods().Where(o => o != m && o.Banks.Intersect(m.Banks, StringComparer.OrdinalIgnoreCase).Any()).Select(o => o.Name).ToList();
        if (others.Count > 0) sb.AppendLine(Lang.T("⚠ 같은 파일을 바꾸는 모드: ", "⚠ Mods that change the same files: ") + string.Join(", ", others) + Lang.T("  (둘 중 하나만 켤 수 있습니다)", "  (only one of them can be on)"));
        sb.AppendLine();
        sb.AppendLine(Lang.T("파일 목록", "File list"));
        string gsound = Path.Combine(gameDir, "sound");
        int missing = 0, older = 0;
        foreach (var b in m.Banks)
        {
            var fi = new FileInfo(Path.Combine(m.FilesDir, b));
            string gp = Path.Combine(gsound, b);
            string note = "";
            if (!File.Exists(gp)) { note = Lang.T("   ⚠ 게임에 없는 이름", "   ⚠ not a game file name"); missing++; }
            else if (File.GetLastWriteTime(gp) > fi.LastWriteTime.AddDays(1)) older++;
            sb.AppendLine("  • " + b + "  (" + (fi.Length / 1048576.0).ToString("0.0") + " MB, " + SoundCore.Category(b) + ")" + note);
        }
        if (missing > 0 || older > 0) sb.AppendLine();
        if (missing > 0) sb.AppendLine(Lang.T("⚠ 게임에 없는 이름의 파일은 게임이 쓰지 않습니다. 다른 버전용이거나 이름이 바뀐 모드일 수 있어요.", "⚠ The game ignores files with names it doesn't know. The mod may be for another version or renamed."));
        if (older > 0) sb.AppendLine(Lang.T("참고: 게임 파일 ", "Note: game files updated after this mod: ") + older + Lang.T("개가 이 모드보다 나중에 업데이트됐습니다. 모드가 오래되면 일부 소리가 안 나거나 원래 소리로 나올 수 있어요.", ". With an old mod, some sounds may be missing or play as the original."));
        sInfo.Text = sb.ToString().TrimEnd();
        sToggleBtn.Text = m.On ? Lang.T("끄기", "Turn off") : Lang.T("켜기", "Turn on"); sToggleBtn.Enabled = true; sDelBtn.Enabled = true; sOpenBtn.Enabled = true;
    }

    void Toggle(SoundMod m)
    {
        if (m == null) return;
        if (m.Stock)
        {
            if (!Mods().Any(o => o.On)) return;   // 이미 기본 소리
            foreach (var o in Mods()) o.On = false;
        }
        else
        {
            if (!m.On)
            {
                var clash = Mods().Where(o => o != m && o.On && o.Banks.Intersect(m.Banks, StringComparer.OrdinalIgnoreCase).Any()).ToList();
                if (clash.Count > 0)
                {
                    var files = clash.SelectMany(o => o.Banks.Intersect(m.Banks, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(6);
                    string q = "'" + m.Name + Lang.T("' 은(는) 지금 켜진 모드와 같은 파일을 바꿉니다:\n\n  ", "' changes the same files as a mod that is on:\n\n  ") + string.Join("\n  ", clash.Select(o => o.Name)) +
                        Lang.T("\n\n겹치는 파일: ", "\n\nShared files: ") + string.Join(", ", files) + Lang.T("\n\n켜진 모드를 끄고 '", "\n\nTurn that mod off and turn on '") + m.Name + Lang.T("' 을(를) 켤까요?", "'?");
                    if (MessageBox.Show(this, q, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    foreach (var o in clash) o.On = false;
                }
            }
            m.On = !m.On;
        }
        SaveEnabled(); sPending = true;
        sList.Invalidate(); ShowSound(); kList.Invalidate(); UpdateStatus();
    }

    void AllOff()
    {
        foreach (var m in Mods()) m.On = false;
        if (kList.SelectedIndex != 0) kList.SelectedIndex = 0;   // 격추음도 워썬더 기본음으로
        SaveEnabled(); sPending = true;
        sList.Invalidate(); ShowSound(); kList.Invalidate(); UpdateStatus();
    }

    void OpenSoundFolder()
    {
        var m = sList.SelectedItem as SoundMod;
        Process.Start("explorer.exe", "\"" + (m != null && !m.Stock ? m.Dir : soundsDir) + "\"");
    }

    void RemoveSound()
    {
        var m = sList.SelectedItem as SoundMod;
        if (m == null || m.Stock) return;
        if (MessageBox.Show(this, "'" + m.Name + Lang.T("' 을(를) 목록에서 지울까요?\n\n보관함의 이 모드 폴더가 휴지통으로 갑니다.", "' - remove it from the list?\n\nIts folder goes to the Recycle Bin.") + (m.On ? Lang.T("\n켜져 있던 모드라서, 지운 뒤 [적용]을 누르면 게임에서도 빠집니다.", "\nThis mod is on, so press [Apply] afterwards to remove it from the game too.") : ""), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        bool wasOn = m.On;
        FileSystem.DeleteDirectory(m.Dir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        RefreshSounds(null);
        SaveEnabled();
        if (wasOn) sPending = true;
        UpdateStatus();
    }

    // 처음 실행: 이미 깔린 sound\mod 가져오기
    void OfferImportExisting()
    {
        if (!Directory.Exists(ModDir)) return;
        var known = new HashSet<string>(Mods().SelectMany(m => m.Banks), StringComparer.OrdinalIgnoreCase);
        var unknown = Directory.GetFiles(ModDir, "*.bank", System.IO.SearchOption.AllDirectories).Where(f => !known.Contains(Path.GetFileName(f))).ToList();
        if (unknown.Count == 0) return;
        if (MessageBox.Show(this, Lang.T("게임의 sound\\mod 폴더에 목록에 없는 사운드 파일이 ", "The game's sound\\mod folder has sound files that are not in the list: ") + unknown.Count + Lang.T("개 있습니다.\n(", "\n(") + string.Join(", ", unknown.Take(4).Select(Path.GetFileName)) + (unknown.Count > 4 ? " …" : "") + ")\n\n" +
            Lang.T("목록에 사운드 모드로 가져올까요?\n\n아니오를 누르면 그대로 두고, 다음에 [적용]을 누를 때 backup 폴더로 옮깁니다.", "Import them into the list as a sound mod?\n\nIf you choose No they stay, and move to the backup folder the next time you press [Apply]."), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            AddSoundFrom(ModDir, Lang.T("기존 사운드 모드", "Existing sound mod"), true);
    }

    void AddSoundZip()
    {
        string zip;
        using (var od = new OpenFileDialog { Title = Lang.T("사운드 모드 zip 파일 고르기", "Choose a sound mod zip file"), Filter = Lang.T("zip 압축 파일 (*.zip)|*.zip", "Zip files (*.zip)|*.zip") })
        {
            if (od.ShowDialog(this) != DialogResult.OK) return;
            zip = od.FileName;
        }
        string tmp = Path.Combine(soundsDir, "_tmp_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Cursor = Cursors.WaitCursor;
        try
        {
            try { ZipFile.ExtractToDirectory(zip, tmp, Encoding.GetEncoding(936)); }   // 중국 모드: 이름이 GBK
            catch
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                ZipFile.ExtractToDirectory(zip, tmp, Encoding.Default);
            }
            Cursor = Cursors.Default;
            AddSoundFrom(tmp, Path.GetFileNameWithoutExtension(zip), false);
        }
        finally
        {
            Cursor = Cursors.Default;
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
        }
    }

    void AddSoundFolder()
    {
        using (var fb = new FolderBrowserDialog { Description = Lang.T("압축을 푼 사운드 모드 폴더를 골라 주세요.", "Choose the extracted sound mod folder.") })
        {
            if (fb.ShowDialog(this) != DialogResult.OK) return;
            AddSoundFrom(fb.SelectedPath, Path.GetFileName(fb.SelectedPath), false);
        }
    }

    void AddSoundFrom(string src, string defName, bool importing)
    {
        src = Path.GetFullPath(src).TrimEnd('\\');
        var banks = Directory.GetFiles(src, "*.bank", System.IO.SearchOption.AllDirectories).ToList();
        if (banks.Count == 0)
        {
            MessageBox.Show(this, Lang.T("이 안에서 사운드 파일(.bank)을 찾지 못했습니다.\n\n사운드 모드가 맞는지, rar/7z 파일이라면 먼저 압축을 풀고 '폴더에서 추가'를 써 보세요.", "No sound files (.bank) were found in it.\n\nCheck that this is a sound mod. For rar/7z files, extract them first and use 'Add from an extracted folder'."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        // 버전이 여러 개 들어 있는 모드: .bank 가 든 폴더가 여러 곳이면 고르게 한다
        var groups = banks.GroupBy(f => Path.GetDirectoryName(f), StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (groups.Count > 1)
        {
            var items = groups.Select(g => (g.Key.Length > src.Length ? g.Key.Substring(src.Length + 1) : Lang.T("(맨 위)", "(top level)")) + Lang.T("   — 파일 ", "   — files: ") + g.Count() + Lang.T("개", "")).ToList();
            bool dupNames = banks.GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1);
            if (!dupNames) items.Add(Lang.T("전부 같이 쓰기 (파일 ", "Use all of them (files: ") + banks.Count + Lang.T("개)", ")"));
            int pick = Pick(Lang.T("사운드 파일이 여러 폴더에 나뉘어 있습니다.\n버전이나 종류별 폴더라면 쓸 폴더 하나를 골라 주세요. (모드 설명서를 확인하세요)", "The sound files are split across several folders.\nIf they are different versions, choose the one to use. (See the mod's readme.)"), items);
            if (pick < 0) return;
            if (pick < groups.Count) banks = groups[pick].ToList();
        }
        // 설명서에서 추가 설정 줄 찾기
        var cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(src, "*", System.IO.SearchOption.AllDirectories))
        {
            if (!SoundCore.DocExt.Contains(Path.GetExtension(f).ToLowerInvariant()) || new FileInfo(f).Length > 2000000) continue;
            string txt;
            try { txt = File.ReadAllText(f, Encoding.UTF8); } catch { continue; }
            foreach (Match mm in SoundCore.CfgInText.Matches(txt)) cfg[mm.Groups[1].Value] = mm.Groups[1].Value + ":b=" + mm.Groups[2].Value.ToLowerInvariant();
        }

        string name = Microsoft.VisualBasic.Interaction.InputBox(Lang.T("목록에 보일 사운드 모드 이름을 정해 주세요.", "Enter a name for this sound mod in the list."), Lang.T("사운드 모드 추가", "Add sound mod"), defName);
        if (string.IsNullOrWhiteSpace(name)) return;
        string folder = new string(name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).TrimStart('_');
        if (folder == "") folder = "sound";
        string dest = Path.Combine(soundsDir, folder);
        for (int i = 2; Directory.Exists(dest); i++) dest = Path.Combine(soundsDir, folder + " (" + i + ")");

        Cursor = Cursors.WaitCursor;
        try
        {
            string fdir = Path.Combine(dest, "files");
            Directory.CreateDirectory(fdir);
            foreach (var f in banks) File.Copy(f, Path.Combine(fdir, Path.GetFileName(f)), true);
            var sb = new StringBuilder("name=" + name.Trim() + "\r\n");
            foreach (var c in cfg.Values) sb.Append("cfg=" + c + "\r\n");
            File.WriteAllText(Path.Combine(dest, "sound.txt"), sb.ToString(), new UTF8Encoding(false));
        }
        finally { Cursor = Cursors.Default; }
        RefreshSounds(dest);
        var added = sList.SelectedItem as SoundMod;
        if (added == null) return;
        if (importing)
        {
            // 이미 게임에 깔려 있던 것이므로 켠 상태로 둔다 (같은 파일을 쓰는 다른 켠 모드는 없음)
            added.On = true; SaveEnabled(); sList.Invalidate(); ShowSound(); UpdateStatus();
            MessageBox.Show(this, "'" + added.Name + Lang.T("' (으)로 가져왔습니다. 켠 상태로 두었습니다.", "' was imported and left on."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string cats = string.Join(", ", added.Banks.Select(SoundCore.Category).Distinct());
        if (MessageBox.Show(this, "'" + added.Name + Lang.T("' 을(를) 목록에 추가했습니다. (파일 ", "' was added to the list. (files: ") + added.Banks.Count + Lang.T("개)\n바꾸는 소리: ", ")\nChanges: ") + cats +
            (cfg.Count > 0 ? Lang.T("\n추가 설정: ", "\nExtra settings: ") + string.Join(", ", cfg.Values) : "") + Lang.T("\n\n지금 켜 둘까요? (아래 [적용]을 누르면 게임에 들어갑니다)", "\n\nTurn it on now? (Press [Apply] below to put it in the game.)"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            Toggle(added);
    }

    // =================================================================
    // 격추음 화면
    // =================================================================
    Panel BuildKillPage()
    {
        var t = DetailTable(5);
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var head = new Header(sc) { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0), Text = Lang.T("격추음", "Kill Sound") };
        var hint = new Label { AutoSize = true, ForeColor = CSub, Margin = new Padding(0, S(2), 0, S(12)),
            Text = Lang.T("적을 격추했을 때 나는 소리예요. 줄을 누르면 고르고, 왼쪽 ▶ 를 누르면 들어볼 수 있어요. 어떤 사운드팩을 켜도 격추음만 바뀝니다.", "The sound played when you shoot down an enemy. Click a row to choose it, or ▶ on the left to listen. Only the kill sound changes, whichever sound pack is on.") };
        kList = NewList(S(50));
        kList.Margin = new Padding(0);
        kList.DrawItem += DrawKillItem;
        kList.SelectedIndexChanged += delegate { KillChanged(); };
        kList.Intercept = delegate (int i, int x) { if (x < S(54)) { PlayKill(i); return true; } return false; };

        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, S(16), 0, 0) };
        var volLbl = new Label { Text = Lang.T("크기", "Volume"), AutoSize = false, Size = new Size(S(44), S(38)), TextAlign = ContentAlignment.MiddleLeft, ForeColor = CSub, Margin = new Padding(0, 0, S(4), S(6)) };
        kVol = new StepSlider(VolSteps, sc) { Width = S(300), Height = S(38), Margin = new Padding(0, 0, S(10), S(6)) };
        kVolLbl = new Label { AutoSize = false, Size = new Size(S(80), S(38)), TextAlign = ContentAlignment.MiddleLeft, ForeColor = CFg, Font = new Font("맑은 고딕", 10.5f, FontStyle.Bold), Margin = new Padding(0, 0, S(12), S(6)) };
        kVol.Changed += delegate { UpdateKillControls(); };
        kVol.Committed += delegate
        {
            if (loadingKill) return;
            SaveKillSetting(); sPending = true; UpdateStatus();
            if (kList.SelectedIndex >= 2) PlayKill(kList.SelectedIndex);
        };
        // 크기 조절 줄은 화면에 넣지 않는다 (사용자 요청, 항상 100)
        row.Controls.Add(Btn(Lang.T("▶  듣기", "▶  Listen"), delegate { PlayKill(kList.SelectedIndex); }, S(100)));
        row.Controls.Add(Btn(Lang.T("파일 추가", "Add file"), AddKillFile, S(110)));
        var openBtn = Btn(Lang.T("폴더 열기", "Open folder"), delegate { Process.Start("explorer.exe", "\"" + SoundCore.KillDir(soundRoot) + "\""); }, S(110));
        row.Controls.Add(openBtn); row.SetFlowBreak(openBtn, true);
        // 채프·플레어 음성 경고 끄기 (F-35 등 "Chaff, Flare")
        kMuteCm = new CheckBox { AutoSize = true, ForeColor = CFg, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, S(10), 0, 0), Cursor = Cursors.Hand,
            Text = Lang.T("채프·플레어 음성 경고 끄기  (F-35 등에서 플레어/채프를 쓸 때 나오는 \"Chaff, Flare\" 음성)", "Turn off the chaff/flare voice  (the \"Chaff, Flare\" callout in the F-35 and others)") };
        kMuteCm.CheckedChanged += delegate { if (loadingKill) return; SaveKillSetting(); sPending = true; UpdateStatus(); };
        row.Controls.Add(kMuteCm);
        var note = new Label { AutoSize = true, ForeColor = CMuted, Margin = new Padding(0, S(6), 0, 0),
            Text = Lang.T("격추음은 모두 같은 크기(게임에서 맞춰 본 크기)로 들어가고, 미리듣기도 게임과 비슷한 크기로 나옵니다.", "All kill sounds are added at the same volume (matched in the game), and the preview plays at about that volume.") };
        t.Controls.Add(head, 0, 0); t.Controls.Add(hint, 0, 1); t.Controls.Add(kList, 0, 2); t.Controls.Add(row, 0, 3); t.Controls.Add(note, 0, 4);
        t.Resize += delegate { int w = Math.Max(S(200), t.ClientSize.Width - S(52)); hint.MaximumSize = new Size(w, 0); note.MaximumSize = new Size(w, 0); };
        return t;
    }

    // 켠 팩 중 aircraft_gui.bank 를 바꾸는 팩 (격추음이 들어 있는 파일)
    SoundMod GuiPack() { return Mods().Where(m => m.On).FirstOrDefault(m => m.Banks.Contains(KillPatch.MetaName, StringComparer.OrdinalIgnoreCase)); }

    string KillDisplayName(KillItem it)
    {
        if (it.Kind != 1) return it.Name;
        var gp = GuiPack();
        return it.Name + (gp != null ? " (" + gp.Name + ")" : Lang.T(" (켠 팩 없음)", " (no pack is on)"));
    }

    void DrawKillItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var it = (KillItem)kList.Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(sel ? CNavSel : CPanel)) g.FillRectangle(bg, e.Bounds);
        if (sel) using (var ab = new SolidBrush(CAccent)) g.FillRectangle(ab, e.Bounds.X, e.Bounds.Y + S(8), S(3), e.Bounds.Height - S(16));
        int d = S(28), cx = e.Bounds.X + S(16), cy = e.Bounds.Y + (e.Bounds.Height - d) / 2;
        using (var pn = new Pen(sel ? CAccent : CMuted, Math.Max(1f, S(2) * 0.7f))) g.DrawEllipse(pn, cx, cy, d, d);
        float tx0 = cx + d * 0.40f, ty0 = cy + d * 0.30f;
        using (var b = new SolidBrush(sel ? CAccent : CSub))
            g.FillPolygon(b, new[] { new PointF(tx0, ty0), new PointF(tx0, cy + d * 0.70f), new PointF(cx + d * 0.72f, cy + d * 0.5f) });
        int tx = cx + d + S(16), right = e.Bounds.Right - S(14), yc = e.Bounds.Y + e.Bounds.Height / 2;
        if (sel) right -= Gfx.Pill(g, Lang.T("선택됨", "Selected"), smallFont, CAccent, CDark, right, yc, sc, true) + S(12);
        if (it.Kind == 2 && it.Sec > 0)
        {
            string len = it.Sec.ToString("0.0") + Lang.T("초", " s");
            var sz = TextRenderer.MeasureText(g, len, smallFont);
            TextRenderer.DrawText(g, len, smallFont, new Rectangle(right - sz.Width, e.Bounds.Y, sz.Width, e.Bounds.Height), CMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            right -= sz.Width + S(10);
        }
        TextRenderer.DrawText(g, KillDisplayName(it), kList.Font, new Rectangle(tx, e.Bounds.Y, Math.Max(10, right - tx), e.Bounds.Height), sel ? CAccentText : (it.Kind < 2 ? CSub : CFg),
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (e.Index == 1) using (var pn = new Pen(CLine)) g.DrawLine(pn, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    static double WavSeconds(string p)
    {
        try
        {
            using (var fs = File.OpenRead(p))
            using (var br = new BinaryReader(fs, Encoding.ASCII))
            {
                if (new string(br.ReadChars(4)) != "RIFF") return 0;
                br.ReadInt32(); br.ReadChars(4);
                int rate = 0, align = 0;
                while (fs.Position + 8 <= fs.Length)
                {
                    string id = new string(br.ReadChars(4)); int len = br.ReadInt32();
                    if (id == "fmt ") { long st = fs.Position; br.ReadInt16(); br.ReadInt16(); rate = br.ReadInt32(); br.ReadInt32(); align = br.ReadInt16(); fs.Position = st + len + (len & 1); }
                    else if (id == "data") return rate > 0 && align > 0 ? Math.Min(len, fs.Length - fs.Position) / (double)align / rate : 0;
                    else fs.Position += len + (len & 1);
                }
            }
        }
        catch { }
        return 0;
    }

    void LoadKillList()
    {
        loadingKill = true;
        try
        {
            string dir = SoundCore.KillDir(soundRoot); Directory.CreateDirectory(dir);
            string cur = null; int vol = 65;
            string p = Path.Combine(soundRoot, "killsound.txt");
            if (File.Exists(p))
                foreach (var l0 in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string l = l0.TrimStart((char)0xFEFF);
                    if (l.StartsWith("file=")) cur = l.Substring(5).Trim();
                    int v; if (l.StartsWith("volume=") && int.TryParse(l.Substring(7).Trim(), out v)) vol = v;
                }
            kList.BeginUpdate(); kList.Items.Clear();
            kList.Items.Add(new KillItem { Kind = 0, Name = Lang.T("변경 안 함 (워썬더 기본음)", "No change (War Thunder default)") });
            kList.Items.Add(new KillItem { Kind = 1, Name = Lang.T("사운드팩 기본음", "Sound pack default") });
            foreach (var f in Directory.GetFiles(dir, "*.wav").Select(Path.GetFileName).OrderBy(x => { var m = Regex.Match(x, @"^\d+"); return m.Success ? int.Parse(m.Value) : int.MaxValue; }).ThenBy(x => x, StringComparer.CurrentCultureIgnoreCase))
                kList.Items.Add(new KillItem { Kind = 2, Name = Lang.KillName(Path.GetFileNameWithoutExtension(f)), File = f, Sec = WavSeconds(Path.Combine(dir, f)) });
            kList.EndUpdate();
            int idx = 1;
            if (cur == SoundCore.StockKill) idx = 0;
            else if (!string.IsNullOrEmpty(cur)) for (int i = 2; i < kList.Items.Count; i++) if (string.Equals(((KillItem)kList.Items[i]).File, cur, StringComparison.OrdinalIgnoreCase)) idx = i;
            kList.SelectedIndex = idx;
            kVol.SetNearest(8);
            kMuteCm.Checked = SoundCore.LoadMuteCm(soundRoot);
            UpdateKillControls();
        }
        finally { loadingKill = false; }
    }

    void UpdateKillControls()
    {
        bool file = kList.SelectedIndex >= 2;
        kVol.Enabled = file;
        kVolLbl.Text = file ? kVol.Value.ToString() : Lang.T("원래 크기", "Original");
        kVolLbl.ForeColor = file ? CFg : CMuted;
    }

    string CurKillFile()
    {
        int i = kList.SelectedIndex;
        if (i == 0) return SoundCore.StockKill;
        if (i >= 2) return ((KillItem)kList.Items[i]).File;
        return "";
    }

    void SaveKillSetting() { SoundCore.SaveKill(soundRoot, CurKillFile(), kVol.Value, kMuteCm != null && kMuteCm.Checked); }

    void KillChanged()
    {
        UpdateKillControls();
        if (loadingKill) return;
        SaveKillSetting();
        sPending = true; UpdateStatus();
        if (sList.SelectedItem == stockItem) ShowSound();
    }

    void PlayKill(int index)
    {
        if (index < 0 || index >= kList.Items.Count) return;
        var it = (KillItem)kList.Items[index];
        try
        {
            if (player != null) player.Stop();
            string path; double gain = 1.0;
            string gs = Path.Combine(gameDir, "sound");
            var gp = GuiPack();
            if (it.Kind == 0 || (it.Kind == 1 && gp == null))
            { Cursor = Cursors.WaitCursor; path = SoundCore.ExtractKill(soundRoot, Path.Combine(gs, KillPatch.MetaName), Path.Combine(gs, KillPatch.AssetsName), "워썬더기본"); gain = 1.0; }
            else if (it.Kind == 1)
            {
                Cursor = Cursors.WaitCursor;
                string pa = Path.Combine(gp.FilesDir, KillPatch.AssetsName);
                string tag = "팩_" + new string(gp.Folder.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
                path = SoundCore.ExtractKill(soundRoot, Path.Combine(gp.FilesDir, KillPatch.MetaName), File.Exists(pa) ? pa : Path.Combine(gs, KillPatch.AssetsName), tag);
                gain = 1.0;
            }
            else path = Path.Combine(SoundCore.KillDir(soundRoot), it.File);
            Cursor = Cursors.Default;
            // 게임에 넣을 때와 같은 크기로 들려준다 (원래 격추음은 원래 크기)
            int rate, ch; short[] pcm;
            KillPatch.ReadWav(path, it.Kind >= 2 ? gain * PreviewAdded : PreviewOrig, out rate, out ch, out pcm);
            player = new System.Media.SoundPlayer(KillPatch.WavStream(rate, ch, pcm));
            player.Play();
        }
        catch (Exception ex) { Cursor = Cursors.Default; MessageBox.Show(this, Lang.T("재생하지 못했습니다: ", "Could not play it: ") + ex.Message, Text); }
    }

    void AddKillFile()
    {
        string src;
        using (var od = new OpenFileDialog { Title = Lang.T("격추음으로 쓸 소리 파일 고르기", "Choose a sound file for the kill sound"), Filter = Lang.T("wav 소리 파일 (*.wav)|*.wav", "Wav sound files (*.wav)|*.wav") })
        {
            if (od.ShowDialog(this) != DialogResult.OK) return;
            src = od.FileName;
        }
        int rate, ch; short[] pcm;
        try { KillPatch.ReadWav(src, 1.0, out rate, out ch, out pcm); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        double sec = pcm.Length / (double)ch / rate;
        string dir = SoundCore.KillDir(soundRoot); string name = Path.GetFileNameWithoutExtension(src), dest = Path.Combine(dir, name + ".wav");
        for (int i = 2; File.Exists(dest); i++) dest = Path.Combine(dir, name + " (" + i + ").wav");
        File.Copy(src, dest);
        LoadKillList();
        for (int i = 2; i < kList.Items.Count; i++) if (string.Equals(((KillItem)kList.Items[i]).File, Path.GetFileName(dest), StringComparison.OrdinalIgnoreCase)) kList.SelectedIndex = i;
        MessageBox.Show(this, Lang.T("격추음 목록에 추가하고 골라 두었습니다. (", "Added to the kill sound list and selected. (") + sec.ToString("0.0") + Lang.T("초)", " s)") + (sec > 5 ? Lang.T("\n\n5초가 넘어서 연속 격추 때 소리가 겹칠 수 있어요.", "\n\nIt is longer than 5 seconds, so it may overlap when you get several kills in a row.") : "") + Lang.T("\n\n아래 [적용]을 누르면 게임에 들어갑니다.", "\n\nPress [Apply] below to put it in the game."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // =================================================================
    // 상태줄 / 적용
    // =================================================================
    void UpdateStatus()
    {
        if (gameDir == null || status == null) return;
        bool run = GameRunning();
        string cur = HangarCore.CurrentBlk(gameDir);
        string hName = Lang.T("기본", "Default");
        if (cur != null)
        {
            hName = Lang.T("목록에 없음", "Not in the list");
            foreach (Hangar h in hList.Items) if (!h.Stock && HangarCore.Norm(h.Blk) == HangarCore.Norm(cur)) hName = h.Name;
        }
        bool hd = HangarDirty();
        var on = Mods().Where(m => m.On).ToList();
        string sName = on.Count == 0 ? Lang.T("게임 기본", "Game default") : on[0].Name + (on.Count > 1 ? Lang.T(" 외 ", " + ") + (on.Count - 1) + Lang.T("개", " more") : "");
        int ki = kList.SelectedIndex;
        string kName = ki <= 0 ? Lang.T("워썬더 기본", "Game default") : ki == 1 ? Lang.T("팩 기본", "Pack default") : kList.SelectedItem.ToString();
        string sr = SoundReason();

        status.Items.Clear();
        status.Items.Add(new[] { Lang.T("게임", "Game"), run ? Lang.T("켜짐", "On") : Lang.T("꺼짐", "Off"), run ? "warn" : "" });
        status.Items.Add(new[] { Lang.T("격납고", "Hangar"), hd ? hChosen.Name + " *" : hName, hd ? "warn" : "" });
        status.Items.Add(new[] { Lang.T("사운드", "Sound"), sName, sr != null ? "warn" : "" });
        status.Items.Add(new[] { Lang.T("격추음", "Kill Sound"), kName, sr != null ? "warn" : "" });
        if (hd || sr != null)
        {
            var why = new List<string>();
            if (hd) why.Add(Lang.T("격납고를 바꿨어요", "Hangar changed"));
            if (sr != null) why.Add(sr);
            status.Line2 = string.Join(" · ", why) + "  →  " + (run ? Lang.T("게임을 끈 다음 [적용]을 눌러 주세요", "Close the game, then press [Apply]") : Lang.T("[적용]을 눌러야 게임에 들어갑니다", "Press [Apply] to put it in the game"));
            status.Line2Color = CWarn;
        }
        else if (run) { status.Line2 = Lang.T("게임이 켜져 있어요. 바꾸려면 게임을 끈 다음 [적용]을 눌러 주세요.", "The game is running. To make changes, close it and then press [Apply]."); status.Line2Color = CSub; }
        else { status.Line2 = Lang.T("모두 적용된 상태예요.", "Everything is applied."); status.Line2Color = CAccentText; }
        status.Invalidate();
    }

    void ApplyAll()
    {
        if (GameRunning())
        {
            MessageBox.Show(this, Lang.T("게임이 켜져 있습니다.\n게임을 완전히 끈 다음 다시 눌러 주세요.\n\n(켜진 상태에서 바꾸면, 게임이 꺼질 때 설정을 원래대로 덮어씁니다.)", "The game is running.\nClose it completely, then press this again.\n\n(If you change settings while it runs, the game overwrites them when it closes.)"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        bool hd = HangarDirty();
        bool sd = SoundReason() != null || !hd;   // 바뀐 것이 없으면 사운드를 다시 맞춰 둔다
        var msg = new StringBuilder();
        Cursor = Cursors.WaitCursor;
        try
        {
            if (hd)
            {
                var h = hChosen;
                int c = HangarCore.ApplyCore(gameDir, hangarBackup, h);
                msg.AppendLine(Lang.T("격납고 - ", "Hangar - ") + h.Name + (c > 0 ? Lang.T("  (파일 ", "  (files copied: ") + c + Lang.T("개 복사)", ")") : ""));
            }
            if (sd)
            {
                string kw; double kg; SoundCore.LoadKill(soundRoot, out kw, out kg);
                string r = SoundCore.ApplyCore(gameDir, soundBackup, Mods().ToList(), kw, kg, SoundCore.LoadMuteCm(soundRoot));
                sPending = false;
                int on = Mods().Count(m => m.On);
                msg.AppendLine(Lang.T("사운드팩 - ", "Sound pack - ") + (on > 0 ? string.Join(", ", Mods().Where(m => m.On).Select(m => m.Name)) : Lang.T("끄기 (게임 원래 소리)", "Off (the game's own sounds)")));
                var rl = r.Split('\n');
                foreach (var l in rl.Where(x => !x.StartsWith("("))) msg.AppendLine(l);
                foreach (var l in rl.Where(x => x.StartsWith("("))) { msg.AppendLine(); msg.AppendLine(l); }
                if (on > 0) { msg.AppendLine(); msg.AppendLine(Lang.T("※ 게임 설정 → 사운드의 '사용자 지정 사운드 모드'가 켜져 있어야 들립니다.", "Note: turn on the custom sound mod option in the game's sound settings, or you won't hear it.")); }
            }
        }
        finally { Cursor = Cursors.Default; }
        RefreshHangars(null);
        RefreshSounds(null);
        kList.Invalidate();
        UpdateStatus();
        MessageBox.Show(this, Lang.T("적용했습니다.\n\n", "Applied.\n\n") + msg.ToString().TrimEnd() + Lang.T("\n\n게임을 켜면 바뀐 설정이 나옵니다.", "\n\nStart the game to see the changes."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void ShowHelp()
    {
        string help = Lang.En ? Lang.Help :
            "■ 쓰는 순서\n" +
            "  1. 게임을 끕니다.\n" +
            "  2. 왼쪽 메뉴에서 격납고 / 사운드팩 / 격추음을 고릅니다.\n" +
            "  3. 아래 [적용]을 한 번 누르면 바꾼 것이 모두 게임에 들어갑니다.\n" +
            "  • 아래 상태줄이 주황색이면 아직 적용하지 않은 설정이 있다는 뜻입니다.\n\n" +
            "■ 격납고\n" +
            "  • 동그라미를 누르거나 두 번 누르면 그 격납고로 고릅니다.\n" +
            "  • 새 격납고: 목록 아래 [+ 격납고 추가] → zip 파일 또는 압축을 푼 폴더 (rar/7z 는 먼저 풀기).\n" +
            "  • 격납고가 안 바뀌면 게임 설정에서 격납고를 '기본'으로 해 두세요 (이벤트 격납고가 덮어씀).\n" +
            "  • 미리보기 사진: 격납고 폴더에 preview.jpg\n\n" +
            "■ 사운드팩\n" +
            "  • 네모 칸을 눌러 켜고 끕니다. 여러 개 켤 수 있고, 같은 파일을 바꾸는 팩끼리는 하나만 켭니다.\n" +
            "  • 맨 위 [게임 기본 소리] 또는 [모두 끄기]로 원래 소리로 돌아갑니다 (격추음도 원래대로).\n" +
            "  • 게임 설정 → 사운드에서 '사용자 지정 사운드 모드'를 켜 두세요. 격납고 오른쪽 위에 'Sound modification enabled'가 나오면 적용된 것입니다.\n" +
            "  • 설명서의 mod 폴더 만들기, config.blk 고치기, useLoopsForGunSound 같은 줄은 이 프로그램이 대신 합니다.\n\n" +
            "■ 격추음\n" +
            "  • 줄을 눌러 고르고, 왼쪽 ▶ 로 미리 듣습니다. [파일 추가]로 내 wav 파일을 넣을 수 있습니다.\n" +
            "  • [변경 안 함] = 워썬더 원래 격추음, [사운드팩 기본음] = 켠 사운드팩의 격추음. 이 둘은 원래 크기 그대로입니다.\n" +
            "  • 격추음은 모두 같은 크기로 들어가고, 미리듣기도 게임과 비슷한 크기로 나옵니다.\n\n" +
            "■ 스킨\n" +
            "  • 받은 스킨 zip 파일을 스킨 화면에 끌어다 놓으면 기체별 폴더(예: F-15EX_이름)로 나눠 게임 UserSkins 에 넣습니다. 게임을 꺼 둘 필요는 없습니다.\n" +
            "  • 여러 기체용 스킨은 기체마다 폴더가 생기고, 같은 그림 파일은 한 번만 디스크를 씁니다.\n" +
            "  • 게임 도색 화면에서 '사용자 도색' 옆 새로고침(↻)을 누르면 목록에 나옵니다. 목록 이름 = 폴더 이름.\n" +
            "  • rar/7z 는 먼저 압축을 풀고 [+ 스킨 추가 → 폴더]로 넣으세요.\n\n" +
            "■ 새 스킨 알림\n" +
            "  • 알림을 켜 둔 기체는 30분마다 워썬더 라이브를 확인해서, 새 스킨이 올라오면 알려 줍니다. 기체는 [+ 기체 추가]로 넣습니다.\n" +
            "  • [전체] [공중] [지상]으로 나눠 보고, 그 아래에서 나라나 기체를 누르면 그 스킨만 나옵니다. 숫자는 스킨 수, ↓ 는 다운로드 횟수입니다.\n" +
            "  • 처음에는 최근 한 달 스킨이 나옵니다. 기체를 고르고 목록을 아래로 내리면 더 오래된 스킨도 이어서 불러옵니다.\n" +
            "  • 전체화면(오른쪽 위 단추 또는 F11)에서는 스킨이 큰 사진 카드로 나옵니다. Esc 로 돌아옵니다.\n" +
            "  • 크게 본 스킨은 회색으로 바뀌어서 이미 본 것인지 알 수 있습니다.\n" +
            "  • [최신순] [다운로드순]으로 순서를 바꿉니다. 기체를 고르고 [다운로드순]을 누르면 사이트 전체에서 많이 받은 순으로 나옵니다.\n" +
            "  • 기체를 고르면 오른쪽 위에 [알림 끄기]가 나옵니다. 알림을 끈 기체는 이름이 흐려집니다. ✕ = 목록에서 빼기.\n" +
            "  • 스킨을 두 번 누르면 큰 창으로 봅니다 (← → 다른 사진, Esc 닫기). [사이트 이동]을 누르면 워썬더 라이브의 그 글이 열립니다.\n" +
            "  • 창을 닫아도 작업 표시줄 오른쪽 아이콘으로 남아 계속 확인합니다. 완전히 끄려면 아이콘을 오른쪽 클릭 → 종료.\n" +
            "  • 전투 중에는 알리지 않고 모아 두었다가 끝난 뒤에 알려 줍니다.\n" +
            "  • [받아서 넣기]를 누를 때만 파일을 받고, 기체별 폴더로 나눠 넣습니다.\n" +
            "  • 올린 사람이 기체 표시를 빠뜨린 스킨은 못 찾을 수 있습니다.\n\n" +
            "■ 기타\n" +
            "  • 오른쪽 위 톱니바퀴를 누르면 언어(한국어/English), 게임 폴더와 격납고·사운드팩·격추음 보관 폴더를 바꿀 수 있습니다.\n" +
            "  • 게임 업데이트 뒤 설정이 되돌아가면 상태줄에 표시됩니다. [적용]을 다시 누르세요.\n" +
            "  • 바꾸기 전 설정과 덮어쓴 파일은 격납고\\backup, 사운드\\backup 폴더에 최근 20번까지 남습니다.";
        using (var f = new Form { Text = Lang.T("사용법", "Help"), ClientSize = new Size(S(760), S(560)), StartPosition = FormStartPosition.CenterParent, Font = Font, MinimizeBox = false, ShowInTaskbar = false, BackColor = CPanel })
        {
            var tb = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = CPanel, ForeColor = CFg, Text = help.Replace("\n", "\r\n"), TabStop = false };
            DarkTheme.Apply(tb);
            var pad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(S(16), S(14), S(6), S(10)) }; pad.Controls.Add(tb);
            var ok = new Button { Text = Lang.T("닫기", "Close"), Dock = DockStyle.Bottom, Height = S(42), DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat }; MakePrimary(ok);
            f.Controls.Add(pad); f.Controls.Add(ok); f.AcceptButton = ok; f.CancelButton = ok;
            f.ShowDialog(this);
        }
    }
}
