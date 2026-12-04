param([Parameter(Mandatory=$true)][string]$Program)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Program).Path)

function Read-Pixels($image, [Windows.Int32Rect]$region) {
    $stride = $region.Width * 4
    $pixels = New-Object byte[] ($stride * $region.Height)
    $image.CopyPixels($region, $pixels, $stride, 0)
    return ,$pixels
}

# This strip includes the front-left corner of the painted keyboard and a few
# pixels of the gap beside it. At this height only the mouse casing can enter.
$corner = [Windows.Int32Rect]::new(110,445,35,16)
foreach ($pose in 'Idle','Mouse','Pet') {
    $left = [RagdollPreview]::MouseFrame($pose,-100,0,512)
    $reference = [Convert]::ToBase64String((Read-Pixels $left $corner))
    foreach ($y in -100,0,100) {
        $right = [RagdollPreview]::MouseFrame($pose,100,$y,512)
        if ([Convert]::ToBase64String((Read-Pixels $right $corner)) -cne $reference) {
            throw "Mouse crossed into the keyboard margin in $pose at vertical offset $y."
        }
    }
}

# At the small desktop size, follow the top edge of the outside tail hairs.
function Measure-TailTravel([string]$pose) {
    $column = [Windows.Int32Rect]::new(7,92,1,56)
    $edges = foreach ($i in 0..12) {
        $frame = [RagdollPreview]::Frame($pose,0,0,0,$i * .53,180)
        $pixels = Read-Pixels $frame $column
        $row = 0
        while ($row -lt $column.Height -and $pixels[$row*4+3] -lt 160) { $row++ }
        if ($row -eq $column.Height) { throw "Tail outside the sample column in $pose." }
        $row
    }
    $range = $edges | Measure-Object -Minimum -Maximum
    return $range.Maximum - $range.Minimum
}
$awake = Measure-TailTravel 'Idle'
$asleep = Measure-TailTravel 'Sleep'
if ($awake -lt 4 -or $asleep -gt 3 -or $asleep -ge $awake) {
    throw "Unexpected tail travel at 180px: awake=$awake, asleep=$asleep."
}
"PASS mouse clearance and tail travel at 180px (awake=$awake, asleep=$asleep)."
