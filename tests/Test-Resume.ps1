param([Parameter(Mandatory=$true)][string]$Program)
$ErrorActionPreference = 'Stop'
$programPath = (Resolve-Path -LiteralPath $Program).Path
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $fx 'WPF'
$runner = Join-Path ([IO.Path]::GetTempPath()) ('RagdollResumeTest-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & "$fx\csc.exe" /nologo /codepage:65001 /platform:x64 "/out:$runner" "/r:$wpf\WindowsBase.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" "/r:$fx\System.Xaml.dll" (Join-Path $PSScriptRoot 'ResumeCheck.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile the resume test.' }
    & $runner $programPath
    if ($LASTEXITCODE -ne 0) { throw 'Resume regression test failed.' }
} finally {
    if ([IO.File]::Exists($runner)) { [IO.File]::Delete($runner) }
}
