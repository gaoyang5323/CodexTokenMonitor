$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /lib:"$fx\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Web.Extensions.dll /resource:Pill.xaml,Pill.xaml /out:CodexTokenMonitor.exe Monitor.cs Usage.cs Tests.cs
if ($LASTEXITCODE) { throw 'Compile failed' }
