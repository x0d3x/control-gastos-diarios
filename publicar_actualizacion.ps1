param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $false)]
    [string]$Notas = "Mejoras y correcciones generales."
)

$ErrorActionPreference = "Stop"

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "El formato de -Version debe ser X.Y.Z (ejemplo: 2.7.1)"
}

Write-Host "1. Actualizando versión a $Version en AssemblyInfo.cs e installer_script.iss..." -ForegroundColor Cyan

$assemblyInfo = Get-Content "AssemblyInfo.cs" -Raw
$assemblyInfo = $assemblyInfo -replace 'AssemblyVersion\("[^"]+"\)', "AssemblyVersion(`"$Version.0`")"
$assemblyInfo = $assemblyInfo -replace 'AssemblyFileVersion\("[^"]+"\)', "AssemblyFileVersion(`"$Version.0`")"
$assemblyInfo = $assemblyInfo -replace 'AssemblyInformationalVersion\("[^"]+"\)', "AssemblyInformationalVersion(`"$Version`")"
Set-Content "AssemblyInfo.cs" -Value $assemblyInfo -Encoding UTF8

$iss = Get-Content "installer_script.iss" -Raw
$iss = $iss -replace '#define MyAppVersion "[^"]+"', "#define MyAppVersion `"$Version`""
Set-Content "installer_script.iss" -Value $iss -Encoding UTF8

Write-Host "2. Publicando aplicación autónoma en modo Release (win-x64 self-contained)..." -ForegroundColor Cyan
$publishDir = "bin\Release\net10.0-windows\win-x64\publish"
if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
dotnet publish -c Release -r win-x64 --self-contained true
if ($LASTEXITCODE -ne 0) { throw "Error en dotnet publish" }

Write-Host "3. Compilando instalador con Inno Setup..." -ForegroundColor Cyan
$iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) { throw "No se encontró Inno Setup en $iscc" }
& $iscc "installer_script.iss"
if ($LASTEXITCODE -ne 0) { throw "Error al compilar el instalador con Inno Setup" }

Write-Host "4. Subiendo cambios a GitHub y creando Release v$Version..." -ForegroundColor Cyan
git add -A
$status = git status --porcelain
if ($status) {
    git commit -m "Release v$Version - $Notas"
}
git push origin main

gh release create "v$Version" "installer\Instalador_Control_Gastos_Diarios.exe" --title "Versión $Version" --notes "$Notas"
if ($LASTEXITCODE -ne 0) { throw "Error al crear la Release en GitHub" }

Write-Host "¡Listo! La versión v$Version ya está publicada y disponible en el botón 'Actualizar Software'." -ForegroundColor Green
