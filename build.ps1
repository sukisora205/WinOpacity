param(
    [string]$Csc = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src\WinOpacity.cs'
$manifest = Join-Path $root 'src\app.manifest'
$icon = Join-Path $root 'src\app.ico'
$config = Join-Path $root 'src\app.config'
$outDir = Join-Path $root 'dist'
$exe = Join-Path $outDir 'WinOpacity.exe'

if (-not $Csc) {
    $candidates = @(
        (Join-Path $root 'tools\roslyn\pkg\tasks\net472\csc.exe'),
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe')
    )
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $vs = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -property installationPath 2>$null
        if ($vs) { $candidates += (Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe') }
    }
    $Csc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Csc -or -not (Test-Path $Csc)) {
    throw 'csc.exe not found. Install the .NET SDK or Visual Studio Build Tools, or pass -Csc pointing to a Roslyn csc.exe that supports C# 10.'
}

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$compilerArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/unsafe+', '/debug-',
    '/codepage:65001', '/langversion:10.0',
    "/out:$exe",
    "/win32manifest:$manifest",
    "/win32icon:$icon",
    '/reference:System.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Core.dll',
    $src
)

& $Csc @compilerArgs
if ($LASTEXITCODE -ne 0) { throw "build failed: exit code $LASTEXITCODE" }

# WinForms config needed for Per-Monitor V2 DPI. Must sit next to the exe with the same name + .config.
Copy-Item -LiteralPath $config -Destination (Join-Path $outDir 'WinOpacity.exe.config') -Force

Get-Item $exe, (Join-Path $outDir 'WinOpacity.exe.config') |
    Select-Object FullName, Length, LastWriteTime | Format-List
