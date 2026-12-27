@echo off
rem Tests without a window, in tests\work. With a folder as argument every .miz in it is read as well (never written):
rem   tests\test.cmd "%USERPROFILE%\Saved Games\DCS\Missions"
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
cd /d "%~dp0.."
if not exist tests\work mkdir tests\work
"%CSC%" /nologo /codepage:65001 /target:exe /main:CoreTest /out:tests\work\CoreTest.exe @sources.rsp tests\CoreTest.cs || exit /b 1
"%~dp0work\CoreTest.exe" tests\work %1
exit /b %errorlevel%
