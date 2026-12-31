# Fabrique optimiseur.tiktok-installation.exe : un seul fichier qui contient l'application et FFmpeg.
param([string]$ffmpeg = (Join-Path (Split-Path $PSScriptRoot) 'outils\ffmpeg.exe'), [string]$licence = '', [string]$out = (Join-Path (Split-Path $PSScriptRoot) 'optimiseur.tiktok-installation.exe'))
$ErrorActionPreference = 'Stop'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('optimiseur-fabrication-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $tmp | Out-Null
$commun = @('/nologo','/codepage:65001','/optimize','/platform:x64','/target:winexe',"/win32icon:$PSScriptRoot\icone.ico","/r:$fw\WPF\PresentationFramework.dll","/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\WindowsBase.dll","/r:$fw\System.Xaml.dll")
function Compresser($src, $nom) {
  $gz = Join-Path $tmp ($nom.Replace('/', '_') + '.gz')
  $i = [IO.File]::OpenRead($src); $o = [IO.File]::Create($gz); $z = New-Object IO.Compression.GZipStream($o, [IO.Compression.CompressionLevel]::Optimal)
  $i.CopyTo($z); $z.Close(); $o.Close(); $i.Close()
  "/resource:$gz,app/$nom.gz"
}
try {
  & "$PSScriptRoot\compiler.ps1" -out "$tmp\app.exe"; if ($LASTEXITCODE) { throw "application : compilation impossible" }
  & "$fw\csc.exe" $commun "/out:$tmp\desinstaller.exe" "$PSScriptRoot\Installation.cs"; if ($LASTEXITCODE) { throw "desinstalleur : compilation impossible" }
  $res = @((Compresser "$tmp\app.exe" 'optimiseur.tiktok.exe'), (Compresser "$tmp\desinstaller.exe" 'desinstaller.exe'), (Compresser $ffmpeg 'outils/ffmpeg.exe'))
  if ($licence) { $res += Compresser $licence 'outils/LICENCE-FFMPEG.txt' }
  & "$fw\csc.exe" $commun $res "/out:$out" "$PSScriptRoot\Installation.cs"; if ($LASTEXITCODE) { throw "installateur : compilation impossible" }
} finally { Remove-Item -Recurse -Force $tmp }
