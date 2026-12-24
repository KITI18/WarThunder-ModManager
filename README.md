# 워썬더 모드 매니저 (War Thunder Mod Manager)

**한국어** | [English](#english)

War Thunder의 격납고, 사운드팩, 격추음, 스킨을 한 화면에서 바꾸는 Windows 프로그램입니다.
[War Thunder Live](https://live.warthunder.com)에 내 기체의 새 스킨이 올라오면 알려 주고, 단추 하나로 받아서 넣어 줍니다. 화면 글자는 한국어와 영어를 지원합니다.

### 격납고

![격납고 화면](screen-hangar.png)

### 사운드팩

![사운드팩 화면](screen-sound.png)

### 새 스킨 알림

![새 스킨 알림 화면](screen-alerts.png)

> 사진 속 격납고, 사운드팩, 스킨은 각 제작자가 만든 것이고 이 프로그램에 들어 있지 않습니다.

## 할 수 있는 것

### 격납고 · 사운드팩 · 격추음

- 받아 둔 격납고를 넣어 두고 골라서 바꾸기
- 사운드팩 여러 개를 켜고 끄기, 게임 기본 소리로 되돌리기
- 격추음을 들어 있는 12가지나 내 wav 파일로 바꾸기, 미리 듣기
- "Chaff, Flare" 음성 경고 끄기

### 스킨

- 스킨 zip을 끌어다 놓으면 기체별 폴더로 나눠 `UserSkins`에 넣기
- 공중·지상, 나라, 기체별로 나눠 보기, 검색, 삭제 (휴지통으로 갑니다)
- zip 안의 파일 이름이 한국어, 중국어, 일본어, 러시아어여도 넣기

### 새 스킨 알림과 받기

- 고른 기체의 새 스킨을 30분마다 확인해서 알림. 전투 중에는 모아 두었다가 끝난 뒤에 알립니다
- War Thunder Live의 기체 필터와 같은 기준으로 그 기체의 스킨만 보기, 최신순·다운로드순
- 큰 사진으로 보기, 전체화면
- **[받아서 넣기]**: 게임을 하는 동안에도 받아서 바로 넣기. 넣은 스킨은 [삭제]로 지우기
- **닮은 기체**: 생김새가 같거나 비슷한 다른 기체의 스킨도 찾아서 내 기체에 맞춰 넣기. 닮은 기체는 직접 더하거나 뺄 수 있습니다
- 등록한 기체끼리 닮았으면(예: 미국·독일 F/A-18C) 스킨을 한 번만 받아도 양쪽에서 다 나오게 맞추기

모양이 조금 다른 기체에 맞춘 스킨은 무늬가 어긋나는 곳이 있을 수 있습니다.
다른 사람이 만든 격납고, 사운드팩, 스킨은 들어 있지 않습니다. 직접 받아서 넣어 주세요.

## 설치와 실행

1. **Releases**에서 `WT_Mod_Manager.zip`을 내려받아 아무 폴더에 풉니다.
2. `워썬더모드매니저.exe`를 실행합니다.
3. 게임을 못 찾으면 워썬더 설치 폴더(`config.blk`가 있는 곳)를 물어봅니다.
4. 격납고와 소리는 게임을 끈 다음 [적용]을 누르세요. 스킨은 게임을 켜 둔 채로 넣어도 됩니다.
5. 넣은 스킨은 게임 도색 화면에서 '사용자 도색' 옆 새로고침(↻)을 누르면 나옵니다.

**언어 바꾸기:** 오른쪽 위 톱니바퀴 → 한국어 / English → [저장]. 프로그램이 스스로 다시 켜지면서 바뀝니다.

창을 닫아도 작업 표시줄 오른쪽 아이콘으로 남아 새 스킨을 확인합니다. 완전히 끄려면 아이콘을 오른쪽 클릭 → 종료.
rar와 7z 파일은 먼저 압축을 푼 다음 폴더로 넣어 주세요. 자세한 사용법은 `사용법.txt`에 있습니다.

### 새 버전으로 바꾸기

프로그램을 완전히 끄고, 새 zip의 파일을 쓰던 폴더에 덮어쓰면 됩니다. 등록한 기체와 넣어 둔 격납고, 사운드팩은 그대로 남습니다.

## 게임 폴더에서 바꾸는 것

- 격납고·소리: `config.blk`, `sound\mod` 폴더, 격납고 파일. 게임이 사운드 모드를 막아 둔 표시(`cache\prohibitedMods`)가 있으면 풀어 줍니다.
- 스킨: `UserSkins` 폴더
- 격납고와 소리는 바꾸기 전 설정과 덮어쓴 파일을 최근 20번까지 보관합니다.

인터넷은 War Thunder Live의 스킨 목록과 사진을 볼 때, 그리고 [받아서 넣기]를 누를 때만 씁니다.
윈도우를 켤 때 같이 켜지는 기능은 꺼져 있고, 원할 때만 켤 수 있습니다.

## 백신과 Windows 경고

서명되지 않은 개인 제작 프로그램이라 일부 백신이 경고하거나, Windows가 처음 실행할 때 "PC 보호" 창을 띄울 수 있습니다.
소스가 모두 공개되어 있으니, 걱정되면 실행하지 말고 아래 방법으로 직접 빌드해서 쓰세요.

v1.5.6의 `WT_Mod_Manager.zip`을 VirusTotal에서 검사한 결과, 백신 66개 중 10개가 위험으로 표시했습니다. ([검사 결과](https://www.virustotal.com/gui/file/3770218751875da67c5817f4091c287a52598ecc4d799a7ed342cbe807fa4b88))

- 10개 중 8개는 `MSILHeracles`라는 같은 계열 이름이고, 그중 7개는 번호(282924)까지 같습니다. .NET 프로그램에 붙는 포괄적인 이름입니다.
- 오진으로 보고 있지만, 판단은 소스와 검사 결과를 보고 직접 하세요.
- 검사한 파일의 SHA-256: `3770218751875da67c5817f4091c287a52598ecc4d799a7ed342cbe807fa4b88`

## 직접 빌드

Windows에 들어 있는 C# 컴파일러(.NET Framework 4)만 있으면 됩니다.
`build.bat`을 더블클릭하면 같은 폴더에 `워썬더모드매니저.exe`가 만들어집니다.
격추음 소리와 `vgmstream`은 Releases의 zip에 있는 `사운드` 폴더를 exe 옆에 복사해서 쓰세요.

## 파일

| 파일 | 내용 |
|---|---|
| `WTSelector.cs` | 화면, 격납고, 사운드팩, 격추음, 스킨 넣기 |
| `SkinAlert.cs` | 새 스킨 알림 |
| `Lang.cs` | 언어 |
| `AssemblyInfo.cs`, `app.manifest`, `app.ico` | 실행 파일 정보, 설정, 아이콘 |
| `build.bat` | 빌드 |
| `기체목록.txt` | 기체 이름표 |
| `닮은기체.txt` | 닮은 기체 표 |
| `사용법.txt`, `Help (English).txt` | 사용법 (한국어, 영어) |

## v1.0 이후 바뀐 것 (v1.5.6)

- 스킨 화면을 공중·지상, 나라, 기체별로 나눠 보고 지울 수 있음
- War Thunder Live의 기체 필터와 같은 기준으로 스킨을 찾음
- 닮은 기체의 스킨을 내 기체에 맞춰 넣음. 닮은 기체는 직접 고를 수 있음
- 다 받으면 묻지 않고 바로 넣음. 새 스킨 알림 화면에서 바로 삭제
- 등록한 닮은 기체에서도 같은 스킨이 나오게 자동으로 맞춤
- 중국어, 일본어, 러시아어 등 다른 언어의 파일 이름이 든 zip을 못 넣던 문제 고침

## 함께 쓴 것

- [vgmstream](https://github.com/vgmstream/vgmstream): 원래 격추음 미리 듣기 (zip에 들어 있고, 라이선스는 그 폴더의 `COPYING`)

Gaijin Entertainment와 관계없는 개인 제작 프로그램입니다.

---

# English

[한국어](#워썬더-모드-매니저-war-thunder-mod-manager) | **English**

War Thunder Mod Manager is a Windows program that changes War Thunder hangars, sound packs, kill sounds and skins in one place.
It tells you when a new skin for your vehicles appears on [War Thunder Live](https://live.warthunder.com), and downloads and adds it with one button. The interface is available in Korean and English.

### Hangars

![Hangar page](screen-hangar.png)

### Sound packs

![Sound packs page](screen-sound.png)

### Skin alerts

![Skin alerts page](screen-alerts.png)

> The hangars, sound packs and skins in the pictures belong to their authors and are not included. The pictures show the Korean interface.

## Features

### Hangars · sound packs · kill sounds

- Keep the hangars you have downloaded and switch between them
- Turn several sound packs on and off, or go back to the game's own sounds
- Change the kill sound to one of the 12 included or to your own wav file, with a preview
- Turn off the "Chaff, Flare" voice callout

### Skins

- Drop a skin zip and it is sorted into one folder per vehicle in `UserSkins`
- Browse by air/ground, nation and vehicle, search, and delete (to the Recycle Bin)
- Works with zips whose file names are in Korean, Chinese, Japanese or Russian

### Skin alerts and downloads

- Checks for new skins for your vehicles every 30 minutes. Alerts are held during a battle and shown afterwards
- Shows only the skins for that vehicle, using the same vehicle filter as War Thunder Live, sorted by newest or most downloaded
- Large pictures and full screen
- **[Install]**: downloads a skin and adds it right away, even while you play. [Delete] removes it again
- **Look-alikes**: also finds skins made for vehicles with the same or a similar shape and adapts them to yours. You can add or remove look-alikes yourself
- If vehicles on your list look alike (e.g. the US and German F/A-18C), one download shows up on all of them

On vehicles that differ a little in shape, the pattern may be off in places.
Hangars, sound packs and skins made by other people are not included. Please download them yourself.

## Install and run

1. Download `WT_Mod_Manager.zip` from **Releases** and unzip it into any folder.
2. Run `워썬더모드매니저.exe`.
3. If the game is not found, you are asked for the War Thunder folder (the one with `config.blk`).
4. For hangars and sounds, close the game and then press [Apply]. Skins can be added while the game is open.
5. To see the skins you added, press refresh (↻) next to the user skins in the game's customization screen.

**Changing the language:** gear button at the top right → 한국어 / English → [Save]. The program restarts by itself in that language.

Closing the window leaves an icon at the right of the taskbar that keeps checking for new skins. To close the program completely, right-click the icon → Exit.
Extract rar and 7z files first, then add the folder. See `Help (English).txt` for details.

### Updating

Close the program completely and copy the files from the new zip over the old ones. The vehicles on your list and the hangars and sound packs you added are kept.

## What it changes in the game folder

- Hangars and sounds: `config.blk`, the `sound\mod` folder and hangar files. If the game has blocked sound mods (`cache\prohibitedMods`), the block is removed.
- Skins: the `UserSkins` folder
- For hangars and sounds, the previous settings and overwritten files are kept for the last 20 changes.

It uses the internet only to show the skin list and pictures from War Thunder Live, and when you press [Install].
Starting with Windows is off by default. You can turn it on if you want it.

## Antivirus and Windows warnings

This is an unsigned, fan-made program, so some antivirus programs may warn about it, and Windows may show a "Windows protected your PC" message the first time.
All of the source code is here, so if you are worried, do not run it: build it yourself as described below.

VirusTotal result for `WT_Mod_Manager.zip` v1.5.6: 10 of 66 antivirus engines flagged it. ([result](https://www.virustotal.com/gui/file/3770218751875da67c5817f4091c287a52598ecc4d799a7ed342cbe807fa4b88))

- Eight of the ten use the same family name, `MSILHeracles`, and seven of those even have the same number (282924). It is a generic name given to .NET programs.
- We believe these are false positives, but please look at the source and the result and decide for yourself.
- SHA-256 of the scanned file: `3770218751875da67c5817f4091c287a52598ecc4d799a7ed342cbe807fa4b88`

## Build it yourself

You only need the C# compiler that comes with Windows (.NET Framework 4).
Double-click `build.bat` and `워썬더모드매니저.exe` is created in the same folder.
For the kill sounds and `vgmstream`, copy the `사운드` folder from the zip in Releases next to the exe.

## Files

| File | Contents |
|---|---|
| `WTSelector.cs` | Interface, hangars, sound packs, kill sounds, adding skins |
| `SkinAlert.cs` | Skin alerts |
| `Lang.cs` | Languages |
| `AssemblyInfo.cs`, `app.manifest`, `app.ico` | Program information, settings and icon |
| `build.bat` | Build script |
| `기체목록.txt` | List of vehicle names |
| `닮은기체.txt` | Table of look-alike vehicles |
| `사용법.txt`, `Help (English).txt` | Manual (Korean, English) |

## Changes since v1.0 (v1.5.6)

- The Skins page can be browsed by air/ground, nation and vehicle, and skins can be deleted there
- Skins are found with the same vehicle filter as War Thunder Live
- Skins for look-alike vehicles are adapted to yours. You can choose the look-alikes yourself
- Downloads are added right away without asking, and can be deleted on the Skin Alerts page
- A skin is set up to show on every look-alike vehicle on your list
- Fixed zips that could not be added because of file names in other languages, such as Chinese, Japanese or Russian

## Credits

- [vgmstream](https://github.com/vgmstream/vgmstream): previews the original kill sound (included in the zip, license in `COPYING` in its folder)

Fan-made, not affiliated with Gaijin Entertainment.
