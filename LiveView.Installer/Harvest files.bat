@echo off
set heat="C:\Program Files (x86)\WiX Toolset v4.0\bin\heat.exe"

REM set lvFiles=..\LiveView\bin\Release\net9.0-windows
set lvFiles=..\LiveView\bin\Release\net11.0-windows

%heat% dir "%lvFiles%" -cg LiveViewFiles -dr INSTALLFOLDER -o LiveViewFiles.wxs -srd -gg -sreg -sfrag -var var.LvFilesSource

REM The recorder service exe is installed by RecorderService.wxs, together with the service.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Exclude service from harvest.ps1"

pause