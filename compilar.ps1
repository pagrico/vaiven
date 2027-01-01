# Compila Vaivén con lo que Windows ya trae: no hace falta instalar nada.
$ErrorActionPreference = 'Stop'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "$PSScriptRoot\src\Vaiven.csproj" /nologo /v:m /t:Rebuild
if ($LASTEXITCODE) { throw 'No ha compilado.' }
$prueba = Start-Process "$PSScriptRoot\bin\Vaiven.exe" '--comprobar' -Wait -PassThru
if ($prueba.ExitCode) { throw 'La comprobación interna ha fallado.' }
# El instalador es el mismo programa: al llamarse así, abre la ventana de instalación.
Copy-Item "$PSScriptRoot\bin\Vaiven.exe" "$PSScriptRoot\bin\Vaiven-Instalador.exe"
Write-Host 'Listo: bin\Vaiven.exe y bin\Vaiven-Instalador.exe'
