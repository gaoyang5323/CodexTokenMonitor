$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'CodexTokenMonitor'
$target=Join-Path $folder 'CodexTokenMonitor.exe'
$menu=Join-Path ([Environment]::GetFolderPath('Programs')) 'Codex.lnk'
$desktop=Join-Path ([Environment]::GetFolderPath('Desktop')) 'Codex.lnk'
$backup=Join-Path $folder 'Codex.original.lnk'
$shell=New-Object -ComObject WScript.Shell
if (!(Test-Path -LiteralPath $backup)) { throw 'Missing backup' }
if ($shell.CreateShortcut($menu).TargetPath -eq $target) {Copy-Item -LiteralPath $backup -Destination $menu -Force}
if ((Test-Path -LiteralPath $desktop) -and $shell.CreateShortcut($desktop).TargetPath -eq $target) {
    Copy-Item -LiteralPath $backup -Destination $desktop -Force
}
Get-Process CodexTokenMonitor -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target } | Stop-Process
