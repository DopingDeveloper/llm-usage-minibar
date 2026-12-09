param(
    [switch]$Test,
    [switch]$Installer,
    [string]$NsisCompiler,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework 4.x compiler is required.' }
[void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
$dist = (Resolve-Path -LiteralPath $OutputDirectory).Path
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
if ($Installer) {
    if (-not $NsisCompiler) {
        $command = Get-Command 'makensis.exe' -CommandType Application -ErrorAction SilentlyContinue
        if ($command) { $NsisCompiler = $command.Source }
        else { $NsisCompiler = Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe' }
    }
    $NsisCompiler = (Resolve-Path -LiteralPath $NsisCompiler).Path
    Push-Location -LiteralPath $root
    try {
        & $NsisCompiler /V3 /WX "/DAPP_EXE_PATH=$exe" "/DOUTPUT_DIRECTORY=$dist" 'installer.nsi'
        if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
    } finally { Pop-Location }
}
