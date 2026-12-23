$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'CodexTokenMonitor'
$target=Join-Path $folder 'CodexTokenMonitor.exe'
$menu=Join-Path ([Environment]::GetFolderPath('Programs')) 'Codex.lnk'
$desktop=Join-Path ([Environment]::GetFolderPath('Desktop')) 'Codex.lnk'
$backup=Join-Path $folder 'Codex.original.lnk'
$shell=New-Object -ComObject WScript.Shell
$original=$shell.CreateShortcut($menu)
if ($original.Arguments -notlike '*OpenAI.Codex_2p2nqsd0c76g0!App*' -and $original.TargetPath -ne $target) {throw 'Unexpected start menu shortcut'}
if ((Test-Path -LiteralPath $desktop) -and $shell.CreateShortcut($desktop).TargetPath -ne $target) {throw 'Unrelated desktop shortcut'}
New-Item -Path $folder -ItemType Directory -Force | Out-Null
if (!(Test-Path -LiteralPath $backup)) {
    if ($original.TargetPath -eq $target) {throw 'Missing backup'}
    Copy-Item -LiteralPath $menu -Destination $backup
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CodexTokenMonitor.exe') -Destination $target -Force
foreach ($path in @($desktop,$menu)) {
    $link=$shell.CreateShortcut($path)
    $link.TargetPath=$target
    $link.Arguments=''
    $link.WorkingDirectory=$folder
    $link.IconLocation=$original.IconLocation
    $link.Description='Codex + Token Monitor'
    $link.Save()
    if ($shell.CreateShortcut($path).TargetPath -ne $target) {throw "Shortcut failed $path"}
    Write-Output $path
}
$p=Start-Process -FilePath $target -ArgumentList '--attach' -WindowStyle Hidden -PassThru
Start-Sleep -Seconds 3
$p.Refresh()
$p | Format-List Id,HasExited,Path,MainWindowHandle
Get-FileHash -LiteralPath $target,$backup | Format-List Path,Hash
