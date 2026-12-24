$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'CodexTokenMonitor'
$target=Join-Path $folder 'CodexTokenMonitor.exe'
$shell=New-Object -ComObject WScript.Shell
$startup=Join-Path ([Environment]::GetFolderPath('Startup')) 'CodexTokenMonitor.lnk'
if ((Test-Path -LiteralPath $startup) -and $shell.CreateShortcut($startup).TargetPath -eq $target) {
    Remove-Item -LiteralPath $startup
}
$asked=Join-Path $folder 'startup-asked.txt'
if(Test-Path -LiteralPath $asked){ Remove-Item -LiteralPath $asked }
foreach ($location in 'Desktop','Programs') {
    $root=[Environment]::GetFolderPath($location)
    $link=Join-Path $root 'Codex + Token Monitor.lnk'
    if ((Test-Path -LiteralPath $link) -and $shell.CreateShortcut($link).TargetPath -eq $target) {
        Remove-Item -LiteralPath $link
    }
    $legacy=Join-Path $root 'Codex.lnk'
    $backup=Join-Path $folder 'Codex.original.lnk'
    if ((Test-Path -LiteralPath $legacy) -and $shell.CreateShortcut($legacy).TargetPath -eq $target) {
        if (!(Test-Path -LiteralPath $backup)) {throw 'Missing original shortcut backup'}
        Copy-Item -LiteralPath $backup -Destination $legacy -Force
    }
}
Get-Process CodexTokenMonitor -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $target} | ForEach-Object {
    Stop-Process -InputObject $_
    if (!$_.WaitForExit(5000)) {throw 'Monitor still running'}
}
if(Test-Path -LiteralPath $target){ Remove-Item -LiteralPath $target }
