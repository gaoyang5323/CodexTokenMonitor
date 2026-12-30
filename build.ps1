$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /codepage:65001 /target:winexe /win32icon:icons/Pulse.ico /optimize+ /platform:x64 /lib:"$fx\WPF" /r:Accessibility.dll,UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Web.Extensions.dll,System.Windows.Forms.dll,System.Drawing.dll,Microsoft.CSharp.dll /resource:Pill.xaml,Pill.xaml /out:CodexTokenMonitor.exe Monitor.cs OfficialSources.cs XMonitor.cs ResetNotice.cs Toolbar.cs Integration.cs Glass.cs Rest.cs Colors.cs Usage.cs Tests.cs
if ($LASTEXITCODE) { throw 'Compile failed' }
