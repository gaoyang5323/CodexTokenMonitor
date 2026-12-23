$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'CodexTokenMonitor'
$target=Join-Path $folder 'CodexTokenMonitor.exe'
$source=Join-Path $PSScriptRoot 'CodexTokenMonitor.exe'
if (!(Test-Path -LiteralPath $source)) { throw 'Build the EXE or download the release first.' }
$shell=New-Object -ComObject WScript.Shell
$links=@('Desktop','Programs') | ForEach-Object {
    $path=Join-Path ([Environment]::GetFolderPath($_)) 'Codex + Token Monitor.lnk'
    $link=$shell.CreateShortcut($path)
    if ((Test-Path -LiteralPath $path) -and $link.TargetPath -ne $target) {throw "Shortcut already in use: $path"}
    $link
}
New-Item -Path $folder -ItemType Directory -Force | Out-Null
if ($source -ne $target) {
    if (Get-Process CodexTokenMonitor -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $target}) {
        throw 'Close the previous monitor before installing an update.'
    }
    Copy-Item -LiteralPath $source -Destination $target -Force
}
foreach ($link in $links) {
    $link.TargetPath=$target
    $link.Arguments=''
    $link.WorkingDirectory=$folder
    $icon=Join-Path $env:LOCALAPPDATA 'OpenAI\Codex\windows-shortcut-icon.ico'
    if(Test-Path -LiteralPath $icon){ $link.IconLocation="$icon,0" }
    $link.Description='Codex + Token Monitor'
    $link.Save()
}
Write-Output 'Ready. Open Codex + Token Monitor on your desktop.'
