@echo off
rem Fetches the Whisper model into the folder the publish ships it from:
rem
rem   HeatCaller\HeatCaller\Assets\Whisper\whisper.bin   (about 148 MB)
rem
rem   fetch-whisper.cmd         fetch it if it isn't already there
rem   fetch-whisper.cmd force   fetch it again over the one that is
rem
rem Run this ONCE on the machine that cuts releases, before publish.cmd -
rem exactly like fetch-kokoro.cmd and fetch-llm.cmd. The file is not in git
rem (see .gitignore): 148 MB of someone else's published weights belongs in
rem a download, not in every clone.
rem
rem WHAT IT IS FOR (3 Dec 2026, Asher said yes to the Whisper download;
rem co-announcer plan phase 2c)
rem
rem Whisper hears what the human announcer says, on this PC, with tonight's
rem names in its prompt, so "Siobhan" is written as she is on file. Nothing
rem is sent anywhere. Without this file HeatCaller hears with Windows' own
rem recognition, as it did before - the publish warns, it doesn't fail.
rem
rem WHICH MODEL
rem
rem whisper.cpp's ggml build of OpenAI's Whisper base.en: English only, MIT
rem (the licence texts ship in Assets\Licences), small enough to keep up on
rem a club PC. The app never downloads it: it ships beside the exe.
rem
rem The size and SHA-256 below are the file checked on 3 Dec 2026. A file
rem that doesn't match is not kept.
setlocal
cd /d "%~dp0"

set "URL=https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.en.bin"
set "DIR=HeatCaller\HeatCaller\Assets\Whisper"
set "MODEL=%DIR%\whisper.bin"
set "SIZE=147964211"
set "SHA=a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002"

if /i "%~1"=="force" goto :fetch

if not exist "%MODEL%" goto :fetch

for %%F in ("%MODEL%") do set "HAVE=%%~zF"
if not "%HAVE%"=="%SIZE%" (
  echo The model that is there is %HAVE% bytes, not %SIZE%. Fetching it again.
  goto :fetch
)

echo.
echo Already there: %MODEL%
echo   %HAVE% bytes. Nothing to do - fetch-whisper.cmd force to get it again.
exit /b 0

:fetch
echo.
echo === Fetching the Whisper model (about 148 MB) ===
echo   from: %URL%
echo   to:   %MODEL%
echo.

if not exist "%DIR%\" mkdir "%DIR%"
if not exist "%DIR%\" goto :nodir

rem To a .part file and renamed only when it is whole and checked, so a
rem download cut off part way never leaves a file that looks like the model.
curl.exe -L -f --progress-bar -o "%MODEL%.part" "%URL%"
if errorlevel 1 goto :failed

for %%F in ("%MODEL%.part") do set "GOT=%%~zF"
if not "%GOT%"=="%SIZE%" goto :wrongsize

rem certutil ships with Windows. Its second line is the hash.
set "GOTSHA="
for /f "skip=1 delims=" %%H in ('certutil -hashfile "%MODEL%.part" SHA256') do if not defined GOTSHA set "GOTSHA=%%H"
set "GOTSHA=%GOTSHA: =%"
if /i not "%GOTSHA%"=="%SHA%" goto :wronghash

move /y "%MODEL%.part" "%MODEL%" >nul
if errorlevel 1 goto :cannotmove

echo.
echo FETCHED - %MODEL%
echo   %GOT% bytes, SHA-256 checked. publish.cmd will now ship it beside HeatCaller.exe.
exit /b 0

:wrongsize
echo.
echo *** FAILED - the download is %GOT% bytes, not %SIZE%. Nothing was kept.
echo *** Try again; if it keeps happening the file online has changed.
del /q "%MODEL%.part" 2>nul
exit /b 1

:wronghash
echo.
echo *** FAILED - the download's SHA-256 is %GOTSHA%, not the one checked
echo *** on 3 Dec 2026. Nothing was kept.
del /q "%MODEL%.part" 2>nul
exit /b 1

:failed
echo.
echo *** FAILED - could not fetch the model. Check the internet connection
echo *** and that the URL above still exists, then try again. Nothing was
echo *** kept.
del /q "%MODEL%.part" 2>nul
exit /b 1

:cannotmove
echo.
echo *** FAILED - the download finished but could not be moved into place.
echo *** Close anything holding %MODEL% (a running HeatCaller) and run this
echo *** again. The download is at %MODEL%.part
exit /b 1

:nodir
echo.
echo *** FAILED - could not make the folder %DIR%
exit /b 1
