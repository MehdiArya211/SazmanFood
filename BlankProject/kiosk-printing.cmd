@echo off
setlocal

rem Set the thermal printer as the Windows default printer for this Windows user.
rem Optional argument: the kiosk login URL for this device.
set "KIOSK_URL=%~1"
if not defined KIOSK_URL set "KIOSK_URL=https://192.168.20.77:44340/Authentication/IndexZP"
set "KIOSK_PROFILE=%LocalAppData%\SazmanFood\KioskChrome"

set "CHROME_EXE=%ProgramFiles%\Google\Chrome\Application\chrome.exe"
if not exist "%CHROME_EXE%" set "CHROME_EXE=%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe"
if not exist "%CHROME_EXE%" set "CHROME_EXE=%LocalAppData%\Google\Chrome\Application\chrome.exe"
if not exist "%CHROME_EXE%" (
    echo Chrome was not found. Install Google Chrome on this kiosk.
    pause
    exit /b 1
)

rem Dedicated profile keeps kiosk-printing active even when ordinary Chrome is open.
rem Pair this profile with the kiosk once from Kiosk Management.
start "" "%CHROME_EXE%" --user-data-dir="%KIOSK_PROFILE%" --no-first-run --kiosk --kiosk-printing "%KIOSK_URL%"
endlocal
