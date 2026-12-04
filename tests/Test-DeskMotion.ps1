param([Parameter(Mandatory=$true)][string]$Program)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Program).Path)

function Read-Pixels($image, [Windows.Int32Rect]$region) {
    $stride = $region.Width * 4
    $pixels = New-Object byte[] ($stride * $region.Height)
    $image.CopyPixels($region, $pixels, $stride, 0)
    return ,$pixels
}

# This strip includes the front-left corner of the painted keyboard and a few
# pixels of the gap beside it. At this height only the mouse casing can enter.
$corner = [Windows.Int32Rect]::new(110,445,35,16)
# The closer mouse runs alongside the slanted edge as well as the front corner.
# Rows around 405 are where the lower casing comes nearest to the keyboard.
$side = [Windows.Int32Rect]::new(127,403,6,5)
foreach ($pose in 'Idle','Mouse','Pet','TypingWithMouse') {
    $left = [RagdollPreview]::MouseFrame($pose,-100,0,512)
    $reference = [Convert]::ToBase64String((Read-Pixels $left $corner))
    $sideReference = Read-Pixels $left $side
    foreach ($y in -100,0,100) {
        $right = [RagdollPreview]::MouseFrame($pose,100,$y,512)
        if ([Convert]::ToBase64String((Read-Pixels $right $corner)) -cne $reference) {
            throw "Mouse crossed into the keyboard margin in $pose at vertical offset $y."
        }
        $sidePixels = Read-Pixels $right $side
        for ($i = 0; $i -lt $sidePixels.Length; $i++) {
            # The viewport can round translucent color channels by one level.
            if ([Math]::Abs([int]$sidePixels[$i] - $sideReference[$i]) -gt 2) {
                throw "Mouse crossed into the slanted keyboard edge in $pose at vertical offset $y."
            }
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

# Drive the same input handlers and frame update used on the desktop. Leave the
# window unopened so this test never moves the real pointer or registers for input.
$members = [Reflection.BindingFlags]'Instance,Public,NonPublic'
$art = [Activator]::CreateInstance($assembly.GetType('Artwork', $true), $true)
$petType = $assembly.GetType('PetWindow', $true)
$pet = [Activator]::CreateInstance($petType, $members, $null, [object[]]@($art), $null)
function Read-Field($instance, [string]$name) {
    return ,$instance.GetType().GetField($name, $members).GetValue($instance)
}
$rig = Read-Field $pet 'rig'
$mouse = Read-Field $rig 'mouse'
# The cat faces us. Its keyboard paw is the screen-right mesh in the renderer.
$keyboardPaw = Read-Field (Read-Field $rig 'rightPaw') 'Model'
$mouseSideKeyboardPaw = Read-Field (Read-Field $rig 'leftPaw') 'Model'
function Is-Gripping {
    return $mouse.GetType().GetProperty('IsGripping', $members).GetValue($mouse, $null)
}
function Key-Event([int]$key, [int]$scan, [int]$flags, [long]$ms) {
    $petType.GetMethod('HandleKeyboardInput', $members).Invoke($pet, @($key, $scan, $flags, $ms))
}
function Move-Pointer([double]$dx, [long]$ms) {
    $petType.GetMethod('RecordMouseTravel', $members).Invoke($pet, @($dx, [double]0, $ms))
}
function Draw-Frame([long]$ms) {
    $petType.GetMethod('UpdatePet', $members).Invoke($pet, @($ms, [long]0, $false))
}
function Check-MixedFrame([string]$label) {
    if (!(Is-Gripping) -or !$keyboardPaw.Geometry -or $mouseSideKeyboardPaw.Geometry) {
        throw "$label should show the cat's right paw gripping the mouse and its left paw typing."
    }
}
try {
    (Read-Field $pet 'bubbleOption').IsChecked = $false
    Key-Event 0x50 0x19 0 1000  # P normally uses the mouse-side paw.
    Draw-Frame 1040
    if ((Is-Gripping) -or !$mouseSideKeyboardPaw.Geometry) { throw 'Typing-only P used the wrong paw.' }
    $initialX = Read-Field $mouse 'offsetX'
    Move-Pointer -90 1072
    Draw-Frame 1072
    Check-MixedFrame 'Moving the mouse with P held'
    if ([Math]::Abs((Read-Field $mouse 'offsetX') - $initialX) -lt .5) {
        throw 'The held mouse did not slide while typing.'
    }
    $tip = $keyboardPaw.Geometry.Positions.Count - 6
    $pX = $keyboardPaw.Geometry.Positions[$tip].X
    Key-Event 0x50 0x19 1 1080
    Key-Event 0x41 0x1e 0 1100
    Move-Pointer -55 1136
    Draw-Frame 1140
    Check-MixedFrame 'Alternating across the keyboard while moving the mouse'
    if ([Math]::Abs($keyboardPaw.Geometry.Positions[$tip].X - $pX) * 512 -lt 12) {
        throw 'The typing paw did not reach toward different letters.'
    }
    Key-Event 0x41 0x1e 1 1150
    foreach ($ms in 1200,1280,1360,1440) {
        Move-Pointer 55 $ms
        Draw-Frame $ms
        if (!(Is-Gripping)) { throw "The mouse lost its paw between keystrokes at ${ms}ms." }
    }
    Key-Event 0x08 0x0e 0 1450
    Draw-Frame 1475
    Check-MixedFrame 'Pressing Backspace after the mouse was already moving'
    $petType.GetMethod('RecordMouseButtons', $members).Invoke($pet, @(1, [long]1480))
    Draw-Frame 1480
    Check-MixedFrame 'Clicking with Backspace held'
    Key-Event 0x08 0x0e 1 1500
    $parkedX = Read-Field $mouse 'offsetX'
    Key-Event 0x50 0x19 0 1520
    Draw-Frame 1560
    Draw-Frame 1900
    Check-MixedFrame 'Holding a mouse button while typing P without pointer travel'
    $petType.GetMethod('RecordMouseButtons', $members).Invoke($pet, @(2, [long]1910))
    for ($ms = 1920; $ms -le 2752; $ms += 32) {
        Draw-Frame $ms
        if (!$keyboardPaw.Geometry -or $mouseSideKeyboardPaw.Geometry) {
            throw "The cat switched typing paws midway through the same held key at ${ms}ms."
        }
        if ([Math]::Abs((Read-Field $mouse 'offsetX') - $parkedX) -gt .04) {
            throw "The desk mouse moved without new pointer travel at ${ms}ms."
        }
    }
    Key-Event 0x50 0x19 1 2780
    Draw-Frame 3750
    if (Is-Gripping) { throw 'The mouse grip persisted after both inputs stopped.' }
    Key-Event 0x50 0x19 0 3800
    Draw-Frame 3832
    if ((Is-Gripping) -or !$mouseSideKeyboardPaw.Geometry) { throw 'Ordinary typing did not resume after releasing the mouse.' }
    "PASS mixed input in both orders, alternating keys, clicks, held keys, and parked mouse."
} finally {
    $pet.Close()
}

# Sample the visible silhouettes on the 512px artwork. Isolate each limb so
# that the fur on the chest or the keyboard beneath it cannot add to its width.
$null = [RagdollPreview]::StrikeFrame('TypingWithMouse',360,407,1,512)
$frameRig = [RagdollPreview].GetField('rig','Static,NonPublic').GetValue($null)
$view = Read-Field $frameRig 'View'
function Snapshot($element) {
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(512,512,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($element)
    return $bitmap
}
function Paw-Snapshot($selected) {
    $hidden = @{}
    foreach ($model in $view.Children[0].Content.Children) {
        if ($model -is [Windows.Media.Media3D.GeometryModel3D] -and $model -ne $selected -and $model.Geometry) {
            $hidden[$model] = $model.Geometry
            $model.Geometry = $null
        }
    }
    try { return Snapshot $view }
    finally { foreach ($model in $hidden.Keys) { $model.Geometry = $hidden[$model] } }
}
function Measure-Width($bitmap, $x, $y, $dx, $dy) {
    $pixels = Read-Pixels $bitmap ([Windows.Int32Rect]::new(0,0,512,512))
    $count = 0
    foreach ($step in -68..68) {
        $col = [int][Math]::Round($x + $step * $dx)
        $row = [int][Math]::Round($y + $step * $dy)
        if ($pixels[($row * 512 + $col) * 4 + 3] -ge 128) { $count++ }
    }
    return $count
}
$keyImage = Paw-Snapshot (Read-Field (Read-Field $frameRig 'rightPaw') 'Model')
$mouseImage = Paw-Snapshot (Read-Field (Read-Field $frameRig 'mouse') 'Model')
$frameRig.GetType().GetMethod('SetIdleMove',$members).Invoke($frameRig,@('Scratch', 0.49))
$frameRig.GetType().GetMethod('Apply',$members).Invoke($frameRig,@([double]0,[double]0,[double]0,[double]1,[double]0))
$hindPaw = Read-Field (Read-Field $frameRig 'idleMoves') 'paw'
$paint = $hindPaw.Parent
$paint.Measure([Windows.Size]::new(512,512))
$paint.Arrange([Windows.Rect]::new(0,0,512,512))
$paint.UpdateLayout()
$null = Snapshot $view
$hindImage = Snapshot $hindPaw
# The mouse foreleg runs diagonally. Measure across the palm, perpendicular to its reach.
$keyWidth = Measure-Width $keyImage 360 391 1 0
$gripWidth = Measure-Width $mouseImage 93 372 .56 .83
$hindWidth = Measure-Width $hindImage 406 148 1 0
$ankleWidth = Measure-Width $hindImage 411 179 1 0
if ($keyWidth -le 0 -or $gripWidth -lt .8*$keyWidth -or $gripWidth -gt 1.18*$keyWidth -or
    $hindWidth -lt .8*$keyWidth -or $hindWidth -gt 1.18*$keyWidth -or
    $ankleWidth -lt .6*$keyWidth -or $ankleWidth -gt $hindWidth) {
    throw "Disproportionate paws at 512px: keyboard=$keyWidth, mouse=$gripWidth, scratch=$hindWidth, ankle=$ankleWidth."
}
"PASS rendered paw widths: keyboard=$keyWidth, mouse=$gripWidth, scratch=$hindWidth, ankle=$ankleWidth."
