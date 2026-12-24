// 새 스킨 알림 (2026-12-21): 워썬더 라이브(live.warthunder.com)에서 고른 기체의 새 위장도색 글을 30분마다 확인
//  스킨알림\watch.txt     알림 받을 기체 (켬 / 유닛 코드 / 이름 / 흔한 태그 / 기준 시각 / 공중·지상)
//  스킨알림\posts.json    이미 본 글 번호 + 목록에 보일 글 (최근 한 달 + 아래로 내려서 불러온 이전 글, 4000개까지)
//  스킨알림\기체목록.txt   [+ 기체 추가] 에 쓰는 기체 이름표 (유닛 코드 / 이름 / 흔한 태그 / 검색용 / 공중·지상 / 나라)
//  스킨알림\닮은기체.txt [닮은 기체도 보기] 에 쓰는 표 (유닛 코드 / 그림 이름 앞부분들 / 모양이 같은 기체 / 많이 닮은 기체)
//  스킨알림\닮은기체_내설정.txt  [고르기] 에서 사용자가 더하거나 뺀 닮은 기체 (유닛 코드 / 더한 것 / 뺀 것)
//  스킨알림\thumbs        사진 (작게 줄인 것. 이름 끝에 b = 전체화면용 큰 것)
// 검색은 사이트의 기체 필터(Country / Type / Class / Vehicle)와 같은 vehicle=<유닛 코드> 로 한다 (2026-12-23). 태그 검색은 다른 기체 스킨이 섞여서 쓰지 않는다. 유닛 코드가 하나라 나라·종류를 같이 보내도 결과가 같다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

class WatchItem
{
    public string Unit, Raw, Tag; public bool On, Ground;
    public string Name { get { string n; return Lang.En && Unit != null && AlertCore.EnNames.TryGetValue(Unit, out n) ? n : Raw; } set { Raw = value; } }   // Raw = watch.txt 에 적는 이름 (한국어)
    public long Base;   // 이 기체를 처음 확인한 시각 (0 = 아직. 첫 확인 때 있던 글은 알리지 않는다)
    public string Nation { get { string n; return AlertCore.Nations.TryGetValue(Unit, out n) ? n : "기타"; } }
    public override string ToString() { return Name; }
}

class SkinPost
{
    public long Id, Created, Size, Downloads = -1;   // Downloads: 사이트의 다운로드 횟수 (-1 = 아직 모름)
    public bool CanDelete { get { return Installed && Progress < 0 && IsZip(); } }
    public string Title, Author, Img, FileName, FileLink;
    public List<string> Units = new List<string>(), Imgs = new List<string>();   // Imgs = 글의 사진 전부 (작은 사진 주소)
    public bool Seen;   // 크게 보기로 본 글 -> 회색
    public List<string> Folders = new List<string>();   // 이 글로 넣은 UserSkins 폴더 이름 (삭제 단추용)
    public bool New, Installed, Dl;   // Dl = 다운로드순으로만 불러온 글 (최신순 목록에는 거기까지 내려갔을 때 나온다)
    [ScriptIgnore] public Image Thumb, Big;    // Big = 전체화면 카드용
    [ScriptIgnore] public int Progress = -1;   // 받는 중 % (-1 = 아님)
    [ScriptIgnore] public string Want;   // 어느 기체를 보다가 받았나 (null = 전체/나라). 안 맞는 스킨이면 넣기 전에 알려 준다
    public bool IsZip() { return (FileName ?? "").EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && AlertCore.GoodHost(FileLink); }
    public override string ToString() { return Title; }
}

class AlertState { public List<string> Exact;   // 기체 필터로 다시 찾은 기체. 여기 없는 기체의 글은 예전 태그 검색으로 모은 것이라 처음 한 번 새로 정리한다
    public List<long> Known = new List<long>(); public List<SkinPost> Posts = new List<SkinPost>();
    public Dictionary<string, string> Older = new Dictionary<string, string>(); }   // 이전 글을 어디까지 불러왔나: "유닛|@" (다운로드순은 뒤에 "|dl") -> "다음 쪽|그 쪽까지 가장 오래된 시각 (또는 가장 적은 횟수)" (쪽 -1 = 끝)

// 닮은 기체. Same = 게임이 같은 3D 모델을 쓰는 기체, Similar = 제작자들이 거의 항상 같은 스킨에 함께 넣는 기체, Bases = 게임 그림 이름 앞부분 (f_16a_block_10 -> f_16a_block_10_c*)
class Twin { public string[] Bases, Same, Similar; public IEnumerable<string> All { get { return Same.Concat(Similar); } } }
class OlderResult { public HashSet<string> Asked = new HashSet<string>(); public List<SkinPost> Posts = new List<SkinPost>(); public Dictionary<string, string> State = new Dictionary<string, string>(); public string Error; }
class MoreRow { }   // 글 목록 맨 아래 줄

class CheckResult
{
    public List<SkinPost> Found = new List<SkinPost>();                 // 이번에 본 글 전부 (Units = 걸린 기체)
    public Dictionary<string, bool> Done = new Dictionary<string, bool>();   // 끝까지 확인한 기체
    public string Error;
}

static class AlertCore
{
    public static string ApiUrl = "https://live.warthunder.com/api/feed/get_regular/";
    const string Agent = "WTSelector/1.0";
    public const int PageSize = 25, Keep = 4000; public static volatile string Progress = "";
    public static int PauseMs = 2000;

    // 나라: 기체목록.txt 의 6번째 칸. 게임 상점 순서로 보여 준다
    public static readonly string[] NationOrder = { "미국", "독일", "소련", "영국", "일본", "중국", "이탈리아", "프랑스", "스웨덴", "이스라엘", "기타" };
    public static Dictionary<string, string> Nations = new Dictionary<string, string>(), EnNames = new Dictionary<string, string>();   // 기체 코드 -> 나라 / 영어 이름 (7번째 칸)
    public static HashSet<string> Grounds = new HashSet<string>(); public static Dictionary<string, string> KoNames = new Dictionary<string, string>();   // 스킨 화면 분류용: 지상 기체 코드, 한국어 이름
    public static void LoadNations(string dir)
    {
        var d = new Dictionary<string, string>(); var en = new Dictionary<string, string>(); var gr = new HashSet<string>(); var ko = new Dictionary<string, string>(); string p = Path.Combine(dir, "기체목록.txt");
        try { if (File.Exists(p)) foreach (var l in File.ReadAllLines(p, Encoding.UTF8)) { var a = l.TrimStart((char)0xFEFF).Split('\t'); if (a.Length > 5 && NationOrder.Contains(a[5])) d[a[0]] = a[5]; if (a.Length > 4 && a[4] == "지상") gr.Add(a[0]); if (a.Length > 1) ko[a[0]] = a[1]; if (a.Length > 6 && a[6] != "") en[a[0]] = a[6]; } } catch { }
        Nations = d; EnNames = en; Grounds = gr; KoNames = ko;
        var tw = new Dictionary<string, Twin>(); p = Path.Combine(dir, "닮은기체.txt"); Func<string, string[]> cut = s => s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        try { if (File.Exists(p)) foreach (var l in File.ReadAllLines(p, Encoding.UTF8)) { var a = l.TrimStart((char)0xFEFF).Split('\t'); if (a.Length >= 4 && !a[0].StartsWith("#")) tw[a[0]] = new Twin { Bases = cut(a[1]), Same = cut(a[2]), Similar = cut(a[3]) }; } } catch { }
        Twins = tw;
        var ed = new Dictionary<string, List<string>[]>(); p = Path.Combine(dir, "닮은기체_내설정.txt");
        try { if (File.Exists(p)) foreach (var l in File.ReadAllLines(p, Encoding.UTF8)) { var a = l.TrimStart((char)0xFEFF).Split('\t'); if (a.Length >= 3 && a[0] != "" && !a[0].StartsWith("#")) ed[a[0]] = new[] { cut(a[1]).ToList(), cut(a[2]).ToList() }; } } catch { }
        TwinEdits = ed;
    }
    public static Dictionary<string, List<string>[]> TwinEdits = new Dictionary<string, List<string>[]>();   // 기체 -> { 더한 것, 뺀 것 }
    static List<string> Edited(string unit, int k) { List<string>[] e; return unit != null && TwinEdits.TryGetValue(unit, out e) ? e[k] : new List<string>(); }
    public static string[] AutoTwins(string unit) { Twin t; return unit != null && Twins.TryGetValue(unit, out t) ? t.All.ToArray() : new string[0]; }
    // on = 사용자가 켜 둔 기체. 처음 목록과 다른 것만 적어 둔다
    public static void SetTwins(string dir, string unit, List<string> on)
    {
        var auto = AutoTwins(unit).Take(TwinMax).ToList(); var add = on.Where(u => u != unit && !auto.Contains(u)).Distinct().ToList(); var cut = auto.Where(u => !on.Contains(u)).ToList();
        if (add.Count + cut.Count > 0) TwinEdits[unit] = new[] { add, cut }; else TwinEdits.Remove(unit);
        SafeWrite(Path.Combine(dir, "닮은기체_내설정.txt"), "# 내가 고른 닮은 기체 (유닛 코드\t더한 기체\t뺀 기체)\r\n" + string.Concat(TwinEdits.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "\t" + string.Join(",", k.Value[0]) + "\t" + string.Join(",", k.Value[1]) + "\r\n")));
    }
    // 스킨을 맞춰 넣을 수 있는 기체들 (자동으로 찾은 것 모두 + 더한 것 - 뺀 것)
    public static List<string> FitsOf(string unit) { var cut = Edited(unit, 1); return Edited(unit, 0).Concat(AutoTwins(unit)).Where(u => !cut.Contains(u)).Distinct().ToList(); }
    public static bool CanFit(string from, string want) { Twin a, b; return Twins.TryGetValue(want, out b) && (b.Same.Contains(from) || b.Bases.Length > 0 && Twins.TryGetValue(from, out a) && a.Bases.Length > 0); }
    public static Dictionary<string, Twin> Twins = new Dictionary<string, Twin>();
    public const int TwinMax = 8, TwinCap = 12;   // 처음에 켜 두는 닮은 기체 수 (많은 F-16 은 앞에서부터) / 사용자가 골라도 이만큼까지 (사이트에 하나씩 물어보므로)
    public static string[] TwinsOf(string unit) { var cut = Edited(unit, 1); return Edited(unit, 0).Concat(AutoTwins(unit).Take(TwinMax)).Where(u => !cut.Contains(u)).Distinct().Take(TwinCap).ToArray(); }
    public static string Count(long n) { if (Lang.En && n >= 10000) return n < 1000000 ? (n / 1000.0).ToString(n < 100000 ? "0.0" : "0", Lang.Culture) + "k" : (n / 1000000.0).ToString("0.0", Lang.Culture) + "M"; return n < 0 ? "–" : n < 10000 ? n.ToString() : (n / 10000.0).ToString(n < 100000 ? "0.0" : "0") + "만"; }

    static AlertCore()
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
        ServicePointManager.DefaultConnectionLimit = 12;   // 기본 2 로는 사진을 동시에 못 받는다
    }

    public static bool GoodHost(string url)
    {
        Uri u;
        return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" && (u.Host == "warthunder.com" || u.Host.EndsWith(".warthunder.com", StringComparison.OrdinalIgnoreCase));
    }
    public static string PostUrl(long id) { return "https://live.warthunder.com/post/" + id + "/"; }
    public static long Unix(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
    public static DateTime Local(long unix) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix).ToLocalTime(); }

    // ---------- 파일 ----------
    static void SafeWrite(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string t = path + ".tmp";
        File.WriteAllText(t, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(t, path, null); else File.Move(t, path);
    }
    public static List<WatchItem> LoadWatch(string dir)
    {
        var res = new List<WatchItem>();
        string p = Path.Combine(dir, "watch.txt");
        if (!File.Exists(p))
        {
            res.Add(new WatchItem { Unit = "f_15ex", Name = "F-15EX", Tag = "F15EX", On = true });
            res.Add(new WatchItem { Unit = "f_15ia", Name = "F-15IA 라암 II", Tag = "F15IA", On = true });
            res.Add(new WatchItem { Unit = "su_35s", Name = "Su-35S", Tag = "Su35S", On = true });
            return res;
        }
        foreach (var l in File.ReadAllLines(p, Encoding.UTF8))
        {
            var a = l.TrimStart((char)0xFEFF).Split('\t');
            if (a.Length < 3 || a[1] == "") continue;
            long b = 0; if (a.Length > 4) long.TryParse(a[4], out b);
            res.Add(new WatchItem { On = a[0] == "1", Unit = a[1], Name = a[2], Tag = a.Length > 3 ? a[3] : "", Base = b, Ground = a.Length > 5 && a[5] == "지상" });
        }
        return res;
    }
    public static void SaveWatch(string dir, IEnumerable<WatchItem> ws)
    {
        SafeWrite(Path.Combine(dir, "watch.txt"), string.Concat(ws.Select(w => (w.On ? "1" : "0") + "\t" + w.Unit + "\t" + w.Raw + "\t" + w.Tag + "\t" + w.Base + "\t" + (w.Ground ? "지상" : "공중") + "\r\n")));
    }
    public static AlertState LoadState(string dir)
    {
        string p = Path.Combine(dir, "posts.json");
        if (File.Exists(p)) try
        {
            var s = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<AlertState>(File.ReadAllText(p, Encoding.UTF8));
            if (s != null && s.Known != null && s.Posts != null) { if (s.Older == null) s.Older = new Dictionary<string, string>(); if (s.Exact == null) s.Exact = new List<string>(); return s; }
        }
        catch { }
        return new AlertState { Exact = new List<string>() };
    }
    // 예전 태그 검색으로 모은 글을 이 기체에서 떼어 낸다 (글은 남겨 둔다: 본 글·넣은 글 표시가 다시 붙는다)
    static void Renew(AlertState st, string unit)
    {
        if (st.Exact.Contains(unit)) return;
        foreach (var p in st.Posts) if (p.Units.Remove(unit) && p.Units.Count == 0) { p.New = false; p.Dl = true; }   // Dl: 최신순으로 다시 찾기 전에는 최신순 목록에 띄엄띄엄 나오지 않게
        foreach (var k in st.Older.Keys.Where(k => k.StartsWith(unit + "|")).ToList()) st.Older.Remove(k);
        st.Exact.Add(unit);
    }
    public static void SaveState(string dir, AlertState s)
    {
        s.Posts = s.Posts.OrderByDescending(x => x.Created).ToList();
        foreach (var old in s.Posts.Skip(Keep)) try { File.Delete(ThumbPath(dir, old.Id)); File.Delete(BigPath(dir, old.Id)); } catch { }
        if (s.Posts.Count > Keep) s.Older.Clear();   // 잘려 나간 글을 다시 불러올 수 있게
        if (s.Posts.Count > Keep) s.Posts.RemoveRange(Keep, s.Posts.Count - Keep);
        SafeWrite(Path.Combine(dir, "posts.json"), new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(s));
    }

    // ---------- 사이트 ----------
    static HttpWebRequest Req(string url)
    {
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = Agent; r.Timeout = 30000; r.ReadWriteTimeout = 30000;
        r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        return r;
    }
    public static List<SkinPost> Query(string unit, int page, int days, bool dl)
    {
        var r = Req(ApiUrl);
        r.Method = "POST"; r.ContentType = "application/x-www-form-urlencoded"; r.Headers["X-Requested-With"] = "XMLHttpRequest";
        var body = Encoding.ASCII.GetBytes("content=camouflage&sort=" + (dl ? "downloads" : "created") + "&user=0&page=" + page + "&period=" + days + "&subtype=all&searchString=&vehicle=" + Uri.EscapeDataString(unit));
        r.ContentLength = body.Length;
        using (var s = r.GetRequestStream()) s.Write(body, 0, body.Length);
        using (var resp = r.GetResponse())
        using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) return Parse(sr.ReadToEnd());
    }

    static object Get(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
    static long Num(object o) { try { return o == null ? 0 : Convert.ToInt64(o); } catch { return 0; } }

    public static List<SkinPost> Parse(string json)
    {
        object root;
        try { root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json); }
        catch { throw new InvalidDataException(Lang.T("사이트가 알 수 없는 답을 보냈습니다", "The site sent an unknown answer")); }
        var list = Get(Get(root, "data"), "list") as object[];
        if ((Get(root, "status") as string) != "OK" || list == null) throw new InvalidDataException(Lang.T("사이트가 목록을 주지 않았습니다", "The site did not return a list"));
        var res = new List<SkinPost>();
        foreach (var o in list)
        {
            var p = new SkinPost { Id = Num(Get(o, "lang_group")), Created = Num(Get(o, "created")), Downloads = Get(o, "downloads") == null ? -1 : Num(Get(o, "downloads")), Author = Get(Get(o, "author"), "nickname") as string ?? "" };
            if (p.Id <= 0) continue;
            var f = Get(o, "file");
            p.FileName = Get(f, "name") as string ?? ""; p.FileLink = Get(f, "link") as string ?? ""; p.Size = Num(Get(f, "size"));
            var im = Get(o, "images") as object[];
            if (im != null) p.Imgs = im.Select(x => Get(x, "src") as string ?? "").Where(GoodHost).ToList();
            p.Img = p.Imgs.Count > 0 ? p.Imgs[0] : "";
            p.Title = MakeTitle(Get(o, "description") as string, p.FileName);
            res.Add(p);
        }
        return res;
    }

    // 글 첫 줄 = 제목. 태그만 있는 줄은 건너뛰고, 없으면 파일 이름
    public static string MakeTitle(string html, string fileName)
    {
        string t = Regex.Replace(html ?? "", @"<\s*br[^>]*>|</\s*(p|div|li|h\d)\s*>", "\n", RegexOptions.IgnoreCase);
        t = WebUtility.HtmlDecode(Regex.Replace(t, "<[^>]*>", ""));
        foreach (var l0 in t.Split('\n'))
        {
            string l = Regex.Replace(l0, @"\s+", " ").Trim();
            int h = l.IndexOf('#'); if (h >= 0) l = l.Substring(0, h).Trim();
            if (l.Count(char.IsLetterOrDigit) < 3) continue;
            return l.Length > 140 ? l.Substring(0, char.IsHighSurrogate(l[139]) ? 139 : 140) + "…" : l;
        }
        string n = Path.GetFileNameWithoutExtension((fileName ?? "").Replace('+', ' '));
        return n == "" ? Lang.T("(제목 없음)", "(no title)") : n;
    }

    // 뒤 스레드에서 돈다. watch / known 은 복사본
    public static CheckResult Check(List<WatchItem> watch, HashSet<long> known)
    {
        var res = new CheckResult(); var all = new Dictionary<long, SkinPost>(); bool first = true; int no = 0;
        try
        {
            foreach (var w in watch)
            {
                Progress = " (" + ++no + "/" + watch.Count + ")";
                for (int page = 0; page < 3; page++)
                {
                    if (!first) Thread.Sleep(PauseMs);
                    first = false;
                    var l = Query(w.Unit, page, 30, false);
                    foreach (var p in l)
                    {
                        SkinPost q; if (!all.TryGetValue(p.Id, out q)) { all[p.Id] = q = p; }
                        if (!q.Units.Contains(w.Unit)) q.Units.Add(w.Unit);
                    }
                    // 오래 꺼 뒀다가 켜서 한 쪽이 모두 새 글이면 다음 쪽도 본다
                    if (l.Count < PageSize || w.Base == 0 || l.Any(p => known.Contains(p.Id) || p.Created < w.Base)) break;
                }
                res.Done[w.Unit] = true;
            }
        }
        catch (Exception ex) { res.Error = ErrText(ex); }
        res.Found = all.Values.ToList();
        return res;
    }

    // ---------- 이전 글 (한 달보다 오래된 것) ----------
    static string OlderKey(string unit, bool dl) { return unit + "|@" + (dl ? "|dl" : ""); }
    static void OlderPos(Dictionary<string, string> st, string key, out int page, out long date)
    {
        string v; page = 0; date = long.MaxValue; if (!st.TryGetValue(key, out v)) return;
        var a = v.Split('|'); int.TryParse(a[0], out page); if (a.Length > 1) long.TryParse(a[1], out date);
    }
    // units = 보고 있는 기체 하나, 또는 [닮은 기체도 보기]면 닮은 기체까지
    public static bool OlderDone(Dictionary<string, string> st, string[] units, bool dl) { return units.All(u => { int p; long d; OlderPos(st, OlderKey(u, dl), out p, out d); return p < 0; }); }
    public static bool NotAsked(Dictionary<string, string> st, string unit, bool dl) { int p; long d; OlderPos(st, OlderKey(unit, dl), out p, out d); return p == 0; }
    // 다운로드순으로 어디까지 빠짐없이 봤나 (이 횟수 이상은 다 있다). long.MaxValue = 아직 안 불러옴, -1 = 끝까지 봄
    public static long DlCutoff(Dictionary<string, string> st, string[] units) { return Cutoff(st, units, true); }
    public static long Cutoff(Dictionary<string, string> st, string[] units, bool dl) { return units.Max(u => { int p; long d; OlderPos(st, OlderKey(u, dl), out p, out d); return p < 0 ? -1 : d; }); }
    // 뒤 스레드에서 돈다. 덜 내려간 기체부터, 새로 보일 글이 15개쯤 모이거나 4번 물어볼 때까지 (닮은 기체는 모두 한 번씩은)
    public static OlderResult LoadOlder(string[] units, Dictionary<string, string> state, HashSet<long> have, bool dl)
    {
        var res = new OlderResult { State = state }; int fresh = 0;
        try
        {
            for (int n = 0; n < 3 + units.Length && (fresh < 15 || (dl || units.Length > 1) && units.Any(u => NotAsked(state, u, dl))); n++)
            {
                string best = null; int page = 0; long bd = -1;
                foreach (var u in units) { int p; long d; OlderPos(state, OlderKey(u, dl), out p, out d); if (p >= 0 && d > bd) { best = u; page = p; bd = d; } }
                if (best == null) break;
                if (n > 0) Thread.Sleep(units.Length > 1 ? PauseMs / 3 : PauseMs);
                List<SkinPost> l; try { l = Query(best, page, 0, dl); } catch { if (units.Length == 1) throw; Thread.Sleep(PauseMs); l = Query(best, page, 0, dl); }   // 여러 기체를 이어서 물을 때는 한 번 더
                res.Asked.Add(best);
                foreach (var p in l) { p.Units = new List<string> { best }; if (have.Add(p.Id)) fresh++; res.Posts.Add(p); }
                state[OlderKey(best, dl)] = l.Count < PageSize ? "-1|0" : (page + 1) + "|" + l.Min(p => dl ? p.Downloads : p.Created);
            }
        }
        catch (Exception ex) { res.Error = ErrText(ex); }
        return res;
    }
    public static void MergeOlder(AlertState st, List<WatchItem> watch, OlderResult r, bool dl)
    {
        foreach (var u in r.Asked) Renew(st, u);
        var by = new Dictionary<long, SkinPost>(); foreach (var p in st.Posts) by[p.Id] = p; var known = new HashSet<long>(st.Known);
        foreach (var p in r.Posts)
        {
            SkinPost q; string unit = p.Units[0]; var w = watch.FirstOrDefault(x => x.Unit == unit);
            if (by.TryGetValue(p.Id, out q)) { if (!q.Units.Contains(unit)) q.Units.Add(unit); if (p.Imgs.Count > 0) q.Imgs = p.Imgs; if (p.Downloads >= 0) q.Downloads = p.Downloads; if (!dl) q.Dl = false; continue; }
            if (w != null && !known.Contains(p.Id) && w.On && w.Base > 0 && p.Created > w.Base - 86400) continue;   // 아직 알리지 않은 새 글은 30분 확인이 알리도록 남겨 둔다
            p.Dl = dl; st.Posts.Add(p); by[p.Id] = p; if (w != null && known.Add(p.Id)) st.Known.Add(p.Id);   // 닮은 기체에서만 본 글은 Known 에 안 넣는다: 내 기체 새 글이면 나중에 알려야 하니까
        }
        foreach (var kv in r.State) if (r.Asked.Contains(kv.Key.Split('|')[0])) st.Older[kv.Key] = kv.Value;
    }
    public static string ErrText(Exception ex)
    {
        var we = ex as WebException;
        if (we != null)
        {
            var hr = we.Response as HttpWebResponse;
            if (hr != null) return Lang.T("워썬더 라이브 사이트가 오류를 냈어요 (", "War Thunder Live returned an error (") + (int)hr.StatusCode + ")";
            if (we.Status == WebExceptionStatus.Timeout) return Lang.T("워썬더 라이브 사이트가 답하지 않아요 (시간 초과)", "War Thunder Live is not answering (timed out)");
            return Lang.T("인터넷에 연결할 수 없어요", "No internet connection");
        }
        return ex.Message;
    }

    // 확인 결과를 목록에 합치고, 알릴 글을 돌려준다
    public static List<SkinPost> Merge(AlertState st, List<WatchItem> watch, CheckResult r, long now)
    {
        var known = new HashSet<long>(st.Known); var news = new List<SkinPost>(); foreach (var w in watch) if (r.Done.ContainsKey(w.Unit)) Renew(st, w.Unit);
        var by = new Dictionary<long, SkinPost>(); foreach (var p in st.Posts) by[p.Id] = p;
        foreach (var p in r.Found)
        {
            // 확인이 중간에 끊긴 기체의 글은 다음 번에 (안 그러면 첫 확인 글이 알림으로 나온다)
            var ws = watch.Where(w => p.Units.Contains(w.Unit) && r.Done.ContainsKey(w.Unit)).ToList();
            if (ws.Count == 0) continue;
            var us = ws.Select(w => w.Unit).ToList(); SkinPost q; bool old = known.Contains(p.Id);
            if (by.TryGetValue(p.Id, out q)) { q.Units = old ? q.Units.Union(us).ToList() : us.Union(q.Units).ToList(); if (p.Imgs.Count > 0) q.Imgs = p.Imgs; if (p.Downloads >= 0) q.Downloads = p.Downloads; q.Dl = false; }
            else if (old) continue;
            else { q = p; q.Units = us; st.Posts.Add(q); by[q.Id] = q; }
            if (old) continue;
            // 하루 여유: 검토가 늦어 뒤늦게 보이는 글
            q.New = ws.Any(w => w.On && w.Base > 0 && q.Created > w.Base - 86400);
            known.Add(q.Id); st.Known.Add(q.Id);
            if (q.New) news.Add(q);
        }
        foreach (var w in watch) if (w.Base == 0 && r.Done.ContainsKey(w.Unit)) w.Base = now;
        return news.OrderByDescending(p => p.Created).ToList();
    }

    public static void NoticeText(List<SkinPost> news, List<WatchItem> watch, out string title, out string text)
    {
        Func<string, string> nm = delegate (string u) { var w = watch.FirstOrDefault(x => x.Unit == u); return w != null ? w.Name : u; };
        if (news.Count == 1) { title = nm(news[0].Units[0]) + Lang.T(" 새 스킨", " - new skin"); text = news[0].Title + Lang.T("\n만든 사람: ", "\nBy: ") + news[0].Author; }
        else
        {
            title = Lang.T("새 스킨 ", "New skins: ") + news.Count + Lang.T("개", "");
            text = string.Join(", ", news.GroupBy(p => p.Units[0]).Select(g => nm(g.Key) + " " + g.Count() + Lang.T("개", ""))) + "\n" + news[0].Title;
        }
        if (title.Length > 60) title = title.Substring(0, 60);
        if (text.Length > 240) text = text.Substring(0, 240);
    }

    // ---------- 받기 ----------
    // 링크와 마지막으로 넘어간 주소가 모두 warthunder.com 일 때만 저장
    public static void Download(string url, string path, long max, Action<int> progress)
    {
        Download(url, delegate { Directory.CreateDirectory(Path.GetDirectoryName(path)); return File.Create(path); }, max, progress);
    }
    static void Download(string url, Func<Stream> open, long max, Action<int> progress)
    {
        if (!GoodHost(url)) throw new InvalidDataException(Lang.T("워썬더 라이브 주소가 아니라서 받지 않았습니다", "Not downloaded: this is not a War Thunder Live address"));
        var r = Req(url);
        using (var resp = (HttpWebResponse)r.GetResponse())
        {
            if (!GoodHost(resp.ResponseUri.ToString())) throw new InvalidDataException(Lang.T("워썬더 라이브 밖의 주소로 넘어가서 받지 않았습니다", "Not downloaded: the link leads outside War Thunder Live"));
            long len = resp.ContentLength, got = 0; int last = -1;
            if (len > max) throw new InvalidDataException(Lang.T("파일이 너무 큽니다", "The file is too large"));
            using (var s = resp.GetResponseStream())
            using (var f = open())
            {
                var buf = new byte[81920]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    f.Write(buf, 0, n); got += n;
                    if (got > max) throw new InvalidDataException(Lang.T("파일이 너무 큽니다", "The file is too large"));
                    if (progress != null && len > 0) { int pc = (int)(got * 100 / len); if (pc != last) { last = pc; progress(pc); } }
                }
            }
            if (len > 0 && got != len) throw new IOException(Lang.T("받다가 끊겼습니다. 다시 눌러 주세요", "The download was cut off. Try again"));
        }
    }

    public static string ThumbPath(string dir, long id) { return Path.Combine(dir, "thumbs", id + ".jpg"); }
    public static string BigPath(string dir, long id) { return Path.Combine(dir, "thumbs", id + "b.jpg"); }
    // 전체화면 카드용 사진: 640x360 안에 자르지 않고 줄여 저장해 두고, 칸 크기에 맞춰서 돌려준다
    static readonly Size BigBox = new Size(640, 360), SmallBox = new Size(320, 180);
    // 예전 판이 잘라서 저장한 사진은 크기가 다르다 -> 새로 받는다
    static bool Fits(Image im, Size box) { return (im.Width == box.Width && im.Height <= box.Height) || (im.Height == box.Height && im.Width <= box.Width); }
    static Image LoadFile(string t) { try { using (var ms = new MemoryStream(File.ReadAllBytes(t))) using (var im = Image.FromStream(ms)) return new Bitmap(im); } catch { return null; } }
    public static bool GoodThumb(Image im) { return Fits(im, SmallBox); }
    // 크게 보기에서 원본이 올 때까지 보여 줄 중간 크기
    public static Image LoadMid(string src) { return Fetch(src.Replace("_lq/", "_mq/")); }
    public static Image LoadBigThumb(string dir, SkinPost p, Size want, bool tall)
    {
        string t = BigPath(dir, p.Id); Image im = File.Exists(t) ? LoadFile(t) : null;
        if ((im == null || !Fits(im, BigBox)) && GoodHost(p.Img))
            try
            {
                // 세로로 긴 사진은 작은 사진(가로 386)으로도 칸을 채우고 남는다 -> 용량이 큰 중간 사진을 받지 않는다
                Image src = null; if (tall) { src = Fetch(p.Img); if (src.Height < BigBox.Height) { src.Dispose(); src = null; } }
                if (src == null) try { src = Fetch(p.Img.Replace("_lq/", "_mq/")); } catch (WebException) { src = Fetch(p.Img); }
                using (src) { var c = Fit(src, BigBox, PixelFormat.Format24bppRgb); if (im != null) im.Dispose(); im = c; }
                try { Directory.CreateDirectory(Path.GetDirectoryName(t)); im.Save(t, ImageFormat.Jpeg); } catch { }
            }
            catch { if (im == null) throw; }
        if (im == null) return null;
        using (im) return Fit(im, want, PixelFormat.Format32bppPArgb);
    }
    static readonly SemaphoreSlim decode = new SemaphoreSlim(2);   // 그림 풀기는 한 번에 2장까지 (게임 중에 CPU 를 많이 쓰지 않게)
    static Image Fetch(string url)
    {
        byte[] data = null; Download(url, delegate { return new Mem(b => data = b); }, 20000000, null);
        decode.Wait(); try { using (var ms = new MemoryStream(data)) using (var im = Image.FromStream(ms)) return new Bitmap(im); } finally { decode.Release(); }
    }
    class Mem : MemoryStream { readonly Action<byte[]> done; bool sent; public Mem(Action<byte[]> d) { done = d; } protected override void Dispose(bool x) { if (!sent) { sent = true; done(ToArray()); } base.Dispose(x); } }
    // 사진 전체가 칸 안에 들어가는 크기 (자르지 않는다)
    public static Size FitSize(Size src, Size box)
    {
        double k = Math.Min((double)box.Width / src.Width, (double)box.Height / src.Height);
        return new Size(Math.Max(1, Math.Min(box.Width, (int)Math.Round(src.Width * k))), Math.Max(1, Math.Min(box.Height, (int)Math.Round(src.Height * k))));
    }
    static Bitmap Fit(Image src, Size box, PixelFormat f)
    {
        var s = FitSize(src.Size, box); var bmp = new Bitmap(s.Width, s.Height, f);
        using (var g = Graphics.FromImage(bmp)) using (var a = new ImageAttributes())
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; a.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(src, new Rectangle(Point.Empty, s), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, a);
        }
        return bmp;
    }
    // 큰 사진 파일은 최근 600개까지만
    public static void TrimBig(string dir)
    {
        try { foreach (var f in new DirectoryInfo(Path.Combine(dir, "thumbs")).GetFiles("*b.jpg").OrderByDescending(x => x.LastWriteTimeUtc).Skip(600)) f.Delete(); } catch { }
    }

    // 목록용 사진: 320x180 안에 자르지 않고 줄인 것. 새로 못 받으면 예전 것을 쓴다
    public static Image LoadThumb(string dir, SkinPost p, bool net)
    {
        string t = ThumbPath(dir, p.Id); Image old = File.Exists(t) ? LoadFile(t) : null;
        if (!net || !GoodHost(p.Img) || (old != null && Fits(old, SmallBox))) return old;
        try
        {
            using (var src = Fetch(p.Img))
            {
                var bmp = Fit(src, SmallBox, PixelFormat.Format24bppRgb);
                try { Directory.CreateDirectory(Path.GetDirectoryName(t)); bmp.Save(t, ImageFormat.Jpeg); } catch { }
                if (old != null) old.Dispose(); return bmp;
            }
        }
        catch { if (old != null) return old; throw; }
    }
    // 큰 사진: 작은 사진 주소의 "_lq" 를 빼면 원본, "_mq" 는 중간 크기. 너무 큰 것은 화면에 맞게 줄인다
    public static Image LoadBig(string src, Action<int> progress)
    {
        Exception last = null;
        foreach (var url in new[] { src.Replace("_lq/", "/"), src.Replace("_lq/", "_mq/"), src }.Distinct())
        {
            string tmp = Path.Combine(Path.GetTempPath(), "wtsel_big_" + Guid.NewGuid().ToString("N"));
            try
            {
                Download(url, tmp, 60000000, progress);
                using (var im = Image.FromFile(tmp))
                {
                    float k = Math.Min(1f, 2560f / Math.Max(im.Width, im.Height));
                    var bmp = new Bitmap(Math.Max(1, (int)(im.Width * k)), Math.Max(1, (int)(im.Height * k)), PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(im, 0, 0, bmp.Width, bmp.Height); }
                    return bmp;
                }
            }
            catch (Exception ex) { last = ex; }
            finally { try { File.Delete(tmp); } catch { } }
        }
        throw last;
    }

    // ---------- 게임 상태 ----------
    public static bool IsBattleTitle(string t) { return new[] { "전투 중", "대기 중", "시험 비행", "In battle", "Waiting for", "Test Flight" }.Any(k => (t ?? "").IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0); }
    public static bool? TestBattle;   // 점검용
    public static bool InBattle()
    { if (TestBattle != null) return TestBattle.Value;
        foreach (var p in Process.GetProcessesByName("aces")) using (p) try { if (IsBattleTitle(p.MainWindowTitle)) return true; } catch { }
        return false;
    }

    // ---------- 윈도우 시작할 때 같이 켜기 (사용자가 체크할 때만) ----------
    public static string StartupLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "워썬더 모드 매니저.lnk"); } }
    public static void MakeShortcut(string lnk, string exe)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
        object s = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
        var st = s.GetType();
        Action<string, string> set = delegate (string k, string v) { st.InvokeMember(k, BindingFlags.SetProperty, null, s, new object[] { v }); };
        set("TargetPath", exe); set("Arguments", "--tray"); set("WorkingDirectory", Path.GetDirectoryName(exe));
        st.InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
    }

    // 점검용: --alert-test <자료 폴더> <결과.txt> [api 주소] [사진 수]
    public static void Test(string dir, string outTxt, string api, int thumbs)
    {
        var sb = new StringBuilder();
        try
        {
            if (!string.IsNullOrEmpty(api) && api != "-") ApiUrl = api;
            var ws = LoadWatch(dir); var st = LoadState(dir);
            var must = ws.Where(w => w.On || !st.Exact.Contains(w.Unit)).ToList(); var r = Check(must, new HashSet<long>(st.Known));
            var news = Merge(st, must, r, Unix(DateTime.UtcNow));
            SaveState(dir, st); SaveWatch(dir, ws);
            sb.AppendLine("오류: " + (r.Error ?? "없음")); sb.AppendLine("본 글 " + r.Found.Count + ", 목록 " + st.Posts.Count + ", 새 글 " + news.Count);
            if (news.Count > 0) { string a, b; NoticeText(news, ws, out a, out b); sb.AppendLine("알림: [" + a + "] " + b.Replace("\n", " / ")); }
            foreach (var w in ws) sb.AppendLine((w.On ? "켬 " : "끔 ") + w.Unit + " 기준=" + w.Base + " 글=" + st.Posts.Count(p => p.Units.Contains(w.Unit)));
            foreach (var p in st.Posts.Take(30)) sb.AppendLine((p.New ? "NEW " : "    ") + p.Id + " " + Local(p.Created).ToString("MM-dd HH:mm") + " [" + string.Join(",", p.Units) + "] " + p.Title + " | " + p.Author + " | " + p.FileName + " zip=" + p.IsZip());
            foreach (var p in st.Posts.Take(thumbs)) try { using (var im = LoadThumb(dir, p, true)) sb.AppendLine("사진 " + p.Id + " " + (im == null ? "없음" : im.Width + "x" + im.Height)); } catch (Exception ex) { sb.AppendLine("사진 오류 " + p.Id + " " + ex.Message); }
        }
        catch (Exception ex) { sb.AppendLine("예외 " + ex); }
        File.WriteAllText(outTxt, sb.ToString(), new UTF8Encoding(false));
    }
}

// ======================= 크게 보기 창 =======================
class PostViewer : Form
{
    class Canvas : Control
    {
        public Image Pic; public string Note;
        public Canvas() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Color.FromArgb(12, 14, 16); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            if (Pic != null)
            {
                float k = Math.Min((float)Width / Pic.Width, (float)Height / Pic.Height), w = Pic.Width * k, h = Pic.Height * k;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(Pic, (Width - w) / 2, (Height - h) / 2, w, h);
            }
            if (Note == null) return;
            var sz = TextRenderer.MeasureText(g, Note, Font); var r = new Rectangle((Width - sz.Width) / 2 - 16, Height - sz.Height - 34, sz.Width + 32, sz.Height + 16);
            Gfx.Fill(g, Color.FromArgb(210, 12, 14, 16), r, 8);
            TextRenderer.DrawText(g, Note, Font, r, MainForm.CFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    readonly Canvas canvas = new Canvas { Dock = DockStyle.Fill }; readonly Label title, sub, count; readonly Button prev, next, site, close;
    readonly Dictionary<int, Image> pics = new Dictionary<int, Image>(); readonly HashSet<int> loading = new HashSet<int>(); readonly Dictionary<int, string> notes = new Dictionary<int, string>();
    readonly List<string> urls; readonly Image small; int idx;
    public readonly SkinPost Post;
    public int Index { get { return idx; } }
    public int Count { get { return urls.Count; } }
    public bool Loaded { get { return pics.ContainsKey(idx); } }
    public string Info { get { return Loaded ? pics[idx].Width + "x" + pics[idx].Height : canvas.Note; } }
    public Button SiteButton { get { return site; } }
    protected override bool ShowWithoutActivation { get { return MainForm.NoActivate; } }

    public PostViewer(SkinPost p, string subText, float sc, Func<string, Action, int, Button> btn, Action<Button> primary, Action openSite)
    {
        Post = p; urls = p.Imgs != null && p.Imgs.Count > 0 ? p.Imgs : new List<string> { p.Img }; small = p.Thumb ?? (p.Big != null ? new Bitmap(p.Big) : null);
        Func<int, int> S = v => (int)(v * sc + 0.5f);
        Text = Lang.T("크게 보기", "Enlarge"); Font = new Font("맑은 고딕", 10f); BackColor = MainForm.CPanel; ForeColor = MainForm.CFg; ShowInTaskbar = false; MinimizeBox = false; KeyPreview = true; MinimumSize = new Size(S(640), S(460));
        var top = new Panel { Dock = DockStyle.Top, Height = S(68), Padding = new Padding(S(18), S(10), S(18), S(6)) };
        title = new Label { Dock = DockStyle.Top, Height = S(29), Text = p.Title, AutoEllipsis = true, UseMnemonic = false, Font = new Font("맑은 고딕", 13f, FontStyle.Bold) };
        sub = new Label { Dock = DockStyle.Fill, Text = subText, AutoEllipsis = true, UseMnemonic = false, ForeColor = MainForm.CSub, Font = new Font("맑은 고딕", 9.5f) };
        top.Controls.Add(sub); top.Controls.Add(title);
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = S(62) };
        var l = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new Padding(S(16), S(12), 0, 0) };
        prev = btn(Lang.T("◀ 이전", "◀ Previous"), delegate { Go(idx - 1); }, S(90)); next = btn(Lang.T("다음 ▶", "Next ▶"), delegate { Go(idx + 1); }, S(90));
        count = new Label { AutoSize = false, Size = new Size(S(100), S(38)), TextAlign = ContentAlignment.MiddleCenter, ForeColor = MainForm.CSub, Margin = new Padding(0, 0, S(8), 0) };
        l.Controls.Add(prev); l.Controls.Add(count); l.Controls.Add(next); l.Visible = urls.Count > 1;
        var r = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new Padding(0, S(12), S(8), 0) };
        site = btn(Lang.T("사이트 이동", "Open website"), openSite, S(140)); primary(site); close = btn(Lang.T("닫기", "Close"), Close, S(90));
        r.Controls.Add(site); r.Controls.Add(close);
        bottom.Controls.Add(l); bottom.Controls.Add(r);
        canvas.Font = Font;
        Controls.Add(canvas); Controls.Add(top); Controls.Add(bottom);
        Shown += delegate { Go(0); site.Focus(); };
    }

    readonly Dictionary<int, Image> mids = new Dictionary<int, Image>();
    public bool HasMid { get { return mids.ContainsKey(idx); } }
    public void Go(int i)
    {
        if (i < 0 || i >= urls.Count) return;
        idx = i; prev.Enabled = i > 0; next.Enabled = i < urls.Count - 1; count.Text = Lang.T("사진 ", "Picture ") + (i + 1) + " / " + urls.Count;
        LoadPic(i); Draw();
    }
    // 중간 크기를 먼저 보여 주고, 원본이 오면 바꾼다. 보고 있는 사진이 다 오면 다음 사진을 미리 받는다
    void LoadPic(int i)
    {
        if (i >= urls.Count || pics.ContainsKey(i) || !loading.Add(i)) return;
        notes[i] = Lang.T("사진을 불러오는 중…", "Loading the picture…"); string u = urls[i];
        if (!mids.ContainsKey(i)) ThreadPool.QueueUserWorkItem(delegate
        {
            Image m = null; try { m = AlertCore.LoadMid(u); } catch { }
            if (m != null && !Ui(delegate { if (pics.ContainsKey(i) || mids.ContainsKey(i)) m.Dispose(); else { mids[i] = m; Draw(); } })) m.Dispose();
        });
        ThreadPool.QueueUserWorkItem(delegate
        {
            Image im = null; string err = null;
            try { im = AlertCore.LoadBig(u, delegate (int pc) { Ui(delegate { if (loading.Contains(i)) { notes[i] = (mids.ContainsKey(i) ? Lang.T("더 선명한 사진을 불러오는 중… ", "Loading a sharper picture… ") : Lang.T("사진을 불러오는 중… ", "Loading the picture… ")) + pc + "%"; if (idx == i) Draw(); } }); }); }
            catch (Exception ex) { err = AlertCore.ErrText(ex); }
            bool sent = Ui(delegate
            {
                loading.Remove(i);
                if (im != null) { pics[i] = im; notes.Remove(i); } else notes[i] = Lang.T("큰 사진을 불러오지 못했어요 (", "Could not load the large picture (") + err + ")";
                if (idx == i) { Draw(); if (im != null) LoadPic(i + 1); }
                Image old; if (im != null && mids.TryGetValue(i, out old)) { mids.Remove(i); old.Dispose(); }
            });
            if (!sent && im != null) im.Dispose();
        });
    }
    void Draw()
    {
        Image im, mid; string n; pics.TryGetValue(idx, out im); mids.TryGetValue(idx, out mid); notes.TryGetValue(idx, out n);
        canvas.Pic = im ?? mid ?? (idx == 0 ? small : null); canvas.Note = n; canvas.Invalidate();
    }
    bool Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) { BeginInvoke(a); return true; } } catch { } return false; }

    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        if (k == Keys.Escape) { Close(); return true; }
        if (k == Keys.Left || k == Keys.Right) { Go(idx + (k == Keys.Left ? -1 : 1)); return true; }
        return base.ProcessCmdKey(ref m, k);
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e); canvas.Pic = null; foreach (var im in pics.Values.Concat(mids.Values)) im.Dispose(); pics.Clear(); mids.Clear();
    }
}

// ======================= 전체화면용 큰 사진 카드 격자 =======================
// 항목은 글 목록(ListBox)의 것을 그대로 쓴다. 마지막 '더 불러오기' 줄은 한 줄을 다 차지한다
class CardGrid : Control
{
    public IList Items; public int Selected = -1; public Action<Graphics, Rectangle, int, bool> DrawCard; public Action<int> Pick, Open; public Func<int, Point, Rectangle, bool> Press; public Action Scrolled;
    readonly VScrollBar bar = new VScrollBar { Dock = DockStyle.Right, Visible = true }; readonly float sc; int top;
    int S(int v) { return (int)(v * sc + 0.5f); }
    public CardGrid(float sc)
    {
        this.sc = sc; DarkTheme.Apply(bar); Controls.Add(bar); bar.Scroll += delegate (object s, ScrollEventArgs e) { SetTop(e.NewValue); };
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true;
    }
    int Gap { get { return S(14); } }
    int W { get { return Math.Max(S(200), Width - bar.Width); } }
    public int Cols { get { return Math.Max(2, W / S(460)); } }
    int CardW { get { return (W - Gap * (Cols - 1) - S(6)) / Cols; } }
    public Size PicSize { get { return new Size(CardW, CardW * 9 / 16); } }
    int CardH { get { return PicSize.Height + S(82); } }
    int Cards { get { int n = Items.Count; return n > 0 && Items[n - 1] is MoreRow ? n - 1 : n; } }
    int Rows { get { return (Cards + Cols - 1) / Cols; } }
    int Total { get { return Rows * (CardH + Gap) + (Items.Count > Cards ? S(60) : 0); } }
    int MaxTop { get { return Math.Max(0, Total - Height); } }
    public int Top0 { get { return top; } }
    public Rectangle RectOf(int i)
    {
        if (i >= Cards) return new Rectangle(0, Rows * (CardH + Gap) - top, W, S(60));
        return new Rectangle((i % Cols) * (CardW + Gap), (i / Cols) * (CardH + Gap) - top, CardW, CardH);
    }
    public int At(Point p) { foreach (int i in VisibleItems()) if (RectOf(i).Contains(p)) return i; return -1; }
    public IEnumerable<int> VisibleItems()
    {
        for (int i = Math.Max(0, top / (CardH + Gap)) * Cols; i < Cards && RectOf(i).Y < Height; i++) yield return i;
        if (Items.Count > Cards && RectOf(Cards).Y < Height) yield return Cards;
    }
    // 보이는 것 먼저, 그다음 아래 두 줄과 위 한 줄 (미리 불러오기)
    public List<int> NearItems()
    {
        var l = VisibleItems().Where(i => i < Cards).ToList(); if (l.Count == 0) return l;
        int a = l[0], b = l[l.Count - 1];
        for (int i = b + 1; i <= b + Cols * 2 && i < Cards; i++) l.Add(i);
        for (int i = a - 1; i >= Math.Max(0, a - Cols); i--) l.Add(i);
        return l;
    }
    public void SetTop(int v)
    {
        top = Math.Max(0, Math.Min(MaxTop, v)); Sync(); Invalidate(); if (Scrolled != null) Scrolled();
    }
    public void Sync()
    {
        if (top > MaxTop) top = MaxTop;
        bar.Enabled = MaxTop > 0; bar.Maximum = Math.Max(0, Total - 1); bar.LargeChange = Math.Max(1, Math.Min(Height, Math.Max(1, Total))); bar.SmallChange = S(150);
        int v = Math.Min(top, Math.Max(0, bar.Maximum - bar.LargeChange + 1)); if (bar.Value != v) bar.Value = v;
    }
    public void Show(int i) { if (i < 0 || i >= Items.Count) return; var r = RectOf(i); if (r.Y < 0) SetTop(top + r.Y); else if (r.Bottom > Height) SetTop(top + r.Bottom - Height); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (Items != null && Height > 0) Sync(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); SetTop(top - e.Delta * S(170) / 120); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus(); int i = At(e.Location); if (i < 0 || e.Button != MouseButtons.Left) return;
        Pick(i); Press(i, e.Location, RectOf(i));
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e); int i = At(e.Location); if (i >= 0 && i < Cards && e.Button == MouseButtons.Left && !OnButton(e.Location, RectOf(i)) && !(HasDel(i) && DelOf(RectOf(i)).Contains(e.Location))) Open(i);
    }
    // 카드 오른쪽 아래 [받아서 넣기] 자리
    public Rectangle ButtonOf(Rectangle c) { return new Rectangle(c.Right - S(126), c.Bottom - S(44), S(114), S(32)); }
    public Rectangle DelOf(Rectangle c) { var b = ButtonOf(c); return new Rectangle(b.X - S(66), b.Y, S(60), b.Height); }   // 그 왼쪽 [삭제] 자리 (넣은 스킨만)
    public Func<int, bool> HasDel;
    public bool OnButton(Point p, Rectangle c) { return ButtonOf(c).Contains(p); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); int n = Selected;
        switch (e.KeyCode)
        {
            case Keys.Left: n--; break; case Keys.Right: n++; break; case Keys.Up: n -= Cols; break; case Keys.Down: n += Cols; break;
            case Keys.PageDown: SetTop(top + Height * 9 / 10); return; case Keys.PageUp: SetTop(top - Height * 9 / 10); return;
            case Keys.Home: n = 0; break; case Keys.End: n = Cards - 1; break;
            case Keys.Enter: if (Selected >= 0 && Selected < Cards) Open(Selected); return;
            default: return;
        }
        e.Handled = true; if (e.KeyCode == Keys.Down && n >= Cards) { SetTop(MaxTop); n = Cards - 1; }
        if (n >= 0 && n < Cards) { Pick(n); Show(n); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor); if (Items == null) return;
        foreach (int i in VisibleItems().ToList()) { var r = RectOf(i); if (r.IntersectsWith(e.ClipRectangle)) DrawCard(e.Graphics, r, i, i == Selected); }
    }
}

// ======================= 새 스킨 알림 화면 =======================// 왼쪽 목록의 묶음 줄 (전체 / 공중 / 지상, 또는 그 안의 한 나라)
class KindRow { public int Kind; public string Nation; public override string ToString() { return Lang.Nation(Nation) ?? (Kind == 0 ? Lang.T("전체", "All") : Kind == 1 ? Lang.T("공중 전체", "All aircraft") : Lang.T("지상 전체", "All ground vehicles")); } }

partial class MainForm
{
    const int AlertPage = 4, CheckMinutes = 30, RetryMinutes = 5;
    public static bool StartHidden;    // --tray: 창 없이 작업 표시줄 아이콘으로 시작
    public static bool TrayTest;       // 점검용: 화면 밖에서 닫기 -> 숨기기 -> 다시 열기
    static bool TrayOn { get { return !NoActivate || TrayTest; } }

    string alertDir; List<WatchItem> watch = new List<WatchItem>(); AlertState alertState = new AlertState();
    DarkList wList, pList; Header aHead; Label aInfo; Button aOpenBtn, aBigBtn, aCheckBtn;  CheckBox aStartup; bool loadingStartup;
    NotifyIcon tray; System.Windows.Forms.Timer alertTimer; DateTime nextCheck = DateTime.MaxValue, lastOk = DateTime.MinValue; string alertError; Button[] aKind;
    int postKind, viewKind; string viewUnit, viewNation; Button aAlertBtn, aTwinBtn, aTwinPick; bool twinOn;   // twinOn = [닮은 기체도 보기]. 다른 기체를 고르면 꺼진다
    CardGrid grid; bool bigView;   // 전체화면이면 글 목록 대신 큰 사진 카드
    readonly HashSet<long> bigTried = new HashSet<long>();
    readonly MoreRow moreRow = new MoreRow(); bool olderBusy, olderAsked; string olderError; bool autoOlder = true, sortDl; Button[] aSort;   // 목록 맨 아래가 보이면 이전 글을 이어서 불러온다
    readonly Dictionary<object, long[]> rowStat = new Dictionary<object, long[]>();   /* 왼쪽 줄마다 { 글 수, 다운로드, 새 글 있음 } */ bool fillingWatch; Label aEmpty; PostViewer viewer;   // 종류 0 전체 1 공중 2 지상. postKind = 위 단추, viewKind = 고른 묶음, viewUnit = 고른 기체 (null = 묶음)
    public static Action<string> OpenUrl = delegate (string u) { Process.Start(u); };
    const int ThumbMax = 6; int thumbActive;   // 동시에 받는 사진 수
    bool checking, thumbAsked, realExit, trayTold; SkinPost downloading;
    readonly HashSet<long> thumbTried = new HashSet<long>();
    readonly List<SkinPost> pendingNotice = new List<SkinPost>();
    readonly List<KeyValuePair<SkinPost, string>> ready = new List<KeyValuePair<SkinPost, string>>();   // 다 받았지만 아직 안 넣은 zip
    Action balloonClick;

    // ---------- 하나만 켜지게 ----------
    static Mutex oneMutex; static EventWaitHandle showEvent;
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    static string InstanceName { get { return "WTSelector_" + ((uint)AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\').ToLowerInvariant().GetHashCode()).ToString("X8"); } }
    // 이미 켜져 있으면 그 창을 보이게 하고 false
    public static bool TakeSingleInstance(bool quiet, bool wait = false)
    {
        bool mine; oneMutex = new Mutex(true, InstanceName, out mine);
        showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + "_show");
        if (!mine && wait) { try { mine = oneMutex.WaitOne(15000); } catch (AbandonedMutexException) { mine = true; } if (mine) return true; }   // 언어를 바꿔 다시 켤 때: 먼저 것이 끝나기를 기다린다
        if (!mine && !quiet && EndOldVersion())
        {
            try { mine = oneMutex.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
            if (mine) return true;
        }
        if (!mine && !quiet) { try { AllowSetForegroundWindow(-1); } catch { } showEvent.Set(); }
        return mine;
    }

    // 프로그램 파일을 새 버전으로 바꾼 뒤에도 이전 버전이 (아이콘으로) 켜져 있으면, 물어보고 끝낸다
    public static Func<bool> AskReplace = delegate { return MessageBox.Show(Lang.T("새 버전이 준비됐는데 이전 버전이 아직 켜져 있어요.\n이전 버전을 끝내고 새 버전을 열까요?", "A new version is ready, but the old one is still running.\nClose the old version and open the new one?"), Lang.T("워썬더 모드 매니저", "War Thunder Mod Manager"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; };
    static bool EndOldVersion()
    {
        try
        {
            var me = Process.GetCurrentProcess(); var built = File.GetLastWriteTime(Application.ExecutablePath);
            var olds = Process.GetProcessesByName(me.ProcessName).Where(p => { try { return p.Id != me.Id && p.StartTime < built; } catch { return false; } }).ToList();
            if (olds.Count == 0 || !AskReplace()) return false;
            foreach (var p in olds) { p.Kill(); p.WaitForExit(5000); }
            return true;
        }
        catch { return false; }
    }
    void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } }

    void InitAlert()
    {
        Activated += delegate { if (ready.Count > 0 || failText != null) Ui(ShowWaiting); };
        if (TrayOn)
        {
            tray = new NotifyIcon { Text = Lang.T("워썬더 모드 매니저", "War Thunder Mod Manager"), Visible = true };
            try { tray.Icon = new Icon(Icon, SystemInformation.SmallIconSize); } catch { tray.Icon = SystemIcons.Application; }
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = CField, ForeColor = CFg, Font = new Font("맑은 고딕", 10f), ShowImageMargin = false };
            m.Items.Add(Lang.T("열기", "Open"), null, delegate { ShowFromTray(-1); });
            m.Items.Add(Lang.T("새 스킨 지금 확인", "Check for new skins now"), null, delegate { StartCheck(true); });
            m.Items.Add(Lang.T("종료", "Exit"), null, delegate { ExitApp(); });
            foreach (ToolStripItem it in m.Items) { it.ForeColor = CFg; it.Padding = new Padding(S(6), S(5), S(6), S(5)); }
            tray.ContextMenuStrip = m;
            tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowFromTray(-1); };
            tray.BalloonTipClicked += delegate { var a = balloonClick; balloonClick = null; if (a != null) a(); };
            if (showEvent != null)
            {
                var th = new Thread(delegate () { while (true) { showEvent.WaitOne(); Ui(delegate { ShowFromTray(-1); }); } }) { IsBackground = true };
                th.Start();
            }
        }
        if (NoActivate) return;
        // 바꾸기 전 실행 파일이 남아 있으면 휴지통으로
        string oldExe = Path.Combine(root, Path.GetFileNameWithoutExtension(Application.ExecutablePath) + "_이전.exe");
        try { if (File.Exists(oldExe)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(oldExe, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { }
        nextCheck = DateTime.Now.AddSeconds(5);
        alertTimer = new System.Windows.Forms.Timer { Interval = 10000 };
        alertTimer.Tick += delegate { try { AlertTick(); } catch { } };
        alertTimer.Start();
        LoadThumbs();
    }

    // 창을 닫을 때: 알림 받을 기체가 있으면 끄지 않고 아이콘으로 남는다. true = 닫지 않음
    bool HideInsteadOfClose(CloseReason why)
    {
        if (!TrayOn || realExit || why != CloseReason.UserClosing || !watch.Any(w => w.On)) return false;
        ReadAll(); if (viewer != null) viewer.Close(); Hide();
        if (!trayTold && !TrayTest)
        {
            trayTold = true;
            string mark = Path.Combine(alertDir, "tray_told.txt");
            if (!File.Exists(mark))
            {
                try { File.WriteAllText(mark, "1"); } catch { }
                Balloon(Lang.T("워썬더 모드 매니저", "War Thunder Mod Manager"), Lang.T("새 스킨을 계속 확인하고 있어요. 완전히 끄려면 이 아이콘을 오른쪽 클릭 → 종료", "Still checking for new skins. To close it completely, right-click this icon → Exit"), delegate { ShowFromTray(-1); });
            }
        }
        return true;
    }
    void ExitApp() { realExit = true; Close(); }
    public void TestExit() { ExitApp(); }
    // 점검용: 보이는 줄의 사진만 받는지, 공중/지상 거르기
    public string TestThumbs(string png)
    {
        var sb = new StringBuilder(); ShowPage(AlertPage);
        foreach (int step in new[] { 0, 1, 2 })
        {
            if (step == 1) pList.TopIndex = 60; if (step == 2) SetKind(2);
            using (var bmp = new Bitmap(Width, Height))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                var until = DateTime.Now.AddSeconds(8); while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(20); }
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height)); bmp.Save(png + step + ".png");
            }
            sb.Append("사진 " + alertState.Posts.Count(p => p.Thumb != null) + "/" + alertState.Posts.Count + " 왼쪽 " + wList.Items.Count + "줄 글 " + pList.Items.Count + "개; ");
        }
        SetKind(0); return sb.ToString();
    }
    // 점검용: 첫 기체를 실제 클릭 메시지로 고르고 [알림 끄기/켜기] 를 누른다
    static void SendClick(Control c, int x, int y, bool dbl)
    {
        var p = (IntPtr)((y << 16) | (x & 0xFFFF)); SendMessage(c.Handle, 0x201, (IntPtr)1, p); SendMessage(c.Handle, 0x202, IntPtr.Zero, p);
        if (dbl) { SendMessage(c.Handle, 0x203, (IntPtr)1, p); SendMessage(c.Handle, 0x202, IntPtr.Zero, p); }
    }
    void ClickRow(object item)
    {
        int i = wList.Items.IndexOf(item); wList.TopIndex = Math.Max(0, i - 3); var r = wList.GetItemRectangle(i);
        SendClick(wList, S(40), r.Y + r.Height / 2, false);
    }
    public string TestClick()
    {
        ShowPage(AlertPage); Application.DoEvents(); bool a = watch[0].On; ClickRow(watch[0]); string v = viewUnit; aAlertBtn.PerformClick();
        return a + " -> " + watch[0].On + ", 저장=" + AlertCore.LoadWatch(alertDir)[0].On + ", 단추=" + aAlertBtn.Text + ", 보기 그대로=" + (v == viewUnit) + ", 투명도=" + Opacity;
    }
    static void Pump(Func<bool> until, int ms) { var t = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < t && !until()) { Application.DoEvents(); Thread.Sleep(10); } }
    static void Shot(Form f, string png) { using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height)); b.Save(png); } }
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    // 점검용: 기체별 거르기, 두 번 눌러 크게 보기, 사이트 이동 주소
    public string TestView(string png)
    {
        var sb = new StringBuilder(); string url = null; OpenUrl = delegate (string u) { url = u; };
        autoOlder = false; ShowPage(AlertPage); SetKind(0); Pump(() => false, 6000); Shot(this, png + "_all.png");
        int bad = 0; string on = string.Concat(watch.Select(w => w.On ? "1" : "0"));
        foreach (var w in watch.ToList())
        {
            ClickRow(w); var shown = pList.Items.OfType<SkinPost>().ToList();
            bool ok = viewUnit == w.Unit && shown.All(p => p.Units.Contains(w.Unit)) && shown.Count == alertState.Posts.Count(p => !p.Dl && p.Units.Contains(w.Unit)) && aHead.Text == w.Name && pList.Items.Count == shown.Count + 1;
            if (!ok) bad++; sb.AppendLine((ok ? "  맞음 " : "  틀림 ") + w.Name + " " + shown.Count + "개");
        }
        sb.AppendLine("기체별 거르기 틀림=" + bad + ", 알림 켜짐 그대로=" + (on == string.Concat(watch.Select(w => w.On ? "1" : "0"))));
        var multi = alertState.Posts.Where(p => p.Units.Count(u => watch.Any(w => w.Unit == u)) > 1).ToList(); int miss = 0;
        foreach (var p in multi) foreach (var u in p.Units) { var w = watch.FirstOrDefault(x => x.Unit == u); if (w == null) continue; ClickRow(w); if (!pList.Items.Contains(p)) miss++; }
        sb.AppendLine("여러 기체 글 " + multi.Count + "개, 빠진 곳 " + miss);
        foreach (int k in new[] { 1, 2, 0 })
        {
            SetKind(k); Shot(this, png + "_kind" + k + ".png");
            Func<string, int> want = nat => alertState.Posts.Count(p => !p.Dl && p.Units.Any(u => watch.Any(w => w.Unit == u && (k == 0 || w.Ground == (k == 2)) && (nat == null || w.Nation == nat))));
            foreach (var r in wList.Items.Cast<object>().OfType<KindRow>().ToList())
            {
                ClickRow(wList.Items.Cast<object>().OfType<KindRow>().First(x => x.Nation == r.Nation));
                int cars = watch.Count(w => (k == 0 || w.Ground == (k == 2)) && (r.Nation == null || w.Nation == r.Nation));
                sb.AppendLine("  " + (pList.Items.OfType<SkinPost>().Count() == want(r.Nation) && cars > 0 && viewNation == r.Nation ? "맞음 " : "틀림 ") + aHead.Text + ": 기체 " + cars + ", 글 " + pList.Items.OfType<SkinPost>().Count());
            }
            sb.AppendLine("왼쪽 기체 수 맞음=" + (wList.Items.Cast<object>().OfType<WatchItem>().Count() == watch.Count(w => k == 0 || w.Ground == (k == 2))));
        }
        sb.AppendLine("다운로드 횟수 아는 글 " + alertState.Posts.Count(p => p.Downloads >= 0) + "/" + alertState.Posts.Count + ", F-15EX 합계 " + AlertCore.Count(DownloadSum(alertState.Posts.Where(p => p.Units.Contains("f_15ex")))));
        aKind[2].PerformClick(); Pump(() => false, 3000); sb.AppendLine("[지상] 단추: 왼쪽 " + wList.Items.Count + "줄, 글 " + pList.Items.Count + "개"); Shot(this, png + "_ground.png");
        aKind[0].PerformClick();
        var none = watch.FirstOrDefault(w => !alertState.Posts.Any(p => p.Units.Contains(w.Unit))); if (none != null) { ClickRow(none); Shot(this, png + "_empty.png"); }

        var post = alertState.Posts.Where(p => !p.Dl && p.Imgs.Count > 2).OrderByDescending(p => p.Created).First(); var pw = watch.First(w => post.Units.Contains(w.Unit)); ClickRow(pw);
        int row = pList.Items.IndexOf(post); pList.TopIndex = row; Pump(() => false, 3000); Shot(this, png + "_one.png");
        var rr = pList.GetItemRectangle(row); SendClick(pList, S(200), rr.Y + S(40), true);
        sb.AppendLine("두 번 누름: 창=" + (viewer != null) + ", 같은 글=" + (viewer != null && viewer.Post == post) + ", 보임=" + viewer.Visible);
        double gap = 0; var last = DateTime.Now; Application.DoEvents(); Shot(viewer, png + "_v0.png"); last = DateTime.Now;
        Pump(delegate { gap = Math.Max(gap, (DateTime.Now - last).TotalMilliseconds); last = DateTime.Now; return viewer.Loaded; }, 30000);
        sb.AppendLine("큰 사진 " + viewer.Info + " (작은 사진 224x140), 불러오는 동안 가장 긴 멈춤 " + (int)gap + "ms"); Pump(() => false, 200); Shot(viewer, png + "_v1.png");
        viewer.SiteButton.PerformClick(); sb.AppendLine("사이트 이동 주소=" + url + ", 맞음=" + (url == "https://live.warthunder.com/post/" + post.Id + "/"));
        PostMessage(viewer.SiteButton.Handle, 0x100, (IntPtr)0x27, IntPtr.Zero); Pump(() => viewer.Index == 1 && viewer.Loaded, 30000);
        sb.AppendLine("→ 키: 사진 " + (viewer.Index + 1) + "/" + viewer.Count + " " + viewer.Info); Pump(() => false, 200); Shot(viewer, png + "_v2.png");
        var v0 = viewer; PostMessage(viewer.SiteButton.Handle, 0x100, (IntPtr)0x1B, IntPtr.Zero); Pump(() => viewer == null, 3000); sb.AppendLine("Esc: 닫힘=" + (viewer == null && v0.IsDisposed) + ", 본 창 보임=" + Visible);
        var few = watch.FirstOrDefault(w => { int c = alertState.Posts.Count(p => p.Units.Contains(w.Unit)); return c == 1 || c == 2; });
        if (few != null) { ClickRow(few); SendClick(pList, S(200), pList.ClientSize.Height - S(10), true); sb.AppendLine("빈 곳 두 번 누름 (" + few.Name + "): 창 안 열림=" + (viewer == null)); }
        var jump = alertState.Posts.First(p => !p.Dl && p.Units.All(u => few == null || u != few.Unit)); SelectPost(jump.Id); sb.AppendLine("알림에서 열기: 글 선택됨=" + (pList.SelectedItem == jump));
        return sb.ToString();
    }
    // 점검용: 목록을 끝까지 내리며 이전 글 불러오기
    public string TestOlder(string png, string unit, int want, bool dl)
    {
        var sb = new StringBuilder(); ShowPage(AlertPage); var w = watch.First(x => x.Unit == unit); int recent = alertState.Posts.Count(p => p.Units.Contains(unit)), known = alertState.Known.Count;
        if (dl) { aSort[1].PerformClick(); var g = pList.Items.OfType<SkinPost>().ToList(); sb.AppendLine("전체 보기 다운로드순=" + g.Zip(g.Skip(1), (x, y) => x.Downloads >= y.Downloads).All(x => x) + " " + g.Count + "개"); }
        ClickRow(w); var t0 = DateTime.Now; double gap = 0; var last = DateTime.Now; int step = 0, before = -1;
        Func<List<SkinPost>> now = () => pList.Items.OfType<SkinPost>().ToList();
        while ((DateTime.Now - t0).TotalSeconds < 50 && (now().Count < want || (dl && AlertCore.DlCutoff(alertState.Older, new[] { w.Unit }) == long.MaxValue)) && !(AlertCore.OlderDone(alertState.Older, new[] { w.Unit }, dl) && !olderBusy) && olderError == null)
        {
            if (!olderBusy && now().Count != before) { before = now().Count; step++; pList.TopIndex = pList.Items.Count - 1; Shot(this, png + "_step.png");   /* 화면 밖 창은 스스로 그리지 않아서 직접 그리게 한다 */ last = DateTime.Now; }
            Application.DoEvents(); gap = Math.Max(gap, (DateTime.Now - last).TotalMilliseconds); Thread.Sleep(10); last = DateTime.Now;
        }
        var l = now(); sb.AppendLine(w.Name + ": 한 달 " + recent + "개 -> " + l.Count + "개, 끝=" + AlertCore.OlderDone(alertState.Older, new[] { w.Unit }, dl) + ", 오류=" + (olderError ?? "없음") + ", " + (int)(DateTime.Now - t0).TotalSeconds + "초, 가장 긴 멈춤 " + (int)gap + "ms");
        sb.AppendLine("중복 없음=" + (l.Select(p => p.Id).Distinct().Count() == l.Count) + ", 순서 맞음=" + l.Zip(l.Skip(1), (x, y) => dl ? x.Downloads >= y.Downloads : x.Created >= y.Created).All(x => x) + ", 앞 횟수 " + string.Join(" ", l.Take(30).Select(p => p.Downloads)) + ", 새 글 표시 없음=" + !l.Any(p => p.New) + ", 가장 오래된 " + (l.Count > 0 ? AlertCore.Local(l[l.Count - 1].Created).ToString("yyyy-MM-dd") : "-") + ", 다운로드 " + AlertCore.Count(DownloadSum(l)));
        var re = AlertCore.LoadState(alertDir); sb.AppendLine("저장 뒤 다시 읽어도 같음=" + (re.Posts.Count == alertState.Posts.Count && re.Older.Count == alertState.Older.Count));
        int at = pList.TopIndex; pList.TopIndex = dl ? 0 : Math.Max(0, l.Count - 5); Pump(() => false, 2500); Shot(this, png + "_older.png");
        ClickRow(watch.First(x => x.Unit != unit)); ClickRow(w); sb.AppendLine("다른 기체 갔다 와도 그대로=" + (now().Count == l.Count)); autoOlder = false;
        if (dl) { aSort[0].PerformClick(); var c = now(); sb.AppendLine("최신순으로 돌아오면 " + c.Count + "개 (처음 한 달 " + recent + "개), 순서 맞음=" + c.Zip(c.Skip(1), (x, y) => x.Created >= y.Created).All(x => x)); } return sb.ToString();
    }
    // 점검용: 닮은 기체도 보기 (실제 사이트)
    public string TestTwin(string png, string unit)
    {
        var sb = new StringBuilder(); ShowPage(AlertPage); bad = 0; tl.Length = 0; var w = watch.First(x => x.Unit == unit); ClickRow(w); Func<List<SkinPost>> now = () => pList.Items.OfType<SkinPost>().ToList();
        Pump(() => !olderBusy && !olderAsked, 20000); var own = now(); var tw = AlertCore.TwinsOf(unit); var kn = alertState.Known.ToList(); int news = alertState.Posts.Count(p => p.New);
        Ck("단추 보임 " + aTwinBtn.Text, aTwinBtn.Visible == tw.Length > 0 && tw.Length > 0); Ck("처음은 내 기체만 " + own.Count, !twinOn && own.All(p => p.Units.Contains(unit))); Shot(this, png + "_own.png");
        foreach (bool dl in new[] { false, true })
        {
            if (dl) aSort[1].PerformClick(); if (!twinOn) aTwinBtn.PerformClick(); Shot(this, png + "_wait" + (dl ? "D" : "N") + ".png"); var t0 = DateTime.Now;
            Pump(() => olderError != null || !olderBusy && !ViewSet.Any(u => AlertCore.NotAsked(alertState.Older, u, dl)), 45000); double sec = (DateTime.Now - t0).TotalSeconds; Pump(() => false, 4000); var l = now();
            Ck((dl ? "다운로드순 " : "최신순 ") + l.Count + "개, " + sec.ToString("0.0") + "초, 오류 " + (olderError ?? "없음"), olderError == null && l.Count > 0);
            Ck("  중복 없음, 순서 맞음, 닮은 기체 안의 글만", l.Select(p => p.Id).Distinct().Count() == l.Count && l.Zip(l.Skip(1), (x, y) => dl ? x.Downloads >= y.Downloads : x.Created >= y.Created).All(x => x) && l.All(p => p.Units.Any(u => u == unit || tw.Contains(u))));
            Ck("  기체별 글 수 " + string.Join(" ", ViewSet.Select(u => u + "=" + l.Count(p => p.Units.Contains(u)))), l.Any(p => !p.Units.Contains(unit)));
            var o = l.FirstOrDefault(p => !p.Units.Contains(unit)); if (o != null) { Ck("  남의 기체 표시: " + SubText(o, false), SubText(o, false).Contains(Lang.T("용", "For "))); pList.TopIndex = Math.Max(0, l.IndexOf(o) - 1); Pump(() => false, 2500); }
            Shot(this, png + (dl ? "_dl.png" : "_new.png")); int c0 = l.Count; int tr = 0; do { pList.TopIndex = pList.Items.Count - 1; Shot(this, png + "_tmp.png"); Pump(() => olderBusy, 3000); Pump(() => !olderBusy, 40000); } while (++tr < 5 && now().Count == c0 && olderError == null); var l2 = now();
            Ck("  내리면 이어짐 " + c0 + " -> " + l2.Count + " (" + tr + "번), 앞부분 그대로", (l2.Count > c0 || AlertCore.OlderDone(alertState.Older, ViewSet, dl)) && l2.Take(c0).Select(p => p.Id).SequenceEqual(l.Select(p => p.Id)));
        }
        Ck("받을 때 내 기체로", viewUnit == unit);
        SetBigView(true); Shot(this, png + "_big.png"); SetBigView(false); aSort[0].PerformClick(); aTwinBtn.PerformClick(); var back = now();
        Ck("끄면 내 기체만 " + back.Count, !twinOn && back.All(p => p.Units.Contains(unit)) && own.All(p => back.Contains(p)));
        aTwinBtn.PerformClick(); Ck("다시 켜면 바로 나옴 " + now().Count, twinOn && now().Any(p => !p.Units.Contains(unit))); ClickRow(watch.First(x => x.Unit != unit)); Ck("다른 기체를 고르면 꺼짐", !twinOn);
        ClickRow(wList.Items.Cast<object>().OfType<KindRow>().First()); Ck("전체에는 안 섞임, 단추 없음", now().All(p => p.Units.Any(u => watch.Any(x => x.Unit == u))) && !aTwinBtn.Visible);
        Ck("새 글 표시 그대로 " + news, alertState.Posts.Count(p => p.New) == news); var add = alertState.Known.Except(kn).ToList(); Ck("본 글 목록에는 내 목록 기체만 +" + add.Count, add.All(id => alertState.Posts.First(p => p.Id == id).Units.Any(u => watch.Any(x => x.Unit == u))));
        // 닮은 기체로 먼저 본 글이 내 기체 새 글로 올라오면 알려야 한다
        var t = alertState.Posts.FirstOrDefault(p => !alertState.Known.Contains(p.Id)); if (t != null)
        {
            var wm = new List<WatchItem> { new WatchItem { Unit = "zz", Name = "zz", On = true, Base = 1000 } }; var r = new CheckResult(); r.Done["zz"] = true; r.Found.Add(new SkinPost { Id = t.Id, Title = t.Title, Units = { "zz" }, Created = t.Created, Downloads = 5 }); int pc = alertState.Posts.Count;
            var n1 = AlertCore.Merge(alertState, wm, r, 2000); Ck("먼저 본 글도 알림", n1.Count == 1 && n1[0] == t && t.New && t.Units[0] == "zz" && alertState.Posts.Count == pc); Ck("두 번은 안 알림", AlertCore.Merge(alertState, wm, r, 2000).Count == 0);
        }
        return "틀림 " + bad + "\r\n" + tl;
    }
    // 점검용: 닮은 기체 고르기. unit = 닮은 기체가 있는 것, none = 하나도 없는 것
    public string TestPick(string png, string unit, string none)
    {
        ShowPage(AlertPage); bad = 0; tl.Length = 0; var auto = AlertCore.AutoTwins(unit).Take(AlertCore.TwinMax).ToArray(); string cfg = Path.Combine(alertDir, "닮은기체_내설정.txt"), auto0 = File.ReadAllText(Path.Combine(alertDir, "닮은기체.txt"));
        ClickRow(watch.First(x => x.Unit == unit)); Ck("단추 둘 다 보임", aTwinBtn.Visible && aTwinPick.Visible && aTwinPick.Left > aTwinBtn.Left); Shot(this, png + "_bar.png");
        onModal = f => { var p = (TwinPick)f; Shot(f, png + "_pick.png"); Ck("처음 고른 것 = 자동 " + p.Chosen().Count + "/" + p.List.Items.Count, p.Chosen().SequenceEqual(auto)); p.Toggle(0); f.DialogResult = DialogResult.Cancel; };
        aTwinPick.PerformClick(); Ck("취소하면 그대로", AlertCore.TwinsOf(unit).SequenceEqual(auto) && !File.Exists(cfg) && !twinOn);
        string far = "f_14b"; onModal = f =>
        {
            var p = (TwinPick)f; p.Toggle(0); var me = onModal; onModal = f2 => { var b = f2.Controls.OfType<Panel>().SelectMany(x => x.Controls.OfType<TextBox>()).First(); b.Text = "F-14B"; Application.DoEvents(); Shot(f2, png + "_find.png"); var l = f2.Controls.OfType<ListBox>().First(); Ck("같은 종류만, 자기는 빠짐", l.Items.Count > 0 && l.Items.Cast<string[]>().All(a => a[0] != unit && a[4] == "공중")); l.SelectedIndex = l.Items.Cast<string[]>().ToList().FindIndex(a => a[0] == far); f2.Controls.OfType<Button>().First().PerformClick(); };
            p.Add.PerformClick(); onModal = me; Ck("더한 것이 맨 위에 체크됨", ((TwinRow)p.List.Items[0]).Unit == far && ((TwinRow)p.List.Items[0]).On); p.AddUnit(far); Ck("두 번 더해도 하나", p.Chosen().Count(u => u == far) == 1);
            Application.DoEvents(); Shot(f, png + "_pick2.png"); p.Ok.PerformClick();
        };
        aTwinPick.PerformClick(); var want = new[] { far }.Concat(auto.Skip(1)).ToArray(); Ck("확인하면 바로 보여 줌: " + string.Join(",", AlertCore.TwinsOf(unit)), twinOn && AlertCore.TwinsOf(unit).SequenceEqual(want) && ViewSet.SequenceEqual(new[] { unit }.Concat(want)));
        Ck("뺀 기체는 맞추지도 않음, 더한 기체는 맞춤", !AlertCore.FitsOf(unit).Contains(auto[0]) && AlertCore.FitsOf(unit)[0] == far && AlertCore.CanFit(far, unit));
        Pump(() => olderError != null || !olderBusy && !ViewSet.Any(u => AlertCore.NotAsked(alertState.Older, u, false)), 45000); Pump(() => false, 1500); Ck("더한 기체 스킨이 나옴 " + pList.Items.OfType<SkinPost>().Count(p => p.Units.Contains(far)) + ", 뺀 기체만의 것은 없음, 오류 " + (olderError ?? "없음"), (pList.Items.OfType<SkinPost>().Any(p => p.Units.Contains(far)) || alertState.Posts.Any(p => p.Units.Contains(far))) && pList.Items.OfType<SkinPost>().All(p => p.Units.Any(u => ViewSet.Contains(u)))); Shot(this, png + "_list.png");
        string blk = "replace_tex{\r\n from:t=\"" + AlertCore.Twins[far].Bases[0] + "_c*\"\r\n to:t=\"" + Path.GetFileName(cfg) + "\"\r\n}\r\n"; string ft = SkinCore.FitBlk(blk, alertDir, far, unit, new HashSet<string>(StringComparer.OrdinalIgnoreCase)); Ck("더한 기체 스킨을 내 기체 이름으로", ft != null && ft.Contains("from:t=\"" + AlertCore.Twins[unit].Bases[0] + "_c*\"")); Ck("뺀 기체는 안 맞춤", SkinCore.FitBlk(blk.Replace(AlertCore.Twins[far].Bases[0], AlertCore.Twins[auto[0]].Bases[0]), alertDir, auto[0], unit, new HashSet<string>()) == null);
        AlertCore.LoadNations(alertDir); Ck("다시 읽어도 같음", AlertCore.TwinsOf(unit).SequenceEqual(want)); Ck("원래 표는 그대로", File.ReadAllText(Path.Combine(alertDir, "닮은기체.txt")) == auto0);
        ClickRow(watch.First(x => x.Unit == none)); Ck("없는 기체: 추가 단추만 [" + aTwinPick.Text + "]", !aTwinBtn.Visible && aTwinPick.Visible && AlertCore.TwinsOf(none).Length == 0); Shot(this, png + "_none.png");
        onModal = f => { var p = (TwinPick)f; Shot(f, png + "_pick0.png"); p.AddUnit(unit); p.Ok.PerformClick(); }; aTwinPick.PerformClick(); Ck("없던 기체에도 추가됨", twinOn && AlertCore.TwinsOf(none).SequenceEqual(new[] { unit }) && aTwinBtn.Visible);
        onModal = f => { var p = (TwinPick)f; var us = AlertCore.Nations.Keys.Where(u => u != none && !AlertCore.Grounds.Contains(u)).Take(20).ToList(); foreach (var u in us) p.AddUnit(u); Ck("많아도 " + AlertCore.TwinCap + "개까지", p.Chosen().Count == AlertCore.TwinCap); Application.DoEvents(); Shot(f, png + "_full.png"); p.Reset.PerformClick(); Ck("처음대로", p.Chosen().Count == 0); p.Ok.PerformClick(); }; aTwinPick.PerformClick(); Ck("다 빼면 내 기체만", !twinOn && AlertCore.TwinsOf(none).Length == 0 && !aTwinBtn.Visible);
        ClickRow(watch.First(x => x.Unit == unit)); onModal = f => { var p = (TwinPick)f; p.Reset.PerformClick(); p.Ok.PerformClick(); }; aTwinPick.PerformClick(); Ck("처음대로 돌아옴", AlertCore.TwinsOf(unit).SequenceEqual(auto) && AlertCore.TwinEdits.Count == 0);
        ClickRow(wList.Items.Cast<object>().OfType<KindRow>().First()); Ck("전체에는 단추 없음", !aTwinPick.Visible && !aTwinBtn.Visible); onModal = null; return "틀림 " + bad + "\r\n" + tl;
    }
    // 점검용: 전체화면 켜고 끄기, 카드 고르기, 두 번 누르기, 휠, 이전 글
    public string TestFull(string png, string unit)
    {
        var sb = new StringBuilder(); testClock = Stopwatch.StartNew(); ShowPage(AlertPage); sb.Append(TestWheel(png)); var small = Bounds; pList.SelectedIndex = 7;
        fullBtn.PerformClick(); Pump(() => false, 300); var scr = Screen.FromControl(this).WorkingArea;
        sb.AppendLine("전체화면: 창 " + Bounds + " 작업 표시줄 뺀 화면 " + scr + " / 전체 " + Screen.FromControl(this).Bounds + " 맞음=" + (Bounds == scr) + ", 카드=" + grid.Visible + " 목록 숨김=" + !pList.Visible + ", 한 줄 " + grid.Cols + "칸, 사진 " + grid.PicSize + ", 고른 글 그대로=" + (grid.Selected == 7));
        grid.SetTop(0); Shot(this, png + "_f0.png"); Func<int> n = () => grid.VisibleItems().Count(i => pList.Items[i] is SkinPost && ((SkinPost)pList.Items[i]).Big != null), all = () => grid.VisibleItems().Count();
        var t0 = DateTime.Now; double gap = 0; var last = DateTime.Now; Pump(delegate { gap = Math.Max(gap, (DateTime.Now - last).TotalMilliseconds); last = DateTime.Now; return n() == all(); }, 25000);
        sb.AppendLine("큰 사진 " + n() + "/" + all() + " (" + (int)(DateTime.Now - t0).TotalMilliseconds + "ms), 가장 긴 멈춤 " + (int)gap + "ms, 전체 중 불러온 것 " + alertState.Posts.Count(p => p.Big != null)); Shot(this, png + "_f1.png");
        using (var b = new Bitmap(grid.Width, grid.Height)) { var sw = Stopwatch.StartNew(); for (int k = 0; k < 5; k++) grid.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); sb.AppendLine("카드 그리는 시간 " + sw.ElapsedMilliseconds / 5 + "ms"); }
        var r = grid.RectOf(2); SendClick(grid, r.X + 60, r.Y + 60, false); sb.AppendLine("카드 누름: 고름=" + (pList.SelectedIndex == 2 && grid.Selected == 2) + ", 단추 켜짐=" + aBigBtn.Enabled);
        SendClick(grid, r.X + 60, r.Y + 60, true); sb.AppendLine("두 번 누름: 큰 창=" + (viewer != null && viewer.Post == pList.Items[2]));
        if (viewer != null)
        {
            var vw = viewer; var sv = Stopwatch.StartNew(); Pump(() => vw.HasMid || vw.Loaded, 15000); long mid = sv.ElapsedMilliseconds; Shot(vw, png + "_v1.png"); Pump(() => vw.Loaded, 20000); long org = sv.ElapsedMilliseconds; string inf = vw.Info; Shot(vw, png + "_v2.png");
            sb.AppendLine("크게 보기: 첫 선명한 사진 " + mid + "ms, 원본 " + org + "ms " + inf + ", 사진 " + vw.Count + "장");
            if (vw.Count > 1) { Pump(() => false, 2500); vw.Go(1); sb.AppendLine("다음 사진 바로 나옴=" + (vw.Loaded || vw.HasMid)); }
            vw.Close();
        }
        SendMessage(grid.Handle, 0x20A, (IntPtr)(-360 << 16), IntPtr.Zero); sb.AppendLine("휠: 내려감=" + (grid.Top0 > 0) + " " + grid.Top0); Pump(() => n() >= all() - 1, 15000); sb.AppendLine("내린 뒤 큰 사진 " + n() + "/" + all());
        var w = watch.First(x => x.Unit == unit); ClickRow(w); int c0 = pList.Items.Count; sb.AppendLine("기체 고름: 맨 위로=" + (grid.Top0 == 0) + ", " + (c0 - 1) + "개"); grid.SetTop(1000000); Shot(this, png + "_f2.png"); Pump(() => pList.Items.Count > c0, 15000);
        sb.AppendLine("끝까지 내림: 이전 글 불러옴=" + (pList.Items.Count > c0) + " " + (pList.Items.Count - 1) + "개"); autoOlder = false; Pump(() => n() >= all() - 1, 12000); Shot(this, png + "_f3.png");
        ShowPage(0); Shot(this, png + "_f4.png"); ShowPage(AlertPage);
        foreach (var sc2 in Screen.AllScreens)
        {
            WindowState = FormWindowState.Normal; var keep = Bounds; Location = new Point(sc2.WorkingArea.X + 60, sc2.WorkingArea.Y + 40); Pump(() => false, 200); WindowState = FormWindowState.Maximized; Pump(() => false, 300);
            sb.AppendLine("모니터 " + sc2.Bounds + ": 창 " + Bounds + " 작업영역과 같음=" + (Bounds == sc2.WorkingArea) + ", 작업 표시줄 자리 남음=" + (Bounds.Bottom < sc2.Bounds.Bottom));
            WindowState = FormWindowState.Normal; Bounds = keep; Pump(() => false, 200); WindowState = FormWindowState.Maximized; Pump(() => false, 200);
        }
        PostMessage(grid.Handle, 0x100, (IntPtr)0x1B, IntPtr.Zero); Pump(() => !bigView, 2000); sb.AppendLine("Esc: 원래 크기=" + (Bounds == small) + ", 목록=" + pList.Visible + ", 카드 숨김=" + !grid.Visible);
        PostMessage(pList.Handle, 0x100, (IntPtr)0x7A, IntPtr.Zero); Pump(() => bigView, 2000); sb.AppendLine("F11: 전체화면=" + bigView); PostMessage(grid.Handle, 0x100, (IntPtr)0x7A, IntPtr.Zero); Pump(() => !bigView, 2000); sb.AppendLine("F11 다시: 원래 크기=" + (Bounds == small)); Shot(this, png + "_f5.png");
        return sb.ToString();
    }
    // 점검용: 휠을 굴릴 때 배경을 지우지 않는지, 한 칸에 한 줄인지, 다음 사진이 미리 와 있는지
    void p_(SkinPost p, int v) { p.Progress = v; RedrawPost(p); }
    Stopwatch testClock;
    string TestWheel(string png)
    {
        var sb = new StringBuilder(); pList.TopIndex = 0; Pump(() => false, 200); Shot(this, png + "_w0.png");
        Func<int, bool> has = i => pList.Items[i] is SkinPost && ((SkinPost)pList.Items[i]).Thumb != null;
        Pump(delegate { Shot(this, png + "_w0.png"); return Enumerable.Range(0, 8).All(has); }, 20000); sb.AppendLine("목록 사진 8장 " + testClock.ElapsedMilliseconds + "ms");
        sb.AppendLine("처음 창 " + ClientSize + ", 줄 높이 " + pList.ItemHeight + ", 보이는 줄 " + pList.ClientSize.Height / pList.ItemHeight + ", 미리 온 사진(8줄)=" + Enumerable.Range(0, 8).Count(has));
        SendMessage(pList.Handle, 0x20A, (IntPtr)(-120 << 16), IntPtr.Zero); int a = pList.TopIndex; SendMessage(pList.Handle, 0x20A, (IntPtr)(-240 << 16), IntPtr.Zero); int b2 = pList.TopIndex; SendMessage(pList.Handle, 0x20A, (IntPtr)(120 << 16), IntPtr.Zero);
        sb.AppendLine("휠: 1칸=" + a + "줄, 2칸 더=" + b2 + ", 위로 1칸=" + pList.TopIndex);
        using (var bmp = new Bitmap(pList.ClientSize.Width, pList.ClientSize.Height, PixelFormat.Format32bppRgb))
        {
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Magenta); var h = g.GetHdc(); SendMessage(pList.Handle, 0x14, h, IntPtr.Zero); g.ReleaseHdc(h); }
            int left = 0, all = 0; for (int y = 0; y < bmp.Height; y += 7) for (int x = 0; x < bmp.Width; x += 13) { all++; if (bmp.GetPixel(x, y).ToArgb() == Color.Magenta.ToArgb()) left++; }
            sb.AppendLine("배경 지우기 없음=" + (left == all) + " (" + left + "/" + all + ")");
            var sw = Stopwatch.StartNew(); for (int k = 0; k < 5; k++) pList.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height)); sb.AppendLine("목록 한 번 그리는 시간 " + sw.ElapsedMilliseconds / 5 + "ms");
        }
        Shot(this, png + "_w1.png");
        var pd = (SkinPost)pList.Items[pList.TopIndex + 1]; int full = 0, part = 0; Rectangle last = Rectangle.Empty;
        InvalidateEventHandler h1 = delegate (object s, InvalidateEventArgs e) { last = e.InvalidRect; if (last.Height > pList.ItemHeight) full++; else part++; };
        pList.Invalidated += h1; for (int k = 0; k <= 60; k++) { p_(pd, k); } pList.Invalidated -= h1; Shot(this, png + "_w2.png"); p_(pd, -1);
        sb.AppendLine("받는 중 61번 바뀜: 한 줄만=" + part + ", 전체=" + full + ", 그 줄 맞음=" + (last == pList.GetItemRectangle(pList.TopIndex + 1)));
        foreach (var lb in new[] { wList, pList }) using (var bmp = new Bitmap(lb.Width, lb.Height))
        {
            lb.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height)); int rows = 0, ok = 0; int x0 = lb == pList ? lb.ItemHeight * 2 : 10, x1 = lb == pList ? lb.Width - S(150) : S(150);
            for (int i = lb.TopIndex; i < lb.Items.Count; i++)
            {
                var r = lb.GetItemRectangle(i); if (r.Bottom > lb.Height) break; rows++; int n = 0;
                for (int y = r.Y + 4; y < r.Bottom - 4; y++) for (int x = x0; x < x1; x++) if (bmp.GetPixel(x, y).G > 105) n++;
                if (n > 25) ok++;
            }
            sb.AppendLine((lb == pList ? "글 목록" : "기체 목록") + " 글자 보이는 줄 " + ok + "/" + rows + (ok == rows ? "" : " 틀림"));
        }
        SendClick(pList, S(60), S(60), true); var ps = (SkinPost)pList.Items[pList.TopIndex]; if (viewer != null) viewer.Close(); Pump(() => false, 200); Shot(this, png + "_w3.png");
        sb.AppendLine("두 번 누른 글: 봄=" + ps.Seen + ", 저장됨=" + AlertCore.LoadState(alertDir).Posts.First(q => q.Id == ps.Id).Seen + ", 저장된 본 글 " + AlertCore.LoadState(alertDir).Posts.Count(q => q.Seen) + "개");
        return sb.ToString();
    }
    void DisposeAlert()
    {
        if (alertTimer != null) alertTimer.Stop();
        if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        foreach (var r in ready) DeleteTemp(r.Value);
        if (!NoActivate) AlertCore.TrimBig(alertDir);
    }
    public void ShowFromTray(int page)
    {
        Opacity = 1; ShowInTaskbar = true;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (page >= 0) ShowPage(page);
        if (!NoActivate) { Activate(); SetForegroundWindow(Handle); }
        try { UpdateStatus(); } catch { }
        UpdateAlertInfo(); Safe(InstallReady);
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    static Action<string, string> TestBalloon;   // 점검용
    void Balloon(string title, string text, Action click)
    {
        if (TestBalloon != null) { TestBalloon(title, text); return; }
        if (tray == null || TrayTest) return;
        balloonClick = click; tray.ShowBalloonTip(10000, title, text, ToolTipIcon.None);
    }

    void AlertTick()
    {
        if (!checking && DateTime.Now >= nextCheck) StartCheck(false);
        if (pendingNotice.Count > 0 && !AlertCore.InBattle())
        {
            string a, b; AlertCore.NoticeText(pendingNotice.OrderByDescending(p => p.Created).ToList(), watch, out a, out b);
            long id = pendingNotice.OrderByDescending(p => p.Created).First().Id;
            pendingNotice.Clear();
            Balloon(a, b, delegate { ShowFromTray(AlertPage); SelectPost(id); });
        }
        if (ready.Count > 0 || failText != null || tellDone != null) { if (InFront) ShowWaiting(); else TellReady(); }
        if (Visible && curPage == AlertPage) UpdateAlertInfo();
    }

    // 알림이 꺼진 기체도 기체 필터로 처음 한 번은 찾아서 목록을 정리한다 (알리지는 않는다)
    bool MustCheck(WatchItem w) { return w.On || !alertState.Exact.Contains(w.Unit); }
    void StartCheck(bool byUser)
    {
        if (checking || NoActivate) return;
        var ws = watch.Where(MustCheck).Select(w => new WatchItem { Unit = w.Unit, Base = w.Base, On = true, Name = w.Raw }).ToList();
        if (ws.Count == 0) { nextCheck = DateTime.Now.AddMinutes(CheckMinutes); alertError = null; UpdateAlertInfo(); return; }
        checking = true; AlertCore.Progress = ""; UpdateAlertInfo();
        var known = new HashSet<long>(alertState.Known);
        ThreadPool.QueueUserWorkItem(delegate { var r = AlertCore.Check(ws, known); Ui(delegate { EndCheck(r, byUser); }); });
    }

    void EndCheck(CheckResult r, bool byUser)
    {
        checking = false; alertError = r.Error;
        if (r.Error == null) lastOk = DateTime.Now;
        nextCheck = DateTime.Now.AddMinutes(r.Error == null ? CheckMinutes : RetryMinutes);
        try
        {
            // 확인하는 동안 지운 기체는 빠지고, 끈 기체는 목록에만 넣는다 (알리지 않음)
            var news = AlertCore.Merge(alertState, watch, r, AlertCore.Unix(DateTime.UtcNow));
            AlertCore.SaveState(alertDir, alertState); SaveWatch();
            pendingNotice.AddRange(news);
            if (watch.Any(w => w.On && w.Base == 0) && r.Error == null) nextCheck = DateTime.Now;   // 확인하는 동안 추가한 기체
        }
        catch (Exception ex) { alertError = Lang.T("저장하지 못했어요: ", "Could not save: ") + ex.Message; }
        FillPosts(); LoadThumbs(); UpdateAlertInfo();
        if (byUser && !Visible && r.Error == null && pendingNotice.Count == 0) Balloon(Lang.T("새 스킨 확인", "New skin check"), Lang.T("새로 올라온 스킨이 없어요.", "No new skins."), null);
        if (byUser && !Visible && r.Error != null) Balloon(Lang.T("새 스킨 확인", "New skin check"), r.Error, null);
        AlertTick();
    }

    void SaveWatch() { AlertCore.SaveWatch(alertDir, watch); }

    // 새 글 표시는 화면을 떠나면 지운다
    void ReadAll()
    {
        if (curPage != AlertPage || !alertState.Posts.Any(p => p.New)) return;
        foreach (var p in alertState.Posts) p.New = false;
        pendingNotice.Clear();
        try { AlertCore.SaveState(alertDir, alertState); } catch { }
        rowStat.Clear(); wList.Invalidate(); pList.Invalidate(); UpdateAlertInfo();
    }

    // ---------- 화면 ----------
    Panel BuildAlertPage()
    {
        alertDir = Path.Combine(root, "스킨알림");
        AlertCore.LoadNations(alertDir); watch = AlertCore.LoadWatch(alertDir); alertState = AlertCore.LoadState(alertDir);

        var page = new Panel { BackColor = CBg };
        var left = new Panel { Dock = DockStyle.Left, Width = S(300), BackColor = CPanel };
        var kinds = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(54), ColumnCount = 3, RowCount = 1, Padding = new Padding(S(10), S(12), S(10), S(4)) };
        aKind = new[] { Btn(Lang.T("전체", "All"), delegate { SetKind(0); }, S(70)), Btn(Lang.T("공중", "Air"), delegate { SetKind(1); }, S(70)), Btn(Lang.T("지상", "Ground"), delegate { SetKind(2); }, S(70)) };
        for (int i = 0; i < 3; i++) { kinds.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f)); aKind[i].Dock = DockStyle.Fill; aKind[i].Margin = new Padding(S(3), 0, S(3), 0); kinds.Controls.Add(aKind[i], i, 0); }
        var cap = new Label { Text = Lang.T("왼쪽 숫자 = 스킨 수  ·  ↓ = 다운로드 횟수", "Number = skins  ·  ↓ = downloads"), Dock = DockStyle.Top, Height = S(30), ForeColor = CMuted, Font = smallFont, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(12), 0, 0, 0) };
        wList = NewList(S(36)); wList.Font = new Font("맑은 고딕", 10f);
        wList.DrawItem += DrawWatch;
        wList.Intercept = delegate (int i, int x)
        {
            var w = wList.Items[i] as WatchItem; if (w == null) return false;   // 전체 / 나라 줄은 고르기만
            if (wList.ClientSize.Width - x < S(32)) { Safe(delegate { RemoveWatch(w); }); return true; }
            return false;
        };
        wList.SelectedIndexChanged += delegate { if (!fillingWatch) PickView(wList.SelectedItem); };
        wList.KeyDown += delegate (object s, KeyEventArgs e) { var w = wList.SelectedItem as WatchItem; if (w != null && e.KeyCode == Keys.Space) { Safe(delegate { ToggleWatch(w); }); e.Handled = true; } };
        var add = AddRow(Lang.T("+   기체 추가", "+   Add vehicle"), delegate (Control c) { Safe(AddWatch); });
        left.Controls.Add(wList); left.Controls.Add(cap); left.Controls.Add(kinds); left.Controls.Add(LineH(DockStyle.Bottom)); left.Controls.Add(add);

        var t = DetailTable(5);
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40))); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aHead = new Header(sc) { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0) };
        aAlertBtn = Btn(Lang.T("알림 끄기", "Turn alerts off"), delegate { var w = watch.FirstOrDefault(x => x.Unit == viewUnit); if (w != null) ToggleWatch(w); }, S(92)); aAlertBtn.Visible = false;
        aSort = new[] { Btn(Lang.T("최신순", "Newest"), delegate { SetSort(false); }, S(76)), Btn(Lang.T("다운로드순", "Most downloaded"), delegate { SetSort(true); }, S(96)) };
        var bar = new Panel { Height = S(32), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, S(8)) };
        aTwinPick = Btn("", delegate { EditTwins(); }, S(116)); aTwinPick.Visible = false; aTwinPick.Dock = DockStyle.Left; bar.Controls.Add(aTwinPick); aTwinGap = new Panel { Dock = DockStyle.Left, Width = S(6) }; bar.Controls.Add(aTwinGap);
        aTwinBtn = Btn("", delegate { SetTwin(!twinOn); }, S(160)); aTwinBtn.Visible = false; aTwinBtn.Dock = DockStyle.Left; bar.Controls.Add(aTwinBtn); bar.Controls.Add(new Panel { Dock = DockStyle.Left, Width = S(6) });
        foreach (var b in new[] { aSort[1], aSort[0] }) { b.Dock = DockStyle.Left; bar.Controls.Add(b); if (b == aSort[1]) bar.Controls.Add(new Panel { Dock = DockStyle.Left, Width = S(6) }); }
        aAlertBtn.Dock = DockStyle.Right; bar.Controls.Add(aAlertBtn);
        aInfo = new Label { AutoSize = true, ForeColor = CSub, Margin = new Padding(0, S(4), 0, S(8)) };
        pList = NewList(S(84)); pList.Margin = new Padding(0);
        pList.DrawItem += DrawPost;
        pList.Intercept = delegate (int i, int x)
        {
            if (pList.Items[i] is MoreRow) { olderError = null; StartOlder(); return true; }
            var p = pList.Items[i] as SkinPost; bool del = p != null && p.CanDelete && x >= pList.ClientSize.Width - S(202) && x < pList.ClientSize.Width - S(134);
            if (del) { pList.SelectedIndex = i; Ui(delegate { Safe(delegate { DeletePost(p); }); }); return true; }
            if (x < pList.ClientSize.Width - S(136)) return false;
            if (p == null) return true; pList.SelectedIndex = i;
            Safe(delegate { GetPost(p); }); return true;
        };
        pList.MouseDoubleClick += delegate (object s, MouseEventArgs e)
        {
            int i = pList.IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0 && i < pList.Items.Count && pList.GetItemRectangle(i).Contains(e.Location) && pList.Items[i] is SkinPost) Safe(delegate { ShowBig((SkinPost)pList.Items[i]); });
        };
        pList.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && pList.SelectedItem is SkinPost) { e.Handled = true; Safe(delegate { ShowBig((SkinPost)pList.SelectedItem); }); } };
        pList.SelectedIndexChanged += delegate { aOpenBtn.Enabled = aBigBtn.Enabled = pList.SelectedItem is SkinPost; };
        aEmpty = new Label { Dock = DockStyle.Fill, BackColor = CPanel, ForeColor = CSub, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
        var holder = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) }; holder.Controls.Add(pList); holder.Controls.Add(aEmpty);
        pList.Resize += delegate { int rh = pList.Width > S(800) ? S(184) : S(84); if (pList.ItemHeight != rh) pList.ItemHeight = rh; pList.Invalidate(); };   // 창이 넓으면 줄과 사진도 크게
        grid = new CardGrid(sc) { Dock = DockStyle.Fill, BackColor = CBg, Items = pList.Items, Visible = false, DrawCard = DrawCard };
        grid.HasDel = delegate (int i) { var p = pList.Items[i] as SkinPost; return p != null && p.CanDelete; };
        grid.Pick = delegate (int i) { pList.SelectedIndex = i; };
        grid.Open = delegate (int i) { var p = pList.Items[i] as SkinPost; if (p != null) Safe(delegate { ShowBig(p); }); };
        grid.Press = delegate (int i, Point at, Rectangle c)
        {
            var p = pList.Items[i] as SkinPost; if (p == null) { olderError = null; StartOlder(); return true; }
            if (p.CanDelete && grid.DelOf(c).Contains(at)) { Ui(delegate { Safe(delegate { DeletePost(p); }); }); return true; }
            if (!grid.OnButton(at, c)) return false; Safe(delegate { GetPost(p); }); return true;
        };
        grid.Scrolled = delegate { LoadThumbs(); };
        pList.SelectedIndexChanged += delegate { grid.Selected = pList.SelectedIndex; grid.Invalidate(); };
        pList.Invalidated += delegate (object s, InvalidateEventArgs e) { if (e.InvalidRect.Height >= pList.ClientSize.Height) grid.Invalidate(); };   // 한 줄만 바뀐 것은 RedrawPost 가
        holder.Controls.Add(grid);
        SizeChanged += delegate { if (WindowState != FormWindowState.Minimized) SetBigView(WindowState == FormWindowState.Maximized); };
        var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, S(14), 0, 0) };
        aBigBtn = Btn(Lang.T("크게 보기", "Enlarge"), delegate { var p = pList.SelectedItem as SkinPost; if (p != null) ShowBig(p); }, S(88)); aBigBtn.Enabled = false;
        aOpenBtn = Btn(Lang.T("사이트 이동", "Open website"), OpenPost, S(98)); aOpenBtn.Enabled = false;
        aCheckBtn = Btn(Lang.T("지금 확인", "Check now"), delegate { StartCheck(true); }, S(88));
        aStartup = new CheckBox { Text = Lang.T("윈도우를 켤 때 같이 켜기", "Start with Windows"), AutoSize = true, ForeColor = CFg, Margin = new Padding(S(8), S(9), 0, 0), Cursor = Cursors.Hand };
        loadingStartup = true; aStartup.Checked = File.Exists(AlertCore.StartupLnk); loadingStartup = false;
        aStartup.CheckedChanged += delegate { if (!loadingStartup) Safe(ToggleStartup); };
        btns.Controls.Add(aBigBtn); btns.Controls.Add(aOpenBtn); btns.Controls.Add(aCheckBtn); btns.Controls.Add(aStartup);
        t.Controls.Add(aHead, 0, 0); t.Controls.Add(aInfo, 0, 1); t.Controls.Add(bar, 0, 2); t.Controls.Add(holder, 0, 3); t.Controls.Add(btns, 0, 4);
        t.Resize += delegate { aInfo.MaximumSize = new Size(Math.Max(S(200), t.ClientSize.Width - S(52)), 0); };
        page.Controls.Add(t); page.Controls.Add(LineV(DockStyle.Left)); page.Controls.Add(left);

        PaintSort(); SetKind(0); UpdateAlertInfo();
        if (NoActivate) foreach (var p in alertState.Posts.Take(10)) try { p.Thumb = AlertCore.LoadThumb(alertDir, p, false); } catch { }
        return page;
    }

    void ToggleStartup()
    {
        try
        {
            if (aStartup.Checked) AlertCore.MakeShortcut(AlertCore.StartupLnk, Application.ExecutablePath);
            else if (File.Exists(AlertCore.StartupLnk)) File.Delete(AlertCore.StartupLnk);   // 이 프로그램이 만든 바로 가기
        }
        finally { loadingStartup = true; aStartup.Checked = File.Exists(AlertCore.StartupLnk); loadingStartup = false; }
    }

    void FillWatch()
    {
        int top = wList.TopIndex; object pick = null; fillingWatch = true;
        try
        {
            var show = watch.Where(w => postKind == 0 || w.Ground == (postKind == 2)).ToList();
            if (viewUnit != null && !show.Any(w => w.Unit == viewUnit)) { viewUnit = null; viewKind = postKind; }
            if (viewNation != null && !show.Any(w => w.Nation == viewNation)) viewNation = null;
            wList.BeginUpdate(); wList.Items.Clear();
            wList.Items.Add(new KindRow { Kind = postKind });
            foreach (var n in AlertCore.NationOrder)
            {
                var l = show.Where(w => w.Nation == n).OrderBy(w => w.Ground).ToList(); if (l.Count == 0) continue;
                wList.Items.Add(new KindRow { Kind = postKind, Nation = n }); foreach (var w in l) wList.Items.Add(w);
            }
            foreach (var o in wList.Items) { var w = o as WatchItem; if (w != null ? w.Unit == viewUnit : viewUnit == null && ((KindRow)o).Nation == viewNation) pick = o; }
            wList.EndUpdate();
            if (pick != null) wList.SelectedItem = pick;
            if (top > 0 && top < wList.Items.Count) wList.TopIndex = top;
        }
        finally { fillingWatch = false; }
    }

    // 왼쪽에서 고른 줄 (기체, 나라, 또는 전체) 의 스킨만 보여 준다. 알림 켜고 끄기와는 따로
    void PickView(object o)
    {
        var w = o as WatchItem; var k = o as KindRow; if (w == null && k == null) return;
        olderError = null; twinOn = false; if (w != null) viewUnit = w.Unit; else { viewUnit = null; viewKind = k.Kind; viewNation = k.Nation; }
        FillPosts(); if (pList.Items.Count > 0) { pList.SelectedIndex = 0; pList.TopIndex = 0; grid.SetTop(0); }
        UpdateAlertInfo(); LoadThumbs();
    }
    Panel aTwinGap;
    // 닮은 기체를 직접 고른다. 고른 것은 바로 보여 준다
    void EditTwins()
    {
        string unit = viewUnit; if (unit == null) return;
        using (var f = new TwinPick(this, unit)) if (RunDlg(f) == DialogResult.OK) Safe(delegate { ApplyTwins(unit, f.Chosen()); });
    }
    void ApplyTwins(string unit, List<string> on)
    {
        AlertCore.SetTwins(alertDir, unit, on); viewSetKey = null; if (viewUnit == unit) SetTwin(AlertCore.TwinsOf(unit).Length > 0);
    }
    class TwinRow { public string Unit; public bool On; public int Kind; }   // Kind 0 = 모델이 같음, 1 = 많이 닮음, 2 = 직접 추가
    class QuietForm : Form { protected override bool ShowWithoutActivation { get { return NoActivate; } } }
    static Action<Form> onModal;   // 점검용
    DialogResult RunDlg(Form f)
    {
        if (!NoActivate) { var o = ActiveForm; return f.ShowDialog(o != null && !o.InvokeRequired ? o : this); }
        f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-6000, -5000); f.Show(); Application.DoEvents(); if (onModal != null) onModal(f); var r = f.DialogResult; f.Hide(); return r;
    }
    class TwinPick : QuietForm
    {
        readonly MainForm o; readonly string unit; public readonly ListBox List; public readonly Button Ok, Add, Reset; readonly Label note;
        public List<string> Chosen() { return List.Items.Cast<TwinRow>().Where(r => r.On).Select(r => r.Unit).ToList(); }
        public TwinPick(MainForm owner, string unit)
        {
            o = owner; this.unit = unit; Func<int, int> S = o.S; Text = Lang.T("닮은 기체 고르기", "Choose look-alikes"); Font = o.Font; ClientSize = new Size(S(560), S(520)); StartPosition = FormStartPosition.CenterParent; MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false; BackColor = CBg; ForeColor = CFg; MinimumSize = new Size(S(480), S(360));
            var head = new Label { Dock = DockStyle.Top, Height = S(40), Text = UnitLabel(unit), Font = new Font("맑은 고딕", 12f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(S(12), 0, 0, 0) };
            note = new Label { Dock = DockStyle.Top, Height = S(46), ForeColor = CSub, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(13), 0, S(8), 0) };
            var l = o.NewList(S(38)); List = l; l.DrawItem += DrawRow; l.Font = new Font("맑은 고딕", 10f);
            l.MouseClick += delegate (object s, MouseEventArgs e) { int i = l.IndexFromPoint(e.Location); if (e.Button == MouseButtons.Left && i >= 0 && i < l.Items.Count && l.GetItemRectangle(i).Contains(e.Location)) Toggle(i); };
            l.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Space && l.SelectedIndex >= 0) { Toggle(l.SelectedIndex); e.Handled = true; } };
            var bar = new Panel { Dock = DockStyle.Bottom, Height = S(54), Padding = new Padding(S(10), S(10), S(10), S(10)) };
            Add = o.Btn(Lang.T("+ 기체 추가", "+ Add vehicle"), delegate { var p = o.PickUnit(Lang.T("닮은 기체로 추가", "Add as a look-alike"), Lang.T("추가", "Add"), false, unit); if (p != null) AddUnit(p[0]); }, S(110)); Add.Dock = DockStyle.Left;
            Reset = o.Btn(Lang.T("처음대로", "Reset"), delegate { Fill(false); }, S(84)); Reset.Dock = DockStyle.Left;
            var no = o.Btn(Lang.T("취소", "Cancel"), delegate { DialogResult = DialogResult.Cancel; }, S(80)); no.Dock = DockStyle.Right;
            Ok = o.Btn(Lang.T("확인", "OK"), delegate { DialogResult = DialogResult.OK; }, S(90)); Ok.Dock = DockStyle.Right; o.MakePrimary(Ok);
            Func<DockStyle, Panel> gap = d => new Panel { Dock = d, Width = S(6) };
            bar.Controls.Add(Reset); bar.Controls.Add(gap(DockStyle.Left)); bar.Controls.Add(Add); bar.Controls.Add(Ok); bar.Controls.Add(gap(DockStyle.Right)); bar.Controls.Add(no);
            Controls.Add(l); Controls.Add(note); Controls.Add(head); Controls.Add(bar); CancelButton = no; Fill(true); Shown += delegate { if (!NoActivate) l.Focus(); };
        }
        void Fill(bool mine)
        {
            var on = mine ? AlertCore.TwinsOf(unit).ToList() : AlertCore.AutoTwins(unit).Take(AlertCore.TwinMax).ToList(); var auto = AlertCore.AutoTwins(unit); Twin t; AlertCore.Twins.TryGetValue(unit, out t);
            List.BeginUpdate(); List.Items.Clear();
            foreach (var u in on.Where(x => !auto.Contains(x))) List.Items.Add(new TwinRow { Unit = u, On = true, Kind = 2 });
            foreach (var u in auto) List.Items.Add(new TwinRow { Unit = u, On = on.Contains(u), Kind = t.Same.Contains(u) ? 0 : 1 });
            List.EndUpdate(); Say();
        }
        void Say() { int n = Chosen().Count; note.ForeColor = CSub; note.Text = List.Items.Count == 0 ? Lang.T("자동으로 찾은 닮은 기체가 없어요. [+ 기체 추가]로 직접 넣을 수 있어요.", "No look-alikes were found automatically. Use [+ Add vehicle] to add your own.") : Lang.T("체크한 기체의 스킨이 같이 나와요  ·  ", "Skins of the checked vehicles are listed too  ·  ") + n + Lang.T("개 고름 (", " chosen (up to ") + AlertCore.TwinCap + Lang.T("개까지)", ")"); }
        bool Full() { if (Chosen().Count < AlertCore.TwinCap) return false; note.ForeColor = CWarn; note.Text = AlertCore.TwinCap + Lang.T("개까지 고를 수 있어요. 다른 기체의 체크를 먼저 풀어 주세요.", " is the limit. Uncheck another vehicle first."); return true; }
        public void Toggle(int i) { var r = (TwinRow)List.Items[i]; if (!r.On && Full()) return; r.On = !r.On; List.Invalidate(); Say(); }
        public void AddUnit(string u)
        {
            if (u == unit) return; int i = List.Items.Cast<TwinRow>().ToList().FindIndex(r => r.Unit == u);
            if (i >= 0) { if (!((TwinRow)List.Items[i]).On) Toggle(i); List.SelectedIndex = i; return; }
            if (Full()) return; List.Items.Insert(0, new TwinRow { Unit = u, On = true, Kind = 2 }); List.SelectedIndex = 0; List.TopIndex = 0; Say();
        }
        void DrawRow(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return; Func<int, int> S = o.S; var r = (TwinRow)List.Items[e.Index]; var g = e.Graphics; var b = e.Bounds;
            using (var bg = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? CSel : CPanel)) g.FillRectangle(bg, b);
            int z = S(16); var c = new Rectangle(b.X + S(14), b.Y + (b.Height - z) / 2, z, z);
            if (r.On) { using (var br = new SolidBrush(CAccent)) g.FillRectangle(br, c); using (var p = new Pen(CDark, S(2))) { var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawLines(p, new[] { new Point(c.X + z / 4, c.Y + z / 2), new Point(c.X + z * 9 / 20, c.Y + z * 7 / 10), new Point(c.X + z * 4 / 5, c.Y + z * 3 / 10) }); g.SmoothingMode = sm; } }
            else using (var p = new Pen(CMuted)) g.DrawRectangle(p, c.X, c.Y, z - 1, z - 1);
            var f = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix; string k = r.Kind == 0 ? Lang.T("모양 같음", "Same shape") : r.Kind == 1 ? Lang.T("많이 닮음", "Very similar") : Lang.T("직접 추가", "Added by you");
            if (!AlertCore.CanFit(r.Unit, unit)) k += Lang.T("  ·  보기만", "  ·  view only");
            int w = S(170); TextRenderer.DrawText(g, UnitLabel(r.Unit), List.Font, new Rectangle(c.Right + S(10), b.Y, b.Width - w - c.Right - S(20) + b.X, b.Height), r.On ? CFg : CSub, f);
            TextRenderer.DrawText(g, k, o.smallFont, new Rectangle(b.Right - w - S(10), b.Y, w, b.Height), CMuted, f | TextFormatFlags.Right);
        }
    }
    string[] viewSet; string viewSetKey;   // 지금 보여 줄 기체 코드: 고른 기체 (+ 닮은 기체)
    string[] ViewSet { get { string k = viewUnit + (twinOn ? "+" : ""); if (k != viewSetKey) { viewSetKey = k; viewSet = viewUnit == null ? new string[0] : new[] { viewUnit }.Concat(twinOn ? AlertCore.TwinsOf(viewUnit) : new string[0]).ToArray(); } return viewSet; } }
    void SetTwin(bool on)
    {
        twinOn = on; olderError = null; FillPosts(); if (pList.Items.Count > 0) { pList.SelectedIndex = 0; pList.TopIndex = 0; grid.SetTop(0); }
        UpdateAlertInfo(); LoadThumbs();
    }
    bool InView(SkinPost p) { return viewUnit != null ? p.Units.Any(u => ViewSet.Contains(u)) : InKind(p, viewKind, viewNation); }
    bool InKind(SkinPost p, int k, string nation) { return p.Units.Any(u => watch.Any(w => w.Unit == u && (k == 0 || w.Ground == (k == 2)) && (nation == null || w.Nation == nation))); }
    // 아는 글이 하나도 없으면 -1
    static long DownloadSum(IEnumerable<SkinPost> ps) { long n = -1; foreach (var p in ps) if (p.Downloads >= 0) n = Math.Max(n, 0) + p.Downloads; return n; }
    void ToggleWatch(WatchItem w)
    {
        w.On = !w.On;
        if (w.On) { w.Base = 0; nextCheck = DateTime.Now.AddSeconds(3); }   // 꺼 둔 동안 올라온 글은 알리지 않고 목록에만
        SaveWatch(); wList.Invalidate(); FillPosts(); LoadThumbs(); UpdateAlertInfo();
    }
    void RemoveWatch(WatchItem w)
    {
        if (MessageBox.Show(this, "'" + w.Name + Lang.T("' 을(를) 알림 목록에서 뺄까요?", "' - remove it from the alert list?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        watch.Remove(w); SaveWatch(); FillWatch(); FillPosts(); UpdateAlertInfo();
    }

    // 기체 하나를 찾아 고르는 창. raw = 표에 없는 코드도 그대로 받기, skip = 이 기체는 빼고 같은 종류(공중/지상)만
    string[] PickUnit(string title, string okText, bool raw, string skip)
    {
        string file = Path.Combine(alertDir, "기체목록.txt");
        var all = new List<string[]>();
        if (File.Exists(file)) foreach (var l in File.ReadAllLines(file, Encoding.UTF8)) { var a = l.TrimStart((char)0xFEFF).Split('\t'); if (a.Length >= 4 && (skip == null || a[0] != skip && (a.Length > 4 && a[4] == "지상") == AlertCore.Grounds.Contains(skip))) all.Add(a); }
        string[] pick = null;
        using (var f = new QuietForm { ShowIcon = false, Text = title, ClientSize = new Size(S(520), S(460)), StartPosition = FormStartPosition.CenterParent, Font = Font, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, BackColor = CBg, ForeColor = CFg })
        {
            var top = new Panel { Dock = DockStyle.Top, Height = S(52), Padding = new Padding(S(10), S(12), S(10), S(6)) };
            var box = new TextBox { Dock = DockStyle.Fill, BackColor = CField, ForeColor = CFg, BorderStyle = BorderStyle.FixedSingle, Font = new Font("맑은 고딕", 11f) };
            box.HandleCreated += delegate { SendMessage(box.Handle, 0x1501, (IntPtr)1, Lang.T("기체 이름 검색 (예: J-16, 라팔, M1A2)", "Search vehicles (e.g. J-16, Rafale, M1A2)")); };
            top.Controls.Add(box);
            var lb = NewList(S(38));
            lb.DrawItem += delegate (object s, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                var a = (string[])lb.Items[e.Index]; bool sel = (e.State & DrawItemState.Selected) != 0;
                using (var bg = new SolidBrush(sel ? CSel : CPanel)) e.Graphics.FillRectangle(bg, e.Bounds);
                TextRenderer.DrawText(e.Graphics, Lang.En && a.Length > 6 && a[6] != "" ? a[6] : a[1], lb.Font, new Rectangle(e.Bounds.X + S(12), e.Bounds.Y, e.Bounds.Width - S(230), e.Bounds.Height), CFg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, (a.Length > 5 ? Lang.Nation(a[5]) + "  ·  " : "") + a[0], smallFont, new Rectangle(e.Bounds.Right - S(218), e.Bounds.Y, S(206), e.Bounds.Height), CMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            var ok = new Button { Text = okText, Dock = DockStyle.Bottom, Height = S(42) }; ok.FlatStyle = FlatStyle.Flat; MakePrimary(ok);
            Action fill = delegate
            {
                string q = SearchKey(box.Text);
                lb.BeginUpdate(); lb.Items.Clear();
                foreach (var a in FindUnits(all, q).Take(300)) lb.Items.Add(a);
                string code = box.Text.Trim().ToLowerInvariant();
                if (raw && lb.Items.Count == 0 && Regex.IsMatch(code, "^[a-z0-9_-]{3,60}$")) lb.Items.Add(new[] { code, Lang.T("코드 그대로 추가: ", "Add this code: ") + code, SearchKey(code), "", "공중" });
                lb.EndUpdate(); if (lb.Items.Count > 0) lb.SelectedIndex = 0;
            };
            Action done = delegate { pick = lb.SelectedItem as string[]; if (pick != null) f.DialogResult = DialogResult.OK; };
            box.TextChanged += delegate { fill(); };
            box.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) { int n = lb.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1); if (n >= 0 && n < lb.Items.Count) lb.SelectedIndex = n; e.Handled = true; }
            };
            ok.Click += delegate { done(); }; lb.DoubleClick += delegate { done(); };
            f.Controls.Add(lb); f.Controls.Add(top); f.Controls.Add(ok); f.AcceptButton = ok;
            fill(); f.Shown += delegate { if (!NoActivate) box.Focus(); };
            return RunDlg(f) == DialogResult.OK ? pick : null;
        }
    }
    void AddWatch()
    {
        var pick = PickUnit(Lang.T("알림 받을 기체 추가", "Add a vehicle to watch"), Lang.T("추가", "Add"), true, null); if (pick == null) return;
        var ex = watch.FirstOrDefault(w => w.Unit == pick[0]);
        if (ex != null) { if (!ex.On) ToggleWatch(ex); if (!wList.Items.Contains(ex)) SetKind(0); wList.SelectedItem = ex; return; }
        watch.Add(new WatchItem { Unit = pick[0], Name = pick[1].StartsWith(Lang.T("코드 그대로 추가: ", "Add this code: ")) ? pick[0] : pick[1], Tag = pick[2], On = true, Ground = pick.Length > 4 && pick[4] == "지상" });
        SaveWatch(); SetKind(postKind == 0 || (postKind == 2) == watch[watch.Count - 1].Ground ? postKind : 0); wList.SelectedItem = watch[watch.Count - 1];   // 추가한 기체를 바로 보여 준다
        nextCheck = DateTime.Now.AddSeconds(2); UpdateAlertInfo();
        if (!checking) StartCheck(false);
    }
    public static string SearchKey(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
    // 이름이 검색어로 시작하는 것 먼저
    public static IEnumerable<string[]> FindUnits(List<string[]> all, string q)
    {
        if (q == "") return all;
        return all.Where(a => a[3].Contains(q)).OrderBy(a => SearchKey(a[1]) == q ? 0 : SearchKey(a[1]).StartsWith(q) ? 1 : 2);
    }

    void SetKind(int k)
    {
        postKind = viewKind = k; viewUnit = viewNation = null;
        for (int i = 0; i < 3; i++) { aKind[i].ForeColor = i == k ? CAccentText : CSub; aKind[i].BackColor = i == k ? CNavSel : CBg; }
        FillWatch(); wList.TopIndex = 0; FillPosts(); if (pList.Items.Count > 0) { pList.SelectedIndex = 0; pList.TopIndex = 0; grid.SetTop(0); }
        UpdateAlertInfo(); LoadThumbs();
    }

    void PaintSort() { for (int i = 0; i < 2; i++) { bool on = (i == 1) == sortDl; aSort[i].ForeColor = on ? CAccentText : CSub; aSort[i].BackColor = on ? CNavSel : CBg; } }
    void SetSort(bool dl)
    {
        sortDl = dl; olderError = null; PaintSort(); FillPosts(); if (pList.Items.Count > 0) { pList.SelectedIndex = 0; pList.TopIndex = 0; grid.SetTop(0); }
        UpdateAlertInfo(); LoadThumbs();
    }
    // 지금 정렬로 보일 글
    IEnumerable<SkinPost> ViewPosts()
    {
        var w = watch.FirstOrDefault(x => x.Unit == viewUnit); var l = alertState.Posts.Where(InView);
        // 닮은 기체까지 볼 때는 모두 다 불러온 날짜까지만 (내리는 동안 위쪽에 끼어들지 않게)
        long day = twinOn && !sortDl && w != null ? AlertCore.Cutoff(alertState.Older, ViewSet, false) : -1; if (day == long.MaxValue) day = -1;
        if (!sortDl) return l.Where(p => !p.Dl && p.Created >= day).OrderByDescending(p => p.Created);
        long cut = w == null ? long.MaxValue : AlertCore.DlCutoff(alertState.Older, ViewSet); if (cut == long.MaxValue) cut = -1;
        return l.Where(p => p.Downloads >= cut).OrderByDescending(p => p.Downloads).ThenByDescending(p => p.Created);
    }
    void AskOlder() { if (!olderBusy && !olderAsked && olderError == null && autoOlder && (!NoActivate || TrayTest)) { olderAsked = true; Ui(delegate { olderAsked = false; StartOlder(); }); } }

    void FillPosts()
    {
        long keep = pList.SelectedItem is SkinPost ? ((SkinPost)pList.SelectedItem).Id : 0; int top = pList.TopIndex;
        pList.BeginUpdate(); pList.Items.Clear(); int sel = -1;
        foreach (var p in ViewPosts())
        {
            pList.Items.Add(p); if (p.Id == keep) sel = pList.Items.Count - 1;
        }
        if (viewUnit != null || pList.Items.Count > 0) pList.Items.Add(moreRow);
        pList.EndUpdate();
        if (sel >= 0) { pList.SelectedIndex = sel; if (top >= 0 && top < pList.Items.Count) pList.TopIndex = top; }
        else if (pList.Items.Count > 0) pList.SelectedIndex = 0;
        aOpenBtn.Enabled = aBigBtn.Enabled = pList.SelectedItem is SkinPost; rowStat.Clear(); wList.Invalidate();
        var uw = watch.FirstOrDefault(x => x.Unit == viewUnit); if (uw != null && (sortDl || twinOn) && ViewSet.Any(u => AlertCore.NotAsked(alertState.Older, u, sortDl))) AskOlder();   // 다운로드순과 닮은 기체는 고르자마자 사이트에서 가져온다
        ShowRight(); grid.Selected = pList.SelectedIndex; grid.Sync(); grid.Invalidate();
        if (aEmpty.Visible)
        {
            aEmpty.Text = Lang.T("아직 올라온 스킨이 없어요.\n기체를 고르면 이전 스킨도 찾아봐요.", "No skins yet.\nChoose a vehicle to look for older skins too.");
        }
    }
    void ShowRight() { bool none = pList.Items.Count == 0; aEmpty.Visible = none; grid.Visible = !none && bigView; pList.Visible = !none && !bigView; }
    void SetBigView(bool on)
    {
        if (on == bigView || grid == null) return;
        bigView = on; ShowRight(); grid.Sync();
        if (on) grid.Show(pList.SelectedIndex); else if (pList.SelectedIndex >= 0) pList.TopIndex = Math.Max(0, pList.SelectedIndex - 1);
        if (curPage == AlertPage && !NoActivate) (on ? (Control)grid : pList).Focus();
        LoadThumbs();
    }
    void SelectPost(long id)
    {
        if (!pList.Items.OfType<SkinPost>().Any(p => p.Id == id)) SetKind(0);
        for (int i = 0; i < pList.Items.Count; i++) if (pList.Items[i] is SkinPost && ((SkinPost)pList.Items[i]).Id == id) { pList.SelectedIndex = i; if (bigView) grid.Show(i); return; }
    }

    static string TwinWait { get { return Lang.T("닮은 기체 스킨을 찾는 중… (10초쯤)", "Looking for skins of look-alike vehicles… (about 10 seconds)"); } }
    void UpdateAlertInfo()
    {
        if (aHead == null) return;
        int n = alertState.Posts.Count(p => p.New), nv = alertState.Posts.Count(p => p.New && InView(p)); var vw = watch.FirstOrDefault(w => w.Unit == viewUnit);
        string head = vw != null ? vw.Name : (viewNation != null ? Lang.Nation(viewNation) + " " : viewKind == 0 ? Lang.T("전체 ", "All ") : "") + (viewKind == 1 ? Lang.T("공중 ", "Aircraft ") : viewKind == 2 ? Lang.T("지상 ", "Ground Vehicle ") : "") + Lang.T("스킨", "Skins");
        aAlertBtn.Visible = vw != null; if (vw != null) aAlertBtn.Text = vw.On ? Lang.T("알림 끄기", "Turn alerts off") : Lang.T("알림 켜기", "Turn alerts on");
        int tn = AlertCore.TwinsOf(viewUnit).Length; aTwinBtn.Visible = vw != null && tn > 0; aTwinBtn.Text = twinOn ? Lang.T("내 기체만 보기", "Only my vehicle") : Lang.T("닮은 기체도 보기 (", "Show look-alikes (") + tn + ")"; aTwinPick.Visible = vw != null; aTwinPick.Text = tn > 0 ? Lang.T("고르기", "Choose…") : Lang.T("닮은 기체 추가", "Add look-alikes"); aTwinPick.Width = S(tn > 0 ? (Lang.En ? 82 : 66) : 120); aTwinGap.Visible = tn > 0; var tb = aTwinPick.Parent.Controls; if (tb.GetChildIndex(aTwinPick) != 0 || tb.GetChildIndex(aTwinGap) != 1 || tb.GetChildIndex(aTwinBtn) != 2) { tb.SetChildIndex(aTwinPick, 0); tb.SetChildIndex(aTwinGap, 1); tb.SetChildIndex(aTwinBtn, 2); }   // 숨겼다 처음 보일 때 순서가 바뀐다
        aTwinBtn.ForeColor = twinOn ? CAccentText : CSub; aTwinBtn.BackColor = twinOn ? CNavSel : CBg;
        if (nv > 0) aHead.Set(head, Lang.T("새 글 ", "New: ") + nv + Lang.T("개", ""), CNavSel, CAccentText); else aHead.Set(head, alertState.Posts.Count(InView) + Lang.T("개", ""), CPillOff, CSub);
        aInfo.ForeColor = CSub;
        if (doneText != null && doneUntil == DateTime.MaxValue && InFront) doneUntil = DateTime.Now.AddSeconds(30);   // 자리를 비운 동안 넣은 것은 돌아온 뒤부터 30초
        if (doneText != null && DateTime.Now >= doneUntil) doneText = null;
        if (doneText != null) { aInfo.ForeColor = CAccentText; aInfo.Text = doneText; }
        else if (!watch.Any(w => w.On) && !twinOn) aInfo.Text = Lang.T("왼쪽에서 기체를 고르고 [알림 켜기]를 눌러 주세요.", "Choose a vehicle on the left and press [Turn alerts on].");
        else if (vw != null && twinOn && olderError == null && ViewSet.Any(u => AlertCore.NotAsked(alertState.Older, u, sortDl))) { aInfo.ForeColor = CAccentText; aInfo.Text = TwinWait; }
        else if (vw != null && twinOn) aInfo.Text = Lang.T("받으면 내 기체에서도 나오게 맞춰 넣어요  ·  닮은 기체: ", "Skins you install are adapted to your vehicle  ·  Look-alikes: ") + UnitLabels(AlertCore.TwinsOf(viewUnit).ToList(), Lang.En ? 2 : 4);
        else if (vw != null && !vw.On) aInfo.Text = Lang.T("이 기체는 알림이 꺼져 있어서 새 스킨을 확인하지 않아요.", "Alerts are off for this vehicle, so new skins are not checked.");
        else if (checking) aInfo.Text = Lang.T("워썬더 라이브를 확인하는 중…", "Checking War Thunder Live…") + AlertCore.Progress;
        else if (alertError != null) { aInfo.ForeColor = CWarn; aInfo.Text = alertError + (nextCheck < DateTime.MaxValue ? "  ·  " + nextCheck.ToString("HH:mm") + Lang.T("에 다시 확인해요", " - next try") : ""); }
        else if (lastOk > DateTime.MinValue) aInfo.Text = Lang.T("마지막 확인 ", "Last check ") + lastOk.ToString("HH:mm") + Lang.T("  ·  다음 확인 ", "  ·  Next check ") + nextCheck.ToString("HH:mm") + Lang.T("  ·  창을 닫아도 계속 확인해요", "  ·  Keeps checking after you close the window");
        else aInfo.Text = Lang.T("30분마다 확인해요  ·  창을 닫아도 계속 확인해요", "Checks every 30 minutes  ·  Keeps checking after you close the window");
        aCheckBtn.Enabled = !checking;
        if (tray != null) tray.Text = Lang.T("워썬더 모드 매니저", "War Thunder Mod Manager") + (n > 0 ? Lang.T(" - 새 스킨 ", " - new skins: ") + n + Lang.T("개", "") : "");
    }

    void DrawWatch(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var w = wList.Items[e.Index] as WatchItem; var k = wList.Items[e.Index] as KindRow; bool sel = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics; var b = e.Bounds;
        using (var bg = new SolidBrush(sel ? CNavSel : k != null ? CBg : CPanel)) g.FillRectangle(bg, b);
        if (sel) using (var br = new SolidBrush(CAccent)) g.FillRectangle(br, b.X, b.Y, S(3), b.Height);
        var vc = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        long[] st; if (!rowStat.TryGetValue(wList.Items[e.Index], out st))
        {
            var ps = alertState.Posts.Where(p => k != null ? InKind(p, k.Kind, k.Nation) : p.Units.Contains(w.Unit)).ToList();
            rowStat[wList.Items[e.Index]] = st = new[] { ps.Count, DownloadSum(ps), ps.Any(p => p.New) ? 1 : 0 };
        }
        int cr = b.Right - S(88), cw = S(30);
        TextRenderer.DrawText(g, st[0].ToString(), smallFont, new Rectangle(cr - cw, b.Y, cw, b.Height), st[2] > 0 ? CAccent : st[0] == 0 ? CMuted : CSub, vc | TextFormatFlags.Right);
        TextRenderer.DrawText(g, "↓ " + AlertCore.Count(st[1]), smallFont, new Rectangle(b.Right - S(86), b.Y, S(54), b.Height), CAccentText, vc | TextFormatFlags.Right | TextFormatFlags.NoPadding);
        int tx = b.X + (k != null ? S(14) : S(24));
        TextRenderer.DrawText(g, k != null ? k.ToString() : w.Name.Replace(" (" + w.Nation + ")", ""), wList.Font, new Rectangle(tx, b.Y, Math.Max(10, cr - cw - tx), b.Height), sel || k != null ? CAccentText : w.On ? CFg : CMuted, vc | TextFormatFlags.Left);   // 알림을 끈 기체는 흐리게
        if (k != null) return;
        TextRenderer.DrawText(g, "✕", smallFont, new Rectangle(b.Right - S(32), b.Y, S(28), b.Height), CMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
    static string When(long unix)
    {
        var d = AlertCore.Local(unix); int days = (DateTime.Today - d.Date).Days;
        return days <= 0 ? Lang.T("오늘 ", "Today ") + d.ToString("HH:mm") : days == 1 ? Lang.T("어제", "Yesterday") : days < 7 ? days + Lang.T("일 전", " days ago") : d.ToString(d.Year == DateTime.Today.Year ? Lang.T("M월 d일", "MMM d") : Lang.T("yyyy년 M월", "MMM yyyy"), Lang.Culture);
    }

    string SubText(SkinPost p, bool withNames)
    {
        // 닮은 기체도 볼 때: 내 기체용이 아닌 글에는 어느 기체용인지 적는다
        if (twinOn && viewUnit != null && !p.Units.Contains(viewUnit)) return Lang.T("", "For ") + UnitLabels(p.Units.Where(u => ViewSet.Contains(u)).Take(2).ToList()) + Lang.T("용", "") + "  ·  " + SubTail(p);
        var names = p.Units.Select(u => { var w = watch.FirstOrDefault(x => x.Unit == u); return w == null ? null : w.Name; }).Where(x => x != null);
        return (withNames ? string.Join(", ", names) + "  ·  " : "") + SubTail(p);
    }
    static string SubTail(SkinPost p)
    {
        return When(p.Created) + (p.Downloads >= 0 ? "  ·  ↓ " + AlertCore.Count(p.Downloads) : "") + (p.Size > 0 ? "  ·  " + Math.Max(1, p.Size / 1048576) + " MB" : "") + "  ·  " + p.Author;
    }

    void DrawDelBtn(Graphics g, Rectangle b)
    {
        using (var path = Gfx.Round(b, S(4))) using (var pn = new Pen(COff)) g.DrawPath(pn, path);
        TextRenderer.DrawText(g, Lang.T("삭제", "Delete"), smallFont, b, CWarn, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    void DrawGetBtn(Graphics g, SkinPost p, Rectangle b)
    {
        bool busy = p.Progress >= 0, wait = !busy && ready.Any(r => r.Key.Id == p.Id);   // wait = 다 받아서 넣기만 하면 됨
        if (wait)
        {
            Gfx.Fill(g, CAccent, new RectangleF(b.X, b.Y, b.Width, b.Height), S(4));
            TextRenderer.DrawText(g, Lang.T("다 받음 · 넣기", "Ready · Add"), smallFont, b, CDark, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        string bt = busy ? Lang.T("받는 중 ", "Getting ") + p.Progress + "%" : !p.IsZip() ? Lang.T("글에서 받기", "Open post") : p.Installed ? Lang.T("✓ 다시 받기", "✓ Get again") : Lang.T("받아서 넣기", "Install");
        using (var path = Gfx.Round(b, S(4)))
        {
            using (var pn = new Pen(p.Installed || !p.IsZip() ? COff : CAccentText)) g.DrawPath(pn, path);
            if (busy) Gfx.Fill(g, CNavSel, new RectangleF(b.X + 1, b.Y + 1, Math.Max(S(8), (b.Width - 2) * p.Progress / 100f), b.Height - 2), S(4));
        }
        TextRenderer.DrawText(g, bt, smallFont, b, p.Installed || !p.IsZip() ? CSub : CAccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // 사진 전체를 칸 가운데에. 비율이 달라 남는 자리는 어두운 색
    // 이미 본 글은 사진 위에 회색을 덮는다
    static void Dim(Graphics g, Rectangle pic) { using (var b = new SolidBrush(Color.FromArgb(135, 62, 67, 74))) g.FillRectangle(b, pic); }
    static void DrawFit(Graphics g, Image im, Rectangle pic, InterpolationMode mode)
    {
        using (var bg = new SolidBrush(CField)) g.FillRectangle(bg, pic);
        var s = AlertCore.FitSize(im.Size, pic.Size); g.InterpolationMode = mode;
        g.DrawImage(im, new Rectangle(pic.X + (pic.Width - s.Width) / 2, pic.Y + (pic.Height - s.Height) / 2, s.Width, s.Height));
    }

    // 전체화면 카드 한 장
    void DrawCard(Graphics g, Rectangle c, int i, bool sel)
    {
        var p = pList.Items[i] as SkinPost; if (p == null) { DrawMore(g, c); return; }
        using (var bg = new SolidBrush(sel ? CSel : CPanel)) g.FillRectangle(bg, c);
        var pic = new Rectangle(c.X, c.Y, c.Width, grid.PicSize.Height); var im = p.Big ?? p.Thumb;
        if (p.Big == null && !bigTried.Contains(p.Id) && !thumbAsked) { thumbAsked = true; Ui(delegate { thumbAsked = false; LoadThumbs(); }); }
        if (im != null) DrawFit(g, im, pic, InterpolationMode.Bilinear);
        else { using (var bg = new SolidBrush(CField)) g.FillRectangle(bg, pic); using (var f = Gfx.IconFont(28f)) TextRenderer.DrawText(g, "\uEB9F", f, pic, CMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (p.Seen) Dim(g, pic);
        if (p.New && !p.Seen) Gfx.Pill(g, Lang.T("새 글", "New"), smallFont, CNavSel, CAccentText, pic.X + S(10), pic.Y + S(20), sc, false);
        var b = grid.ButtonOf(c); DrawGetBtn(g, p, b); if (p.CanDelete) { b = grid.DelOf(c); DrawDelBtn(g, b); } var tf = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, p.Title, pList.Font, new Rectangle(c.X + S(12), pic.Bottom + S(8), c.Width - S(24), S(28)), p.Seen ? CMuted : CFg, tf);
        TextRenderer.DrawText(g, SubText(p, viewUnit == null), smallFont, new Rectangle(c.X + S(12), b.Y, b.X - c.X - S(24), b.Height), p.Seen ? CMuted : CSub, tf);
        if (sel) using (var pn = new Pen(CAccent, S(2))) g.DrawRectangle(pn, c.X + 1, c.Y + 1, c.Width - 2, c.Height - 2);
    }

    void DrawPost(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        if (pList.Items[e.Index] is MoreRow) { DrawMore(e.Graphics, e.Bounds); return; }
        var p = (SkinPost)pList.Items[e.Index]; bool sel = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(sel ? CSel : CPanel)) g.FillRectangle(bg, e.Bounds);
        using (var pn = new Pen(CLine)) g.DrawLine(pn, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        int ph = e.Bounds.Height - S(24), mid = e.Bounds.Y + e.Bounds.Height / 2; var pic = new Rectangle(e.Bounds.X + S(12), e.Bounds.Y + S(12), ph * 16 / 9, ph);
        var ahead = pList.Items[Math.Min(pList.Items.Count - 1, e.Index + 6)] as SkinPost;   // 6줄 아래 사진까지 미리
        if (p.Thumb != null && ahead != null && ahead.Thumb == null && !thumbTried.Contains(ahead.Id) && !thumbAsked) { thumbAsked = true; Ui(delegate { thumbAsked = false; LoadThumbs(); }); }
        if (p.Thumb != null) DrawFit(g, p.Thumb, pic, InterpolationMode.HighQualityBicubic);
        else
        {
            if (!thumbTried.Contains(p.Id) && !thumbAsked) { thumbAsked = true; Ui(delegate { thumbAsked = false; LoadThumbs(); }); }
            Gfx.Fill(g, CField, pic, S(4)); using (var f = Gfx.IconFont(14f)) TextRenderer.DrawText(g, "\uEB9F", f, pic, CMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }

        var b = new Rectangle(e.Bounds.Right - S(128), mid - S(17), S(114), S(34)); DrawGetBtn(g, p, b); if (p.CanDelete) { b = new Rectangle(b.X - S(66), b.Y, S(60), b.Height); DrawDelBtn(g, b); }

        int tx = pic.Right + S(14), right = b.X - S(12);
        if (p.Seen) Dim(g, pic);
        if (p.New && !p.Seen) tx += Gfx.Pill(g, Lang.T("새 글", "New"), smallFont, CNavSel, CAccentText, tx, mid - S(14), sc, false) + S(8);
        TextRenderer.DrawText(g, p.Title, pList.Font, new Rectangle(tx, mid - S(28), Math.Max(10, right - tx), S(28)), p.Seen ? CMuted : CFg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        tx = pic.Right + S(14);
        string sub = SubText(p, viewUnit == null);   // 기체를 고르면 이름은 뺀다 (모두 같은 기체라서)
        TextRenderer.DrawText(g, sub, smallFont, new Rectangle(tx, mid + S(2), Math.Max(10, right - tx), S(24)), p.Seen ? CMuted : CSub, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    // 맨 아래 줄. 이 줄이 보이면 (= 끝까지 내렸으면) 이전 글을 불러온다
    void DrawMore(Graphics g, Rectangle r)
    {
        using (var bg = new SolidBrush(CBg)) g.FillRectangle(bg, r);
        var w = watch.FirstOrDefault(x => x.Unit == viewUnit); bool done = w != null && AlertCore.OlderDone(alertState.Older, ViewSet, sortDl);
        string a = w == null ? (sortDl ? Lang.T("기체를 하나 고르면 사이트 전체에서 많이 받은 순으로 나와요", "Choose a vehicle to see the most downloaded skins on the whole site") : Lang.T("기체를 하나 고르면 한 달보다 오래된 스킨도 볼 수 있어요", "Choose a vehicle to see skins older than a month")) : done ? (pList.Items.Count > 1 ? Lang.T("워썬더 라이브에 있는 스킨이 다 나왔어요", "That's every skin on War Thunder Live") : Lang.T("워썬더 라이브에 올라온 ", "No skins on War Thunder Live for ") + w.Name + Lang.T(" 스킨이 없어요", ""))
            : olderError != null ? Lang.T("스킨을 더 불러오지 못했어요. 누르면 다시 해요\n", "Could not load more skins. Click to try again\n") + olderError : twinOn && ViewSet.Any(u => AlertCore.NotAsked(alertState.Older, u, sortDl)) ? TwinWait : Lang.T("스킨을 더 불러오는 중…", "Loading more skins…");
        TextRenderer.DrawText(g, a, smallFont, r, olderError != null && !done && w != null ? CWarn : CSub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (w != null && !done) AskOlder();
    }
    void StartOlder()
    {
        var w = watch.FirstOrDefault(x => x.Unit == viewUnit); if (w == null || olderBusy || !Visible || curPage != AlertPage || AlertCore.OlderDone(alertState.Older, ViewSet, sortDl)) return;
        olderBusy = true; pList.Invalidate(); string unit = w.Unit; bool dl = sortDl, twin = twinOn; var units = ViewSet; long cut = AlertCore.DlCutoff(alertState.Older, units);
        var st = alertState.Older.Where(k => units.Contains(k.Key.Split('|')[0])).ToDictionary(k => k.Key, k => k.Value);
        var have = new HashSet<long>(alertState.Posts.Where(p => p.Units.Any(u => units.Contains(u) && alertState.Exact.Contains(u)) && (dl ? p.Downloads >= cut : !p.Dl)).Select(p => p.Id));
        ThreadPool.QueueUserWorkItem(delegate
        {
            var r = AlertCore.LoadOlder(units, st, have, dl);
            Ui(delegate
            {
                olderBusy = false; var now = watch.FirstOrDefault(x => x.Unit == unit); if (now == null) return;
                if (viewUnit == unit && sortDl == dl && twinOn == twin) olderError = r.Error;
                AlertCore.MergeOlder(alertState, watch, r, dl);
                try { AlertCore.SaveState(alertDir, alertState); } catch { }
                FillPosts(); UpdateAlertInfo(); LoadThumbs();
            });
        });
    }

    // 사진은 뒤에서 한 번에 6장씩. 한 장 끝날 때마다 지금 보이는 것부터 다시 고른다
    void LoadThumbs()
    {
        if (NoActivate && !TrayTest) return;
        if (!Visible || curPage != AlertPage || thumbActive >= ThumbMax) return;
        if (bigView) { LoadBigThumbs(); return; }
        string dir = alertDir;
        foreach (var p0 in pList.Items.Cast<object>().Skip(Math.Max(0, pList.TopIndex)).Take(pList.ClientSize.Height / pList.ItemHeight + 10).OfType<SkinPost>().Where(p => p.Thumb == null && !thumbTried.Contains(p.Id)).Take(ThumbMax - thumbActive).ToList())
        {
            var p = p0; thumbTried.Add(p.Id); thumbActive++;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Image im = null; try { im = AlertCore.LoadThumb(dir, p, true); } catch { }
                Ui(delegate { thumbActive--; if (im != null) { p.Thumb = im; RedrawPost(p); } LoadThumbs(); });
            });
        }
    }

    // 전체화면: 보이는 카드의 큰 사진. 메모리를 아끼려고 안 보이는 것은 80장까지만 남긴다
    void LoadBigThumbs()
    {
        var see = grid.NearItems().Select(i => pList.Items[i]).OfType<SkinPost>().ToList(); var size = grid.PicSize; string dir = alertDir;
        var have = alertState.Posts.Where(p => p.Big != null).ToList();
        if (have.Count > 80) foreach (var p in have.Except(see).Take(have.Count - 60)) { p.Big.Dispose(); p.Big = null; bigTried.Remove(p.Id); }
        foreach (var p0 in see.Where(p => p.Big == null && !bigTried.Contains(p.Id)).Take(ThumbMax - thumbActive).ToList())
        {
            var p = p0; bigTried.Add(p.Id); thumbActive++; bool needSmall = p.Thumb == null; var th = p.Thumb; bool tall = th != null && th.Height * 386 >= th.Width * 360;
            ThreadPool.QueueUserWorkItem(delegate
            {
                // 저장해 둔 작은 사진이 있으면 그것부터 보여 준다
                if (needSmall && !File.Exists(AlertCore.BigPath(dir, p.Id)))
                {
                    Image sm = null; try { sm = AlertCore.LoadThumb(dir, p, false); } catch { }
                    if (sm != null && !AlertCore.GoodThumb(sm)) { sm.Dispose(); sm = null; }
                    if (sm != null) { tall = sm.Height * 386 >= sm.Width * 360; Ui(delegate { if (p.Thumb == null) { p.Thumb = sm; RedrawPost(p); } else sm.Dispose(); }); }
                }
                Image im = null; try { im = AlertCore.LoadBigThumb(dir, p, size, tall); } catch { }
                Ui(delegate { thumbActive--; if (im != null) { p.Big = im; RedrawPost(p); } LoadThumbs(); });
            });
        }
    }

    void OpenPost() { var p = pList.SelectedItem as SkinPost; if (p != null) OpenUrl(AlertCore.PostUrl(p.Id)); }

    // 두 번 누르면 큰 창. 하나만 띄운다
    void ShowBig(SkinPost p)
    {
        if (viewer != null) viewer.Close();
        var wa = Screen.FromControl(this).WorkingArea; int w = Math.Min(S(1500), wa.Width * 88 / 100), h = Math.Min(S(1000), wa.Height * 90 / 100);
        var v = new PostViewer(p, SubText(p, true), sc, Btn, MakePrimary, delegate { OpenUrl(AlertCore.PostUrl(p.Id)); }) { Icon = Icon, StartPosition = FormStartPosition.Manual, Size = new Size(w, h) };
        v.Location = NoActivate ? new Point(-6000, -5000) : new Point(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2);
        v.FormClosed += delegate { if (viewer == v) viewer = null; };
        v.Activated += delegate { if (ready.Count > 0 || failText != null) Ui(ShowWaiting); };
        viewer = v; v.Show(this);
        if (!p.Seen) { p.Seen = true; RedrawPost(p); try { AlertCore.SaveState(alertDir, alertState); } catch { } }
    }

    // ---------- 받아서 넣기 ----------
    static void DeleteTemp(string zip) { try { Directory.Delete(Path.GetDirectoryName(zip), true); } catch { } }

    // 이 글의 줄(카드)만 다시 그린다. 목록 전체를 다시 그리면 깜빡인다
    void RedrawPost(SkinPost p)
    {
        int k = pList.Items.IndexOf(p); if (k < 0) return;
        pList.Invalidate(pList.GetItemRectangle(k)); grid.Invalidate(grid.RectOf(k));
    }
    void GetPost(SkinPost p)
    {
        p.Want = viewUnit;
        if (!p.IsZip())
        {
            if (MessageBox.Show(this, Lang.T("이 스킨은 zip 파일이 아니라서 바로 넣을 수 없습니다.\n(파일: ", "This skin is not a zip file, so it can't be installed directly.\n(file: ") + (p.FileName == "" ? Lang.T("없음", "none") : p.FileName) + Lang.T(")\n\n글을 열까요? 받은 파일은 압축을 풀고 [스킨 → + 스킨 추가 → 폴더]로 넣으면 됩니다.", ")\n\nOpen the post? Extract the file you download, then add it with [Skins → + Add skin → folder]."), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Process.Start(AlertCore.PostUrl(p.Id));
            return;
        }
        if (ready.Any(r => r.Key.Id == p.Id)) { InstallReady(); return; }
        if (downloading != null) { if (downloading != p) MessageBox.Show(this, Lang.T("다른 스킨을 받는 중입니다. 끝난 다음 다시 눌러 주세요.", "Another skin is downloading. Try again when it is done."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        downloading = p; p.Progress = 0; RedrawPost(p);
        string name = new string(p.FileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        string zip = Path.Combine(Path.GetTempPath(), "wtsel_dl_" + DateTime.Now.Ticks, name);
        ThreadPool.QueueUserWorkItem(delegate
        {
            string err = null;
            try { AlertCore.Download(p.FileLink, zip, 2000000000L, delegate (int pc) { Ui(delegate { if (p.Progress >= 0) { p.Progress = pc; RedrawPost(p); } }); }); }
            catch (Exception ex) { err = AlertCore.ErrText(ex); DeleteTemp(zip); }
            Ui(delegate { Downloaded(p, zip, err); });
        });
    }

    // 다 받으면 묻지 않고 바로 넣는다. 묻는 것은 고른 기체에서 안 나오는 스킨일 때뿐이고, 그때는 이 창을 볼 때까지 기다린다
    string failText, doneText, tellDone; DateTime doneUntil; bool readyTold;   // 넣지 못한 내용 / 넣은 내용 (단추 위 줄) / 풍선으로 알릴 내용 / 풍선을 이미 띄웠는지
    bool quiet, askLater; readonly HashSet<long> mustAsk = new HashSet<long>();   // quiet = 묻지 않고 넣는 중, askLater = 물어봐야 하는데 창을 안 보고 있음, mustAsk = 그래서 기다리는 글
    void Downloaded(SkinPost p, string zip, string err)
    {
        downloading = null; p.Progress = -1;
        if (err != null) { failText = Lang.T("스킨을 받지 못했습니다.\n\n", "Could not download the skin.\n\n") + p.Title + "\n\n" + err; readyTold = false; }
        else ready.Add(new KeyValuePair<SkinPost, string>(p, zip));
        RedrawPost(p); Safe(InstallReady);
        if (InFront) ShowWaiting(); else TellReady();
    }
    // 사용자가 이 프로그램을 보고 있을 때만 참. 게임이나 다른 창을 쓰는 동안에는 창을 띄우지 않고 기다린다
    public static Func<Form> FrontForm = delegate { return ActiveForm; };   // 점검용으로 바꿀 수 있음
    bool InFront { get { var a = FrontForm(); return Visible && WindowState != FormWindowState.Minimized && a != null && (a == this || a == viewer); } }
    // 창으로 돌아왔을 때(알트탭 포함) 기다리던 것을 보여 준다
    void ShowWaiting()
    {
        if (!InFront || installingReady) return;
        tellDone = null;
        if (failText != null) { string t = failText; failText = null; Ask(this, t, MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1); }
        Safe(InstallReady);
    }
    // 창을 안 보고 있으면 풍선으로 한 번만 (전투 중이면 끝난 뒤에)
    void TellReady()
    {
        if (readyTold || (ready.Count == 0 && failText == null && tellDone == null) || AlertCore.InBattle()) return;
        readyTold = true; string d = tellDone; tellDone = null; Action open = delegate { ShowFromTray(AlertPage); };
        if (failText != null) Balloon(Lang.T("스킨을 넣지 못했어요", "Skin was not added"), failText, open);
        else if (ready.Count > 0) Balloon(Lang.T("스킨을 다 받았어요", "Skin downloaded"), ready[ready.Count - 1].Key.Title + Lang.T("\n고른 기체용이 아니에요. 누르면 넣을지 물어봅니다.", "\nIt is not for the vehicle you chose. Click to decide."), open);
        else Balloon(Lang.T("스킨을 넣었어요", "Skin added"), d, open);
    }

    bool installingReady;
    // 창이 숨어 있거나 게임이 전투 중이어도 넣을 수 있다 (UserSkins 폴더에 파일만 넣는다)
    void InstallReady()
    {
        if (installingReady || ready.Count == 0) return;
        installingReady = true; int i = 0;
        try
        {
            while (i < ready.Count)
            {
                var r = ready[i]; if (mustAsk.Contains(r.Key.Id) && !InFront) { i++; continue; }
                ready.RemoveAt(i); askLater = false; quiet = true;
                try { wantUnits = r.Key.Want != null ? new List<string> { r.Key.Want } : r.Key.Units; var nf = InstallSkins(new[] { r.Value }); if (nf.Count > 0) { r.Key.Installed = true; r.Key.Folders = nf.Concat(r.Key.Folders).Distinct(StringComparer.OrdinalIgnoreCase).Where(x => Directory.Exists(Path.Combine(UserSkinsDir, x))).ToList(); AlertCore.SaveState(alertDir, alertState); } }
                finally
                {
                    wantUnits = null; quiet = false;
                    if (askLater) { ready.Insert(i++, r); mustAsk.Add(r.Key.Id); readyTold = false; } else { mustAsk.Remove(r.Key.Id); DeleteTemp(r.Value); }
                }
            }
        }
        finally { installingReady = false; pList.Invalidate(); grid.Invalidate(); UpdateAlertInfo(); }
    }
    // ---------- 넣은 스킨 지우기 ----------
    // 폴더 이름을 적어 두지 않은 글 (1.5.2 전에 넣은 것): 파일 이름으로 찾는다. 다른 글이 넣은 폴더는 뺀다
    List<string> GuessFolders(SkinPost p, List<string> dirs)
    {
        string n = SkinCore.CleanName(Path.GetFileNameWithoutExtension(p.FileName ?? "")); if (n == "") return new List<string>();
        var taken = new HashSet<string>(alertState.Posts.Where(x => x != p).SelectMany(x => x.Folders).Concat(alertState.Posts.Where(x => x != p && x.Installed).Select(x => SkinCore.CleanName(Path.GetFileNameWithoutExtension(x.FileName ?? "")))), StringComparer.OrdinalIgnoreCase); taken.Remove(n);
        return dirs.Where(d => !taken.Contains(d) && (string.Equals(d, n, StringComparison.OrdinalIgnoreCase) || Enumerable.Range(1, Math.Max(0, d.Length - 1)).Any(i => d[i] == '_' && i == d.IndexOf('_') && d.Substring(0, i).Any(char.IsDigit) && string.Equals(d, SkinCore.FolderName(d.Substring(0, i), n, 2), StringComparison.OrdinalIgnoreCase)))).ToList();
    }
    // 스킨 폴더가 없어졌으면 (스킨 화면이나 탐색기에서 지움) 다시 [받아서 넣기]로
    void SyncInstalled()
    {
        if (alertState == null || !Directory.Exists(UserSkinsDir)) return; bool ch = false; List<string> dirs = null;
        foreach (var p in alertState.Posts.Where(x => x.Installed))
        {
            if (p.Folders.Count == 0) { if (dirs == null) dirs = Directory.GetDirectories(UserSkinsDir).Select(Path.GetFileName).ToList(); p.Folders = GuessFolders(p, dirs); ch |= p.Folders.Count > 0; continue; }
            int c0 = p.Folders.Count; p.Folders = p.Folders.Where(x => Directory.Exists(Path.Combine(UserSkinsDir, x))).ToList(); if (p.Folders.Count == 0) p.Installed = false; ch |= p.Folders.Count != c0;
        }
        if (!ch) return; try { AlertCore.SaveState(alertDir, alertState); } catch { } if (pList != null) { pList.Invalidate(); grid.Invalidate(); }
    }
    void DeletePost(SkinPost p)
    {
        SyncInstalled(); if (!p.CanDelete) return;
        if (p.Folders.Count == 0)
        {
            if (Ask(this, Lang.T("이 스킨의 폴더를 찾지 못했어요. 이미 지웠거나 폴더 이름이 바뀐 것 같아요.\n\n스킨 화면을 열어서 직접 찾아볼까요?", "The folder of this skin was not found. It may be deleted already, or renamed.\n\nOpen the Skins page to look for it?"), MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1) == DialogResult.Yes) ShowPage(3);
            return;
        }
        var fs = p.Folders.ToList();
        if (!AskDelete(this, string.Join("\n", fs.Select(x => "'" + x + "'")) + Lang.T("\n\n이 스킨을 지울까요?\n\n폴더가 휴지통으로 갑니다. (휴지통에서 되살릴 수 있습니다)", "\n\nDelete this skin?\n\nIts folder goes to the Recycle Bin. (You can restore it from there.)"))) return;
        try { foreach (var x in fs) FileSystem.DeleteDirectory(Path.Combine(UserSkinsDir, x), UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
        finally { RefreshSkins(null); RedrawPost(p); }
        doneText = Lang.T("✓ 지웠어요: ", "✓ Deleted: ") + string.Join(", ", fs.Take(2)) + Lang.T("  ·  휴지통에서 되살릴 수 있어요", "  ·  You can restore it from the Recycle Bin"); doneUntil = DateTime.Now.AddSeconds(30); UpdateAlertInfo();
    }
    // 묻지 않고 넣은 결과. 창 대신 단추 위 줄에 적고, 창을 안 보고 있으면 풍선으로 알린다
    void QuietResult(List<string> done, List<string> problems)
    {
        if (done.Count > 0)
        {
            doneText = Lang.T("✓ 넣었어요: ", "✓ Added: ") + string.Join(", ", done.Take(2)) + (done.Count > 2 ? Lang.T(" 외 " + (done.Count - 2) + "개", " and " + (done.Count - 2) + " more") : "") + (quietFit ? Lang.T("  ·  내 기체에 맞춤", "  ·  adapted to your vehicle") : "") + (string.IsNullOrEmpty(quietAlso) ? "" : Lang.T("  ·  같이 나오는 기체: ", "  ·  also on: ") + quietAlso) + Lang.T("  ·  게임에서는 도색 화면의 새로고침(↻)", "  ·  In the game, press refresh (↻) in customization");
            doneUntil = InFront ? DateTime.Now.AddSeconds(30) : DateTime.MaxValue; if (!InFront) { tellDone = string.Join(", ", done.Take(2)) + Lang.T("\n게임에서는 도색 화면의 새로고침(↻)을 누르면 나와요.", "\nIn the game, press refresh (↻) in the customization screen."); readyTold = false; }
        }
        if (problems.Count > 0) { failText = Lang.T("스킨을 넣지 못했습니다.\n\n", "The skin was not added.\n\n") + string.Join("\n", problems.Select(x => "  • " + x)); readyTold = false; }
    }
}