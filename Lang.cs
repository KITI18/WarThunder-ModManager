// 언어 (2026-12-22): 한국어 / English. 화면에 나오는 글은 모두 Lang.T("한국어", "English") 로 적는다.
//  settings.txt 의 lang=ko|en. 없으면: settings.txt 가 이미 있으면 한국어, 처음 켜는 컴퓨터면 윈도우 언어(한국어가 아니면 영어).
//  폴더 이름(격납고, 사운드, 스킨알림 등)과 자료 파일 안의 글은 언어와 상관없이 그대로 둔다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

static class Lang
{
    public static bool En;
    public static string T(string ko, string en) { return En ? en : ko; }
    public static CultureInfo Culture { get { return En ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture; } }

    public static void Load(string root)
    {
        string p = Path.Combine(root, "settings.txt"); bool there = false;
        try
        {
            there = File.Exists(p);
            if (there) foreach (var l in File.ReadAllLines(p, Encoding.UTF8))
            {
                string s = l.TrimStart((char)0xFEFF).Trim();
                if (s == "lang=en") { En = true; return; }
                if (s == "lang=ko") { En = false; return; }
            }
        }
        catch { }
        En = !there && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ko";
    }

    static readonly Dictionary<string, string> nations = new Dictionary<string, string>
    {
        { "미국", "USA" }, { "독일", "Germany" }, { "소련", "USSR" }, { "영국", "Britain" }, { "일본", "Japan" }, { "중국", "China" },
        { "이탈리아", "Italy" }, { "프랑스", "France" }, { "스웨덴", "Sweden" }, { "이스라엘", "Israel" }, { "기타", "Other" }
    };
    public static string Nation(string ko) { string e; return En && ko != null && nations.TryGetValue(ko, out e) ? e : ko; }

    // 같이 들어 있는 격추음 파일의 영어 이름 (파일 이름은 그대로)
    static readonly Dictionary<string, string> kills = new Dictionary<string, string>
    {
        { "1_잭팟", "1_Jackpot" }, { "2_잭팟_팡파레끝", "2_Jackpot, fanfare ending" }, { "3_잭팟_콰광끝", "3_Jackpot, boom ending" }, { "4_잭팟_불꽃놀이끝", "4_Jackpot, fireworks ending" },
        { "5_레벨업", "5_Level up" }, { "6_슬롯머신_철컹", "6_Slot machine, clunk" }, { "7_8비트_승리", "7_8-bit victory" }, { "8_레이저_콰광", "8_Laser, boom" },
        { "9_오케스트라_쾅쾅쾅", "9_Orchestra hits" }, { "10_드럼롤_심벌", "10_Drum roll, cymbal" }, { "11_베이스드롭", "11_Bass drop" }, { "12_잭팟_끝까지띠리링", "12_Jackpot, ringing to the end" }
    };
    public static string KillName(string name) { string e; return En && name != null && kills.TryGetValue(name, out e) ? e : name; }

    public const string Help =
        "■ How to use it\n" +
        "  1. Close the game.\n" +
        "  2. Choose a hangar, sound pack or kill sound from the menu on the left.\n" +
        "  3. Press [Apply] once at the bottom to put all your changes in the game.\n" +
        "  • An orange status line at the bottom means some changes are not applied yet.\n\n" +
        "■ Hangar\n" +
        "  • Click the circle, or double-click a row, to choose that hangar.\n" +
        "  • New hangar: [+ Add hangar] under the list → a zip file or an extracted folder (extract rar/7z first).\n" +
        "  • If the hangar does not change, set the hangar to default in the game's settings (event hangars override it).\n" +
        "  • Preview picture: preview.jpg in the hangar's folder\n\n" +
        "■ Sound Packs\n" +
        "  • Click the box to turn a pack on or off. Several can be on, but only one of those that change the same files.\n" +
        "  • [Game default sound] at the top, or [Turn all off], goes back to the original sounds (kill sound included).\n" +
        "  • Turn on the custom sound mod option in the game's sound settings. 'Sound modification enabled' at the top right of the hangar means it works.\n" +
        "  • This program does what mod readmes ask for: creating the mod folder, editing config.blk, and lines such as useLoopsForGunSound.\n\n" +
        "■ Kill Sound\n" +
        "  • Click a row to choose it, or ▶ on the left to listen. [Add file] adds your own wav file.\n" +
        "  • [No change] = War Thunder's own kill sound, [Sound pack default] = the kill sound of the pack that is on. Both keep their original volume.\n" +
        "  • All other kill sounds are added at the same volume, and the preview plays at about that volume.\n\n" +
        "■ Skins\n" +
        "  • Drop skin zip files on the Skins page. They are sorted into one folder per vehicle (e.g. F-15EX_Name) in the game's UserSkins folder. The game can stay open.\n" +
        "  • A skin for several vehicles gets one folder per vehicle, but identical picture files use disk space only once.\n" +
        "  • Press refresh (↻) next to the user skins in the game's customization screen to see them. Name in the list = folder name.\n" +
        "  • Switch between [All], [Air] and [Ground], then click a nation or vehicle to see only its skins. A skin for vehicles of several nations is listed under each of them.\n" +
        "  • Delete a skin with ✕ on its row, the Delete key, or the [Delete] button. You are asked first, and it goes to the Recycle Bin.\n" +
        "  • Extract rar/7z files first, then use [+ Add skin → folder].\n\n" +
        "■ Skin Alerts\n" +
        "  • Vehicles with alerts on are checked on War Thunder Live every 30 minutes, and you are told when a new skin appears. Add vehicles with [+ Add vehicle].\n" +
        "  • Switch between [All], [Air] and [Ground], then click a nation or vehicle to see only its skins. The number is the skin count, ↓ is downloads.\n" +
        "  • The list starts with the last month. Choose a vehicle and scroll down to load older skins.\n" +
        "  • Full screen (button at the top right, or F11) shows skins as large picture cards. Esc goes back.\n" +
        "  • Skins you have enlarged turn grey, so you can tell what you have already seen.\n" +
        "  • [Newest] and [Most downloaded] change the order. With a vehicle chosen, [Most downloaded] covers the whole site.\n" +
        "  • With a vehicle chosen, [Turn alerts off] appears at the top right. Vehicles with alerts off have a dimmed name. ✕ = remove from the list.\n" +
        "  • Double-click a skin to enlarge it (← → other pictures, Esc closes). [Open website] opens its post on War Thunder Live.\n" +
        "  • After you close the window it stays as an icon at the right of the taskbar and keeps checking. To close it completely, right-click the icon → Exit.\n" +
        "  • Alerts are held during a battle and shown afterwards.\n" +
        "  • Files are downloaded only when you press [Install], and sorted into folders per vehicle.\n" +
        "  • You can play while a skin downloads. It is added right away, without asking. Only if the skin will not show up on the vehicle you chose, you are asked when you come back to this window.\n" +
        "  • To remove a skin you installed, press [Delete] next to [Get again]. Its folder goes to the Recycle Bin.\n" +
        "  • Skins are found with the same vehicle filter as War Thunder Live (Country / Type / Class / Vehicle), so only skins for the chosen vehicle appear.\n" +
        "  • With a vehicle chosen, [Show look-alikes] also lists skins of vehicles with the same or nearly the same shape. Skins you install are adapted to your vehicle. On vehicles that differ a little, the pattern may be off in places.\n" +
        "  • Use [Choose…] next to it to add or remove look-alikes yourself. If a vehicle you add has a different shape, the pattern may be far off.\n" +
        "  • If a downloaded skin is not for the vehicle you chose and cannot be adapted, you are told before it is added.\n" +
        "  • Skins whose vehicle the site did not recognise are missing from its filter and may not appear.\n\n" +
        "■ Other\n" +
        "  • The gear button at the top right changes the language, the game folder, and the hangar, sound pack and kill sound folders.\n" +
        "  • If a game update resets your settings, the status line shows it. Press [Apply] again.\n" +
        "  • The settings and files from before each change are kept in 격납고\\backup (hangar) and 사운드\\backup (sound), up to the last 20.";
}
