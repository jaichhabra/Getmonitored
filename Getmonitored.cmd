@rem conhost: Windows Terminal ignores "-WindowStyle Hidden" and would leave a window behind.
@start "" conhost.exe powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -WindowStyle Hidden -File "%~dp0Getmonitored.ps1" %*
