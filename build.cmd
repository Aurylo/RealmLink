@echo off
setlocal
cd /d "%~dp0"
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" exit /b 2
if not exist bin mkdir bin
"%FX%\csc.exe" /nologo /target:winexe /platform:x64 /langversion:5 /codepage:65001 /optimize+ /warnaserror+ ^
 /out:bin\RealmLink.exe /win32icon:RealmLink.ico /win32manifest:app.manifest ^
 /resource:Window.xaml,Window.xaml /resource:RealmLink.ico,RealmLink.ico /resource:Portal.png,Portal.png ^
 /reference:"%FX%\WPF\PresentationFramework.dll" /reference:"%FX%\WPF\WindowsBase.dll" ^
 /reference:"%FX%\WPF\PresentationCore.dll" /reference:System.Xaml.dll /reference:System.Windows.Forms.dll ^
 RealmLink.cs Support.cs Library.cs Repair.cs Records.cs GameArt.cs
exit /b %errorlevel%
