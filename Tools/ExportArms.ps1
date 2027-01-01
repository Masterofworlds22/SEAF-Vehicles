#requires -Version 7
# Supply a named output sibling of the original arm studies and a clean Armor-17 source checkout.
param([Parameter(Mandatory)][string]$Output,[Parameter(Mandatory)][string]$Baseline,
      [ValidateSet('all','auto','tank','laser')][string]$Weapon='all')
$ErrorActionPreference='Stop'
$env:EXO31_BASE=(Resolve-Path -LiteralPath "$Baseline\Source").Path
$env:EXO31_TOOLS=$PSScriptRoot
$env:EXO31_ROOT=(Resolve-Path -LiteralPath $Output).Path
$family=Split-Path $env:EXO31_ROOT
if((git -C $Baseline rev-parse HEAD) -ne 'c17a19dde29ee451aee219b15286ec9fd50716cf' -or (git -C $Baseline status -s -- Source)){throw 'Expected the clean 0.1.21.4 model sources'}
# These studio-only recipes are inputs to the compiler. Never run an
# unrecognized script from an output directory or from a different study.
$pins=@{
 'Arm-Armor-29'='DB90DE9986B9C8A1BC5BE0C816D43807A1486A88B304D1FFF1CD286998E07814'
 'Emancipator-28'='D4EAEFEBB1345B765EC39395A6528327937095A4AC05098530A06E1C044A6B6C'
 'Gatling-Laser-24'='D3598D3E88EFD297226ABFFC486DF533BD9AFFE0D0175FDECEA48E464BECB124'
 'Anti-tank-Concept-25'='40E8480EA2A30110383271554B17A9A43987DC824717F8E6C26443A874F742EF'
}
foreach($study in $pins.Keys){
    if((Get-FileHash -LiteralPath "$family\$study\Study\Render.ps1").Hash -ne $pins[$study]){
        throw "Unexpected study recipe in $study"
    }
}
$harness=Get-Content -Raw -LiteralPath "$family\Arm-Armor-29\Study\Render.ps1"
$harness=$harness.Replace('$root=(Resolve-Path -LiteralPath "$PSScriptRoot\..").Path','$root=$env:EXO31_ROOT')
$harness=$harness.Replace("foreach(`$d in 'Work','Evidence','Views','Media','Audio')","foreach(`$d in 'Work')")
$harness=$harness.Replace('Patriot.Walker.ArmShow','Patriot.Walker.ArmExport')
$harness=$harness.Replace('$logic+=(Get-ChildItem -LiteralPath "$root\Study" -Filter ''*.cs'' -File).FullName',@'
    $logic+=(Get-ChildItem -LiteralPath "$studies\Arm-Armor-29\Study" -Filter '*.cs' -File).FullName
    $logic+=@("$env:EXO31_TOOLS\ExportArms.cs","$env:EXO31_TOOLS\Helical.cs","$env:EXO31_TOOLS\Shoulders.cs")
    if('#KEY#' -eq 'auto'){$logic=@($logic|Where-Object {$_ -ne "$previous\Feeds.cs"})}
'@)
# Replace the two rectangular castings before compilation, after the earlier
# study has made its own edits. No changes to the archived study sources.
$anchor="    if('#KEY#' -eq 'auto'){"+[char]10+'        # Carry the top return and its two rear fasteners over the longer shoulder.'
$harness=$harness.Replace([string][char]13,'')
if(!$harness.Contains($anchor)){throw 'Recheck shoulder compiler anchor'}
$harness=$harness.Replace($anchor,@'
    if('#KEY#' -ne 'auto'){
        $name=if('#KEY#' -eq 'laser'){'Forms.cs'}else{'AntiTank.cs'}
        $path=@($logic|Where-Object {[IO.Path]::GetFileName($_) -eq $name})
        if($path.Count -ne 1){throw "Check $name inputs"}
        $old=[IO.File]::ReadAllText($path[0])
        $span=[regex]'(?m)^ +Tray\(1\.378f[^\r\n]*,3\.335f,-\.575f,\.338f,[^\r\n]*,Housing\);\r?\n +Tray\(1\.378f[^\r\n]*,3\.335f,\.123f,\.224f,[^\r\n]*,Paint\);'
        if($span.Matches($old).Count -ne 1){throw "Check $name shoulder shell"}
        if('#KEY#' -eq 'tank'){
            $vents='for(int j=0;j<2;j++)SideMark(1.684f,-.352f+j*.175f,3.374f,.039f,.081f,hard,.017f);'
            if(!$old.Contains($vents)){throw 'Check old cannon side marks'}
            $old=$old.Replace($vents,'')
            # Preserve the shared crown and brace. Fit the cannon-specific pair
            # of bolted plates in place of the stock Gatling's folded nose.
            Set-ConceptSource 'PlateShoulders' ([ordered]@{
                'if(gun)FrontGuard(seat,w,f);'=''
                'var skirt=Slab(flank'='if(gun){CannonPlates(seat,flank,w,b,f);return;} var skirt=Slab(flank'
            })
            $logic=@($logic|Where-Object {$_ -ne "$src\PlateShoulders.cs"})+"$work\PlateShoulders.cs"
        }
        [IO.File]::WriteAllText("$work\$name",$span.Replace($old,'            ShoulderHood();'))
        $logic=@($logic|Where-Object {$_ -ne $path[0]})+"$work\$name"
    }
    if('#KEY#' -eq 'auto'){
'@)
$harness=$harness.Replace('[IO.File]::WriteAllText($run,$recipe)',@'
        $recipe=$recipe.Replace('$src=(Resolve-Path -LiteralPath "$studies\..\..\GitHub\SEAF-Vehicles-Armory\Source").Path','$src=$env:EXO31_BASE')
        # The laser study's generated copy also belongs to the scratch build.
        $recipe=$recipe.Replace("'Study.cs','Emitter.cs','AntiTank.cs',","'Study.cs','Emitter.cs','Forms.cs','AntiTank.cs',")
        if(!$recipe.Contains('$src=$env:EXO31_BASE') -or !$recipe.Contains('ArmExport') -or !$recipe.Contains('Helical.cs')){throw 'Check the compiler recipe'}
        [IO.File]::WriteAllText($run,$recipe)
'@)
if(!$harness.Contains('$root=$env:EXO31_ROOT')){throw 'Check the study path'}
& ([scriptblock]::Create($harness)) -Weapon $Weapon -Mode probe
