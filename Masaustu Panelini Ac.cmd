@echo off
cd /d "%~dp0"
set "EXE=src\Planlayici.App\bin\Debug\net10.0-windows\Planlayici.App.exe"
echo Hazirlaniyor...
rem Kod degistiyse derler. Uygulama zaten aciksa dosya kilitlidir, var olan surum acilir.
dotnet build src\Planlayici.App -v q --nologo >nul 2>&1
if not exist "%EXE%" dotnet build src\Planlayici.App
if not exist "%EXE%" pause & exit /b 1
start "" "%EXE%" --tepside
