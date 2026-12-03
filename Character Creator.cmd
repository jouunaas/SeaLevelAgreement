@echo off
rem The Character Creator (Docs/CREATOR_PORT.md): the founder's body, its bones, weights and poses; Post to game builds the game.
cd /d "%~dp0"
if not exist "Build\SeaLevelAgreement\SeaLevelAgreement.exe" (
 echo Build the game first: powershell -ExecutionPolicy Bypass -File Tools\creator.ps1 -Build   ^(the Unity Editor closed^)
 pause
 exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "Tools\creator.ps1" %*
