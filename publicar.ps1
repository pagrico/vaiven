# Publica una versión:  .\publicar.ps1 2.0.1  (antes, escribe sus novedades en NOVEDADES.md)
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-Git { git @args; if ($LASTEXITCODE) { throw "Ha fallado: git $args" } }

if (git tag --list "v$Version") { throw "La versión $Version ya existe." }
$info = "$PSScriptRoot\src\Properties\AssemblyInfo.cs"
$texto = [IO.File]::ReadAllText($info) -replace 'Version\("[\d.]+"\)', "Version(`"$Version.0`")"
[IO.File]::WriteAllText($info, $texto)
& "$PSScriptRoot\compilar.ps1"

Invoke-Git add -A
git diff --cached --quiet
if ($LASTEXITCODE) { Invoke-Git commit -m "Versión $Version" }
Invoke-Git tag "v$Version"
# En dos envíos: si la etiqueta viaja con la rama, GitHub puede no lanzar la publicación.
Invoke-Git push origin HEAD
Invoke-Git push origin "v$Version"
Write-Host "Subida la $Version. En un par de minutos estará en https://github.com/pagrico/vaiven/releases"
