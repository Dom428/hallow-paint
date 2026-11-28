# Hallow Paint uninstaller (run from Windows Settings > Apps, or directly). Your settings and recent files are kept only if you say so.
# Hallow Paint never changed which app opens your pictures, so there is nothing to put back.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Paint'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Paint?`n`nKeep your settings (tool sizes, colours, recent files) in case you reinstall?", 'Uninstall Hallow Paint', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
$exe = Join-Path $dest 'HallowPaint.exe'
# unsaved pictures are kept in the data folder's recovery\ (so "Yes, keep settings" keeps them too)
if ((Get-Process HallowPaint -ErrorAction SilentlyContinue) -and (Test-Path $exe)) { & $exe --cmd quit | Out-Null; Start-Sleep -Seconds 3 }
Get-Process HallowPaint -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 600
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Paint.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowPaint' -Recurse -ErrorAction SilentlyContinue
if ($keep -eq 'No') { Remove-Item (Join-Path $env:APPDATA 'HallowPaint') -Recurse -Force -ErrorAction SilentlyContinue }
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Paint is uninstalled.', 'Hallow Paint') | Out-Null
