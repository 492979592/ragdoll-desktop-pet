param(
    [Parameter(Mandatory=$true)][string]$AssetDirectory,
    [Parameter(Mandatory=$true)][string]$OutputFile,
    [ValidateRange(0,1)][double]$HeadX = 0.50,
    [ValidateRange(0,1)][double]$HeadY = 0.32,
    [ValidateRange(0.001,1)][double]$HeadRadiusX = 0.25,
    [ValidateRange(0.001,1)][double]$HeadRadiusY = 0.22
)
$ErrorActionPreference = 'Stop'
$assetFolder = (Resolve-Path -LiteralPath $AssetDirectory).Path
$targetFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputFile)
$outputFolder = [IO.Path]::GetDirectoryName($targetFile)
[void][IO.Directory]::CreateDirectory($outputFolder)
$scratch = Join-Path $PSScriptRoot ('build-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
try {
    $head = Join-Path $scratch 'head.txt'
    $headValues = @($HeadX, $HeadY, $HeadRadiusX, $HeadRadiusY) | ForEach-Object { $_.ToString('R', [cultureinfo]::InvariantCulture) }
    [IO.File]::WriteAllText($head, ($headValues -join ','), [Text.Encoding]::ASCII)
    $frameArgs = foreach ($name in 'idle','left','right','mouse','pet','blink','gaze-left','gaze-right','aperture-left','aperture-right') {
        $framePath = Join-Path $assetFolder "$name.png"
        if (-not [IO.File]::Exists($framePath)) { throw "Missing image: $framePath" }
        "/resource:$framePath,$name.png"
    }

    $framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $wpf = Join-Path $framework 'WPF'
    $compiler = Join-Path $framework 'csc.exe'
    $iconPath = Join-Path $scratch 'pet.ico'
    Add-Type -AssemblyName System.Drawing
    $iconArt = Join-Path $assetFolder 'icon.png'
    if (-not [IO.File]::Exists($iconArt)) { $iconArt = Join-Path $assetFolder 'pet.png' }
    $art = [Drawing.Image]::FromFile($iconArt)
    $iconImage = [Drawing.Bitmap]::new(128,128)
    $graphics = [Drawing.Graphics]::FromImage($iconImage)
    $payload = [IO.MemoryStream]::new()
    try {
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $scale = [Math]::Min(128 / $art.Width, 128 / $art.Height)
        $w = [int]($art.Width * $scale)
        $h = [int]($art.Height * $scale)
        $graphics.DrawImage($art, [Drawing.Rectangle]::new([int]((128-$w)/2), [int]((128-$h)/2), $w, $h))
        $iconImage.Save($payload, [Drawing.Imaging.ImageFormat]::Png)
        $writer = [IO.BinaryWriter]::new([IO.File]::Create($iconPath))
        try {
            $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]1)
            $writer.Write([byte]128); $writer.Write([byte]128); $writer.Write([byte]0); $writer.Write([byte]0)
            $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$payload.Length); $writer.Write([uint32]22)
            $writer.Write($payload.ToArray())
        } finally { $writer.Dispose() }
    } finally { $payload.Dispose(); $graphics.Dispose(); $iconImage.Dispose(); $art.Dispose() }

    $buildTarget = Join-Path $scratch 'Ragdoll.exe'
    $params = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',"/out:$buildTarget",
        "/win32manifest:$PSScriptRoot\app.manifest", "/win32icon:$iconPath", "/resource:$head,head.txt",
        "/r:$wpf\WindowsBase.dll", "/r:$wpf\PresentationCore.dll", "/r:$wpf\PresentationFramework.dll",
        "/r:$wpf\UIAutomationTypes.dll", "/r:$wpf\UIAutomationClient.dll", "/r:$framework\System.Xaml.dll")
    $sources = 'Ragdoll.cs','BodyRig.cs','PawRig.cs','MouseRig.cs','IdleMoves.cs','BlinkLids.cs','TailArt.cs','TailRig.cs','FurOutline.cs','KeyboardDeck.cs','KeyPositions.cs','KeyboardFeedback.cs','LetterBubbles.cs','BubbleFocus.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $compiler @params @frameArgs @sources
    if ($LASTEXITCODE -ne 0) { throw "C# compiler exited with code $LASTEXITCODE" }
    $test = Start-Process -FilePath $buildTarget -ArgumentList '--check-assets' -WindowStyle Hidden -PassThru -Wait
    if ($test.ExitCode -ne 0) { throw 'Embedded image validation failed' }
    [IO.File]::Copy($buildTarget, $targetFile, $true)
    Get-Item -LiteralPath $targetFile | Select-Object FullName,Length
} finally {
    foreach ($f in 'head.txt','pet.ico','Ragdoll.exe') {
        $path = Join-Path $scratch $f
        if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($scratch,$false)
}
