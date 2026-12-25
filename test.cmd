@echo off
setlocal
cd /d "%~dp0"
if not exist bin mkdir bin
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /langversion:5 /codepage:65001 /warnaserror+ /main:RealmLink.StorageTests /out:bin\RealmLink.Tests.exe Records.cs Support.cs Library.cs Repair.cs tests\RecordTests.cs tests\StorageTests.cs
if errorlevel 1 exit /b 1
bin\RealmLink.Tests.exe
exit /b %errorlevel%
