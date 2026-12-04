param([Parameter(Mandatory=$true)][string]$Program)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path $Program).Path)
$instance = [Reflection.BindingFlags]'Instance,Public,NonPublic'
function Field($obj, $name) { return ,$obj.GetType().GetField($name,$instance).GetValue($obj) }

# Render the same instant at three lid positions. Compare iris area and all pixels outside the face.
function Eye-Sample($rig, [double]$closure) {
    $rig.GetType().GetMethod('SetBlink',$instance).Invoke($rig,@($closure))
    $view = Field $rig 'View'
    (Field $rig 'body').Parent.UpdateLayout()
    $view.UpdateLayout()
    $frame = [Windows.Media.Imaging.RenderTargetBitmap]::new(512,512,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $frame.Render($view)
    $rgba = [byte[]]::new(512*512*4)
    $frame.CopyPixels($rgba,512*4,0)
    $blue = 0
    for ($y = 108; $y -lt 173; $y++) {
        $start = 4*(512*$y+194)
        $end = $start + 168*4
        for ($i = $start; $i -lt $end; $i += 4) {
            if ([int]$rgba[$i] - [int]$rgba[$i+2] -gt 9 -and $rgba[$i] -gt $rgba[$i+1]) { $blue++ }
        }
        [Array]::Clear($rgba,$start,$end-$start)
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [pscustomobject]@{ Iris = $blue; Body = [Convert]::ToBase64String($sha.ComputeHash($rgba)) } }
    finally { $sha.Dispose() }
}
foreach ($pose in 'Idle','TypingWithMouse','Mouse','Pet','Sleep') {
    $null = [RagdollPreview]::StrikeFrame($pose,360,407,1,512)
    $rig = [RagdollPreview].GetField('rig','Static,NonPublic').GetValue($null)
    $open = Eye-Sample $rig 0
    $half = Eye-Sample $rig 0.5
    $closed = Eye-Sample $rig 1
    if ($open.Body -ne $half.Body -or $open.Body -ne $closed.Body) { throw "Blink changed pixels outside the eyes in $pose." }
    if ($pose -in 'Pet','Sleep') {
        if ($open.Iris -or $half.Iris -or $closed.Iris) { throw "A blink reopened the eyes in $pose." }
    } elseif ($open.Iris -le $half.Iris -or $half.Iris -le $closed.Iris -or $closed.Iris -gt 5) {
        throw "Lids did not progressively cover the iris in $pose."
    }
}
if ($assembly.GetManifestResourceNames() -contains 'idle-scratch-paw.png') { throw 'Unused scratching leg was packaged.' }

$type = $assembly.GetType('PetWindow',$true)
$art = [Activator]::CreateInstance($assembly.GetType('Artwork',$true),$true)
$pet = [Activator]::CreateInstance($type,$instance,$null,[object[]]@($art),$null)
function Tick([long]$now, [long]$idle, [bool]$head = $false) {
    $type.GetMethod('UpdatePet',$instance).Invoke($pet,@($now,$idle,$head))
}
function Travel([long]$now) { $type.GetMethod('RecordMouseTravel',$instance).Invoke($pet,@([double]5,[double]0,$now)) }
function Key([int]$flags,[long]$now) { $type.GetMethod('RecordStrike',$instance).Invoke($pet,@(65,30,$flags,$now)) }
try {
    Tick 0 0
    $due = [long](Field $pet 'nextBlinkAt')
    if ($due -le 0) { throw 'No automatic blink scheduled.' }
    Travel $due
    Key 0 $due
    Tick ($due+90) 90
    $lids = Field (Field $pet 'rig') 'lids'
    if (!$lids.Source -or (Field $pet 'pose').ToString() -ne 'TypingWithMouse') { throw 'Scheduled blink interrupted combined typing and mouse input.' }
    Key 1 ($due+100)
    Tick ($due+300) 200
    if ($lids.Source -or (Field $pet 'nextBlinkAt') -le $due+300) { throw 'Blink did not finish and schedule its successor.' }

    $now = $due+300
    $seen = foreach ($i in 0..4) {
        $now += 11000
        Tick $now 10500
        $gesture = Field $pet 'idleGesture'
        if (!$gesture) { throw 'Expected an idle gesture.' }
        Field $gesture 'Name'
        Tick ($now+300) 10800
        if ($i % 2) { Key 0 ($now+320); Key 1 ($now+330) } else { Travel ($now+320) }
        Tick ($now+340) 10
        if (Field $pet 'idleGesture') { throw 'Input did not cancel the idle gesture.' }
    }
    $wanted = 'EarFlick','HeadTilt','Stretch','HeadShake','BodyShake'
    if (Compare-Object ($wanted | Sort-Object) ($seen | Sort-Object)) { throw "Incorrect idle gesture cycle: $seen" }
    Tick ($now+60330) 59990
    if ((Field $pet 'pose').ToString() -eq 'Sleep') { throw 'Fell asleep early.' }
    Tick ($now+60340) 60000
    if ((Field $pet 'pose').ToString() -ne 'Sleep' -or $lids.Source) { throw 'Sleep did not take over at one minute.' }
    'PASS awake blinking, resting eyes, five interruptible idle gestures and one-minute sleep.'
} finally { $pet.Close() }
