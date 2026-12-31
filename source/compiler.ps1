# Recompile optimiseur.tiktok.exe avec le compilateur fourni avec Windows.
param([string]$out = (Join-Path (Split-Path $PSScriptRoot) 'optimiseur.tiktok.exe'))
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'; $md = 'C:\Windows\System32\WinMetadata'
$refs = @("$fw\WPF\PresentationFramework.dll","$fw\WPF\PresentationCore.dll","$fw\WPF\WindowsBase.dll","$fw\System.Xaml.dll","$fw\System.Runtime.dll","$fw\System.Runtime.InteropServices.WindowsRuntime.dll","$fw\System.Threading.Tasks.dll","$md\Windows.Foundation.winmd","$md\Windows.Storage.winmd","$md\Windows.Media.winmd") | ForEach-Object { "/r:$_" }
& "$fw\csc.exe" /nologo /codepage:65001 /optimize /platform:x64 /target:winexe "/win32icon:$PSScriptRoot\icone.ico" "/out:$out" $refs "$PSScriptRoot\Mp4.cs" "$PSScriptRoot\Moteur.cs" "$PSScriptRoot\Fenetre.cs"
if ($LASTEXITCODE) { throw "compilation impossible" }
