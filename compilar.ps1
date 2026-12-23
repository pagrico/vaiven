# Compila Vaivén con lo que Windows ya trae: no hace falta instalar nada.
$ErrorActionPreference = 'Stop'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "$PSScriptRoot\src\Vaiven.csproj" /nologo /v:m /t:Rebuild
if ($LASTEXITCODE) { throw 'No ha compilado.' }
$prueba = Start-Process "$PSScriptRoot\bin\Vaiven.exe" '--comprobar' -Wait -PassThru
if ($prueba.ExitCode) { throw 'La comprobación interna ha fallado.' }
Write-Host 'Listo: bin\Vaiven.exe'
