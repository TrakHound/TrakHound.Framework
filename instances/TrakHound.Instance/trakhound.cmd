@echo off
rem TrakHound Instance commands (ex. "trakhound config list"). Put this folder on PATH to run them from any folder. The Instance reads
rem the paths of the Windows Service or IIS site installed from this folder, so the commands work on the files the Instance uses
"%~dp0TrakHound.Instance.exe" %*
