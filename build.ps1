param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework 4.x compiler is required.' }
$dist = Join-Path $root 'dist'
[void](New-Item -ItemType Directory -Path $dist -Force)
$exe = Join-Path $dist 'LlmUsageMinibar.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName)
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 "/win32manifest:$root\app.manifest" "/out:$exe" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
if ($Test) {
    $testExe = Join-Path $dist 'Tests.exe'
    & $compiler /nologo /target:exe /codepage:65001 /main:Minibar.Tests "/out:$testExe" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll $sources "$root\tests\Tests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}
Write-Output $exe
