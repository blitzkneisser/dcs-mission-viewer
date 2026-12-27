@echo off
rem Draws ..\..\app.ico (and icon.png next to this file) with MakeIcon.cs.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /out:MakeIcon.exe /r:System.Drawing.dll MakeIcon.cs || exit /b 1
"%~dp0MakeIcon.exe" ..\..\app.ico icon.png
del MakeIcon.exe
