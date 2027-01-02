#requires -Version 7
# Use the private model directory, including the exported arms and both factory motion files.
param([Parameter(Mandatory)][string]$Model,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$model=(Resolve-Path -LiteralPath $Model).Path
$src=Join-Path (Split-Path $PSScriptRoot) 'Source'
if(!(Test-Path -LiteralPath $Output)){[void](New-Item -ItemType Directory -Path $Output)}
$w=(Resolve-Path -LiteralPath $Output).Path
foreach($name in 'Autocannon','AntiTank','GatlingLaser','EXO49','EXO51','EXO55','Lumberer','Torch','Flak','Shield'){
    if(Test-Path -LiteralPath "$w\$name.png"){throw "Icon already exists for $name. Supply a fresh output directory."}
}
$names='Access Adapter Approach CabPose CabWelds CaseProfiles DisplayMesh EffectMask Equipment Hardware Lamps LimbEffects Livery Loader PaintScheme PlateBody PlateForms PlateLayout PlateLegs PlateShoulders Pose Raster RigData RoofMount Rotor ShellPaint SteelLayout Stride ArmRig ArmSkin ArmModel Exosuits FactoryRig FactorySkin FactoryMotion LumbererModel LumbererArmor LumbererLoad'
$logic=foreach($name in $names.Split(' ')){Join-Path $src "$name.cs"}
$inputs=@('namespace Patriot {')
foreach($entry in @{Armament='ArmWeapon';Retrofit='PlateKit'}.GetEnumerator()){
    $line=Select-String -LiteralPath "$src\$($entry.Key).cs" -Pattern "enum $($entry.Value)\s*:\s*byte\s*\{[^}]+\}"
    if(@($line).Count -ne 1){throw "Check $($entry.Value)"}
    $inputs+=$line.Line
}
$inputs+='}'
$dotnet=Split-Path -Parent (Get-Command dotnet).Source
$sdk=Get-ChildItem -Path "$dotnet\sdk" -Directory -Filter '6.0.*' | Sort-Object {[version]$_.Name} | Select-Object -Last 1
if(!$sdk){throw 'The .NET 6 SDK is required'}
$csc=Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
$refs=foreach($name in 'NETCore','WindowsDesktop'){
    $pack=Get-ChildItem -Path "$dotnet\packs\Microsoft.$name.App.Ref" -Directory -Filter '6.0.*' | Sort-Object {[version]$_.Name} | Select-Object -Last 1
    Get-ChildItem -LiteralPath "$pack\ref\net6.0" -File -Filter '*.dll' | Where-Object {$name -eq 'NETCore' -or $_.Name -eq 'System.Drawing.Common.dll'} | ForEach-Object {'-r:'+$_.FullName}
}
$work=Join-Path $w ('.icons-'+[guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $work)
$old=$env:DOTNET_PROCESSOR_COUNT,$env:DOTNET_CLI_TELEMETRY_OPTOUT,$env:DOTNET_GCHeapHardLimit
try{
    $env:DOTNET_PROCESSOR_COUNT='1'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    $env:DOTNET_GCHeapHardLimit='0x18000000'
    $inputs | Set-Content -LiteralPath "$work\Inputs.cs" -Encoding utf8NoBOM
    & dotnet $csc -nologo -target:exe -main:Patriot.Walker.ArmIcons -langversion:10 -parallel- -optimize+ -deterministic -nowarn:0649,0169 "-out:$work\Check.dll" @refs @logic "$work\Inputs.cs" "$PSScriptRoot\ArmIcons.cs"
    if($LASTEXITCODE){throw 'Arm icon compilation failed'}
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.WindowsDesktop.App","version":"6.0.0"}}}' | Set-Content -LiteralPath "$work\Check.runtimeconfig.json" -Encoding ascii
    & dotnet "$work\Check.dll" $model $w
    if($LASTEXITCODE){throw 'Arm icon render failed'}
}finally{
    $env:DOTNET_PROCESSOR_COUNT,$env:DOTNET_CLI_TELEMETRY_OPTOUT,$env:DOTNET_GCHeapHardLimit=$old
    foreach($file in 'Inputs.cs','Check.dll','Check.runtimeconfig.json'){
        if(Test-Path -LiteralPath "$work\$file"){Remove-Item -LiteralPath "$work\$file"}
    }
    if(!(Get-ChildItem -LiteralPath $work -Force)){Remove-Item -LiteralPath $work}
}
