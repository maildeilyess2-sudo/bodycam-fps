# Fabrique BodycamLauncher.exe (rien a installer : utilise le compilateur de Windows).
# Exemple : .\build.ps1 -Depot "monpseudo/bodycam-fps"
param([string]$Depot = "", [string]$VersionUrl = "")
$ErrorActionPreference = 'Stop'

if ($Depot) { $VersionUrl = "https://github.com/$Depot/releases/latest/download/version.json" }

$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$tmp = Join-Path $env:TEMP "launcher_build.cs"
$code = [IO.File]::ReadAllText("$PSScriptRoot\Launcher.cs", [Text.Encoding]::UTF8)
[IO.File]::WriteAllText($tmp, $code.Replace('@@VERSION_URL@@', $VersionUrl), (New-Object Text.UTF8Encoding $true))

& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/win32icon:$PSScriptRoot\icon.ico" "/out:$PSScriptRoot\BodycamLauncher.exe" `
    "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" `
    "/r:$fw\System.Xaml.dll" "/r:$fw\System.Web.Extensions.dll" $tmp
if ($LASTEXITCODE -ne 0) { throw "La compilation a echoue" }
Remove-Item $tmp
Write-Host "OK : $PSScriptRoot\BodycamLauncher.exe"
