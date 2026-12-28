# Prepare les 2 fichiers a mettre en ligne pour une nouvelle version.
# Exemple : .\publier.ps1 -Jeu "C:\...\BodycamFPS_v0.91.exe" -Version 0.91 -Depot "monpseudo/bodycam-fps" -Notes "Nouvelle map"
param(
    [Parameter(Mandatory)][string]$Jeu,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Depot,
    [string]$Notes = ""
)
$ErrorActionPreference = 'Stop'

$dossier = Join-Path $PSScriptRoot "a-mettre-en-ligne\v$Version"
New-Item -ItemType Directory -Force $dossier | Out-Null
$nom = "BodycamFPS_v$Version.exe"
Copy-Item -LiteralPath $Jeu -Destination (Join-Path $dossier $nom) -Force

$fichier = Get-Item -LiteralPath (Join-Path $dossier $nom)
$info = [ordered]@{
    version = $Version
    url     = "https://github.com/$Depot/releases/download/v$Version/$nom"
    sha256  = (Get-FileHash -LiteralPath $fichier.FullName -Algorithm SHA256).Hash
    size    = $fichier.Length
    notes   = $Notes
}
[IO.File]::WriteAllText((Join-Path $dossier "version.json"), ($info | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))

# le launcher va dans chaque release, sinon le lien "latest" de la page ne marche plus
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "BodycamLauncher.exe") -Destination $dossier -Force

Write-Host "Pret dans : $dossier"
Write-Host "Sur GitHub, cree une release avec le tag v$Version et glisse ces 3 fichiers dedans."
