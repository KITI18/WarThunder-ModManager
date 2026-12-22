# 워썬더 모드 매니저 (War Thunder Mod Manager)

War Thunder의 격납고, 사운드팩, 격추음, 스킨을 한 화면에서 바꾸는 Windows 프로그램입니다.
[War Thunder Live](https://live.warthunder.com)에 새 스킨이 올라오면 알려 주기도 합니다.
화면 언어는 한국어와 영어입니다. (English below)

### 격납고 / Hangar

![격납고 화면](screen-hangar.png)

### 사운드팩 / Sound packs

![사운드팩 화면](screen-sound.png)

### 새 스킨 알림 / Skin alerts

![새 스킨 알림 화면](screen-alerts.png)

> 사진 속 격납고, 사운드팩, 스킨은 각 제작자가 만든 것이고 이 프로그램에 들어 있지 않습니다.
> The hangars, sound packs and skins in the pictures belong to their authors and are not included.

## 할 수 있는 것

- **격납고**: 받아 둔 격납고를 넣어 두고 골라서 바꾸기
- **사운드팩**: 여러 팩을 켜고 끄기, 게임 기본 소리로 되돌리기
- **격추음**: 들어 있는 12가지나 내 wav 파일로 바꾸기, 미리 듣기, "Chaff, Flare" 음성 경고 끄기
- **스킨**: 스킨 zip을 끌어다 놓으면 기체별 폴더로 나눠 `UserSkins`에 넣기
- **새 스킨 알림**: 고른 기체의 새 스킨을 30분마다 확인. 나라별·기체별로 보기, 큰 사진으로 보기

다른 사람이 만든 격납고, 사운드팩, 스킨은 들어 있지 않습니다. 직접 받아서 넣어 주세요.

## 실행

1. 오른쪽 **Releases**에서 `WT_Mod_Manager.zip`을 내려받아 아무 폴더에 풉니다.
2. `워썬더모드매니저.exe`를 실행합니다.
3. 게임을 못 찾으면 워썬더 설치 폴더(`config.blk`가 있는 곳)를 물어봅니다.
4. 격납고와 소리는 게임을 끈 다음 [적용]을 누르세요.

자세한 사용법은 `사용법.txt`에 있습니다.

## 게임 폴더에서 바꾸는 것

- 격납고·소리: `config.blk`, `sound\mod` 폴더, 격납고 파일. 게임이 사운드 모드를 막아 둔 표시(`cache\prohibitedMods`)가 있으면 풀어 줍니다.
- 스킨: `UserSkins` 폴더
- 격납고와 소리는 바꾸기 전 설정과 덮어쓴 파일을 최근 20번까지 보관합니다.

인터넷은 `live.warthunder.com`의 스킨 목록과 사진을 볼 때, 그리고 [받아서 넣기]를 누를 때 씁니다.

## 백신 검사

`WT_Mod_Manager.zip`을 VirusTotal에서 검사했을 때 67개 중 1개(VirIT)가 표시했습니다. 오탐으로 보고 있습니다.
[검사 결과 보기](https://www.virustotal.com/gui/file/ad2277fe204e4554b33c5316274378c4e37d5a311bddee9e1631864d63b9fae2)

서명되지 않은 프로그램이라 Windows가 처음 실행할 때 "PC 보호" 창을 띄울 수 있습니다. 실행하려면 "추가 정보 → 실행"을 누르세요.

## 직접 빌드

`build.bat`을 더블클릭하면 같은 폴더에 `워썬더모드매니저.exe`가 만들어집니다.
Windows에 들어 있는 .NET Framework 4 컴파일러를 쓰므로 따로 설치할 것은 없습니다.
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
| `사용법.txt`, `Help (English).txt` | 사용법 |

---

## English

A Windows program that changes War Thunder hangars, sound packs, kill sounds and skins in one place.
It can also tell you when a new skin for your vehicles appears on War Thunder Live.

1. Download `WT_Mod_Manager.zip` from **Releases** and extract it.
2. Run `워썬더모드매니저.exe`.
3. If the game is not found, choose the War Thunder folder (the one with `config.blk`).
4. To change the language: gear button at the top right → English → Save.
5. Close the game before you press [Apply] for hangars and sounds.

Hangars, sound packs and skins made by other people are not included.
The program is not signed, so Windows may show a "Windows protected your PC" window the first time.
See `Help (English).txt` for details.

## 함께 쓴 것 / Credits

- [vgmstream](https://github.com/vgmstream/vgmstream): 원래 격추음 미리 듣기 (zip에 들어 있고, 라이선스는 그 폴더의 `COPYING`)

Gaijin Entertainment와 관계없는 개인 제작 프로그램입니다. / Fan-made, not affiliated with Gaijin Entertainment.
