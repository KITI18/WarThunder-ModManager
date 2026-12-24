@echo off
chcp 949 >nul
cd /d "%~dp0"
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /codepage:65001 /optimize+ /win32icon:app.ico /win32manifest:app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.VisualBasic.dll /r:System.Web.Extensions.dll /out:워썬더모드매니저.exe WTSelector.cs SkinAlert.cs Lang.cs AssemblyInfo.cs
if not exist "스킨알림" mkdir "스킨알림"
if not exist "스킨알림\기체목록.txt" copy "기체목록.txt" "스킨알림\" >nul
copy /y "닮은기체.txt" "스킨알림\" >nul
pause