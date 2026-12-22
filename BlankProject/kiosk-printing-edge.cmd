@echo off
setlocal

rem Set the thermal printer as the Windows default printer for this Windows user.
rem Optional argument: the kiosk login URL for this device.
set "KIOSK_URL=%~1"
if not defined KIOSK_URL set "KIOSK_URL=https://192.168.20.77:44340/Authentication/IndexZP"
set "KIOSK_PROFILE=%LocalAppData%\SazmanFood\KioskEdge"

set "EDGE_EXE=%ProgramFiles%\Microsoft\Edge\Application\msedge.exe"
if not exist "%EDGE_EXE%" set "EDGE_EXE=%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe"
if not exist "%EDGE_EXE%" set "EDGE_EXE=%LocalAppData%\Microsoft\Edge\Application\msedge.exe"
if not exist "%EDGE_EXE%" (
    echo Microsoft Edge was not found on this kiosk.
    pause
    exit /b 1
)

rem A dedicated profile keeps kiosk-printing active even when ordinary Edge is open.
rem Pair this browser profile with the kiosk once from Kiosk Management.
start "" "%EDGE_EXE%" --user-data-dir="%KIOSK_PROFILE%" --no-first-run --kiosk "%KIOSK_URL%" --edge-kiosk-type=fullscreen --kiosk-printing
endlocal
