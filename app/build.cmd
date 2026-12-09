@echo off
rem Сборка компилятором C# 7.3 (Roslyn, скачивается один раз скриптом roslyn.ps1) для .NET Framework 4.x
rem out\Zapret.exe — приложение, out\ZapretSelfTest.exe — та же программа без запроса прав (самопроверка: -selftest папка)
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
if not exist out mkdir out
set CSC=
for /f "usebackq delims=" %%c in (`powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0roslyn.ps1"`) do set "CSC=%%c"
if not defined CSC ( echo ERROR: C# 7.3 compiler not available ^(roslyn.ps1^) & exit /b 1 )
set REFS=/lib:"%FW%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll ^
 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.ServiceProcess.dll ^
 /r:System.Core.dll /r:System.Xml.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll
set RES=/resource:ui\Main.xaml,Main.xaml /resource:ui\Tray.xaml,Tray.xaml /resource:ui\ZPixel.ttf,ZPixel.ttf /resource:lang\en.json,en.json
rem окна-панели из ui\parts — отдельными ресурсами part.ИМЯ.xaml
for %%f in (ui\parts\*.xaml) do call set "RES=%%RES%% /resource:ui\parts\%%~nxf,part.%%~nxf"
"%CSC%" /nologo /langversion:7.3 /target:winexe /optimize+ /utf8output /codepage:65001 ^
  /out:out\Zapret.exe /win32icon:zapret.ico /win32manifest:app.manifest %REFS% %RES% ^
  src\*.cs
if errorlevel 1 exit /b 1
"%CSC%" /nologo /langversion:7.3 /target:winexe /optimize+ /utf8output /codepage:65001 ^
  /out:out\ZapretSelfTest.exe /win32icon:zapret.ico %REFS% %RES% ^
  src\*.cs > nul
if errorlevel 1 exit /b 1
echo OK: out\Zapret.exe, out\ZapretSelfTest.exe
