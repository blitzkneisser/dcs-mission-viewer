@echo off
rem UI test (opens the window for some seconds, needs a desktop). Screenshots and settings go to tests\work_ui.
rem   tests\ui.cmd "mission.miz" ["unit or group"] ["folder with missions"]     without arguments: a small sample mission
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
cd /d "%~dp0.."
if not exist tests\work_ui mkdir tests\work_ui
"%CSC%" /nologo /codepage:65001 /target:exe /main:UiTest /out:tests\work_ui\UiTest.exe @sources.rsp src\Dialogs.cs src\MainForm.cs tests\UiTest.cs || exit /b 1
if not "%~1"=="" goto run
call tests\test.cmd >nul || exit /b 1
"%~dp0work_ui\UiTest.exe" tests\work\sample.miz
exit /b %errorlevel%
:run
"%~dp0work_ui\UiTest.exe" %*
exit /b %errorlevel%
