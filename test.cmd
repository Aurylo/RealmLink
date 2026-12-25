@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist bin mkdir bin
"%FX%\csc.exe" /nologo /platform:x64 /langversion:5 /codepage:65001 /warnaserror+ ^
 /main:RealmLink.UiTests /out:bin\RealmLink.Tests.exe /win32manifest:app.manifest ^
 /resource:Window.xaml,Window.xaml /resource:RealmLink.ico,RealmLink.ico /resource:Portal.png,Portal.png ^
 /reference:"%FX%\WPF\PresentationFramework.dll" /reference:"%FX%\WPF\WindowsBase.dll" ^
 /reference:"%FX%\WPF\PresentationCore.dll" /reference:System.Xaml.dll /reference:System.Windows.Forms.dll ^
 RealmLink.cs Support.cs Library.cs Repair.cs Records.cs GameArt.cs ^
 tests\RecordTests.cs tests\StorageTests.cs tests\UiTests.cs
if errorlevel 1 (
    popd
    exit /b 1
)
popd
"%~dp0bin\RealmLink.Tests.exe" %*
exit /b %errorlevel%
