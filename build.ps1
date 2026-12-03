$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path
$outputDirectory = Join-Path $projectDirectory 'dist'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The Windows C# compiler was not found.'
}

New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
& (Join-Path $projectDirectory 'scripts\make-icon.ps1')
$compilerArguments = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    '/win32icon:assets\awake-controller.ico',
    '/resource:assets\awake-controller-icon.png,AwakeController.Icon',
    '/out:dist\AwakeController.exe',
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.Windows.Forms.dll',
    'src\AwakeController.cs'
)
Push-Location $projectDirectory
try {
    & $compiler $compilerArguments
} finally {
    Pop-Location
}
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE."
}

Write-Host "Built $outputDirectory\AwakeController.exe"
