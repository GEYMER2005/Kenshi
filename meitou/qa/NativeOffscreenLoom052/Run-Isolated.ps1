[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,
      [Parameter(Mandatory)][string]$Dotnet,
      [ValidateRange(35000,49000)][int]$Port=38443,
      [switch]$LaunchApproved)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
if(!$LaunchApproved){throw 'Use only the exclusive isolated QA client slot.'}
function CheckSlot {
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Game/QA client slot occupied.'}
}
CheckSlot
$tag=Get-Date -Format yyyyMMdd-HHmmssfff
$source=(Resolve-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Kenshi-LEB-052-QA\qa052\game')).Path
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$run=Join-Path $env:LOCALAPPDATA "Kenshi-OffscreenLoom052-Run-$tag"
$package=Join-Path $env:LOCALAPPDATA "Kenshi-OffscreenLoom052-Package-$tag"
if(Test-Path -LiteralPath $run){throw 'Run directory is not virgin.'}
& (Join-Path $PSScriptRoot 'Build-Package.ps1') -ClientDirectory $client -Dotnet $Dotnet -NewPackageRoot $package
$game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$runClient=Join-Path $run 'client'
$slot=Join-Path $profile 'save\Bridge-QA-OffscreenLoom052'
New-Item -ItemType Directory -Path $game,$profile,$runClient,(Join-Path $game 'mods')|Out-Null
"QA root: $run"
foreach($name in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $source $name)
    $assetRoot=if($asset.LinkType){@($asset.Target)[0]}else{$asset.FullName}
    New-Item -ItemType Junction -Path (Join-Path $game $name) -Target $assetRoot|Out-Null
}
Get-ChildItem -LiteralPath $source -File|Where-Object Name -Match '^(?:kenshi(_x64\.exe|\.cfg)|currentVersion\.txt|resources\.cfg|settings\.cfg|steam_appid\.txt|controls\.cfg)$'|Copy-Item -Destination $game
Get-ChildItem -LiteralPath $client|Where-Object {
    (!$_.LinkType -or $_.LinkType -eq 'HardLink') -and (($_.PSIsContainer -and $_.Name -in @('Assets','locale','licenses')) -or (!$_.PSIsContainer -and $_.Name -match '\.(dll|exe|so|json|dat|bin)$'))
}|Copy-Item -Destination $runClient -Recurse
if(!(Test-Path -LiteralPath (Join-Path $runClient 'MeitouClient.exe') -PathType Leaf)){throw 'Isolated copied client missing.'}
Copy-Item -LiteralPath (Join-Path $package 'LEBOffscreenLoom052QA') -Destination (Join-Path $game 'mods') -Recurse
$config=Join-Path $package 'mods.cfg'
$old=@{}; foreach($key in 'KENSHI_PATH','MEITOU_DATA_DIR','LEB052_LOOM_PHASE','LEB052_LOOM_FED','LEB052_LOOM_EMPTY'){$old[$key]=[Environment]::GetEnvironmentVariable($key)}
$seq=0
function Ask([string]$cmd,[switch]$AllowRefusal){
    $id="loom"+(++$script:seq)
    $script:writer.WriteLine("$id $cmd")
    do {
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No response: $cmd"}
        [IO.File]::AppendAllText("$script:outFile.jsonl",$line+[Environment]::NewLine)
        $result=$line|ConvertFrom-Json
    }until($result.id -eq $id)
    if(!$AllowRefusal -and !$result.ok){throw "Native command refused: $cmd"}
    return $result
}
function Mark([string]$pattern){
    Select-String -LiteralPath $script:outFile -Pattern $pattern|Select-Object -Last 1
}
function Advance([int]$ticks){
    $null=Ask "step $ticks"
    Start-Sleep -Milliseconds 140
}
function Pos {
    $data=(Ask 'observe --radius 100').data
    $sq=@($data.squad)
    if($data.squadCount -ne 1 -or $sq.Count -ne 1 -or !$sq[0].selected -or
       !($sq[0].id -cmatch '^c:[0-9]+\.[0-9]+$') -or @($sq[0].position).Count -ne 3){
        throw 'Expected exactly one selected, staged QA observer.'
    }
    $xyz=@($sq[0].position|ForEach-Object {[double]$_})
    if(@($xyz|Where-Object {![double]::IsFinite($_)}).Count){throw 'Invalid native position.'}
    return @{Id=[string]$sq[0].id;X=$xyz[0];Z=$xyz[2]}
}
function Distance($p,[double]$x,[double]$z){
    [Math]::Sqrt([Math]::Pow($p.X-$x,2)+[Math]::Pow($p.Z-$z,2))
}
function Point([string]$raw){
    $v=[double]::Parse($raw,[Globalization.CultureInfo]::InvariantCulture)
    if(![double]::IsFinite($v) -or [Math]::Abs($v) -gt 200000){throw 'Invalid plot coordinate.'}
    return $v
}
function Move-Observer([string]$actor,[double]$x,[double]$z){
    if((Pos).Id -cne $actor){throw 'Observer identity changed; refusing movement.'}
    $cx=[int][Math]::Round($x);$cz=[int][Math]::Round($z)
    $null=Ask "tp $cx $cz"
    $null=Ask "camera focus $cx $cz"
    Advance 90
    $moved=Pos
    if($moved.Id -cne $actor -or (Distance $moved $cx $cz) -gt 220){
        throw 'Native observer did not reach the requested position.'
    }
    return $moved
}
function Check-Warm($clientProcess){
    $initial=Pos
    $null=Ask 'speed 1'; Start-Sleep -Seconds 7; $null=Ask 'speed 0'
    $ready=$null
    for($i=0;$i -lt 100 -and !$ready;$i++){
        if($fail=Mark 'OFFAUTO052_END (.+)'){throw $fail.Line}
        Advance 45
        $ready=Mark ('OFFAUTO052_READY site=([0-9A-Za-z.:-]+) control=([0-9A-Za-z.:-]+) '+
                    '.*returnX=([-+0-9.Ee]+) returnZ=([-+0-9.Ee]+) .*stagedBagNotSupply=True')
    }
    if(!$ready){throw 'No bounded native loom READY witness.'}
    $m=$ready.Matches[0].Groups
    $fed=$m[1].Value;$empty=$m[2].Value
    $x=Point $m[3].Value;$z=Point $m[4].Value
    if($fed -ceq $empty -or (Distance $initial $x $z) -gt 1500){
        throw 'Paired fixture is not close to the sole observer.'
    }
    # Known Admag coordinate; measure against the actual fixture before and after the move.
    $farX=-89275;$farZ=15301
    if((Distance @{X=$x;Z=$z} $farX $farZ) -lt 20000){throw 'Destination too close to the actual fixture.'}
    $moved=Move-Observer $initial.Id $farX $farZ
    if((Distance $moved $x $z) -lt 20000){throw 'Native observer is still near the source.'}
    $marker=$null
    for($i=0;$i -lt 110 -and !$marker;$i++){
        Advance 160
        $marker=Mark 'OFFAUTO052_END (.+)'
    }
    $full=Mark 'OFFAUTO052_FULLY_FAR .* active=False loaded=False requested=False'
    $line=if($marker){$marker.Matches[0].Groups[1].Value}else{''}
    if(!$full -or $line -cnotmatch '^pass=True ' -or
       $line -cnotmatch ('\bfed='+[regex]::Escape($fed)+'\b') -or
       $line -cnotmatch ('\bempty='+[regex]::Escape($empty)+'\b') -or
       $line -cnotmatch 'fedOutput=1 emptyOutput=0 .*nativeOperators=0 zonesFullyUnloaded=True'){
        throw "$(if($line){$line}else{'No bounded offscreen production PASS'})"
    }

    # The probe is already terminal. Return only the QA observer; the actual published
    # position must be committed before saving, not merely acknowledged by tp.
    $ret=Move-Observer $initial.Id $x $z
    if((Distance $ret $x $z) -gt 220 -or (Test-Path -LiteralPath $slot)){
        throw 'Observer return or new exact save slot failed verification.'
    }
    $env:LEB052_LOOM_FED=$fed;$env:LEB052_LOOM_EMPTY=$empty
    $script:origin=@{X=$x;Z=$z}
    $null=Ask 'quicksave Bridge-QA-OffscreenLoom052'
    $wall=[DateTime]::UtcNow.AddSeconds(35)
    while(!(Test-Path -LiteralPath $save -PathType Leaf)){
        if($clientProcess.HasExited -or [DateTime]::UtcNow -gt $wall){throw 'Native QA save did not appear.'}
        Start-Sleep -Milliseconds 250
    }
    return $line
}
function Check-Cold {
    if((Distance (Pos) $script:origin.X $script:origin.Z) -gt 220){
        throw 'Cold save did not preserve the actual observer return location.'
    }
    $marker=$null
    for($i=0;$i -lt 44 -and !$marker;$i++){
        Advance 150
        $marker=Mark 'OFFAUTO052_COLD_END (.+)'
    }
    $line=if($marker){$marker.Matches[0].Groups[1].Value}else{''}
    if($line -cnotmatch '^pass=True nativeFed=1 diskFed=1 nativeEmpty=0 diskEmpty=0 .*noReplayOrHydration=True'){
        throw "$(if($line){$line}else{'No bounded cold native disk witness'})"
    }
    return $line
}
function Run-Phase([string]$phase){
    CheckSlot
    $env:LEB052_LOOM_PHASE=$phase
    $script:outFile=Join-Path $run "$phase.out.txt"
    $err=Join-Path $run "$phase.err.txt"
    $args=@('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f $config),'--control-port',"$Port",'--quit-after','320')
    if($phase -eq 'warm'){$args+=@('--new-game')}else{$args+=@('--load',('"{0}"' -f $slot))}
    $clientProcess=Start-Process -FilePath (Join-Path $runClient 'MeitouClient.exe') -ArgumentList $args -WorkingDirectory $profile -WindowStyle Hidden -RedirectStandardOutput $script:outFile -RedirectStandardError $err -PassThru
    $socket=$null
    try {
        try{$clientProcess.PriorityClass='BelowNormal'}catch{}
        $until=[DateTime]::UtcNow.AddSeconds(115)
        while(!(Select-String -LiteralPath $script:outFile -Pattern 'no-gpu\s+world ready' -Quiet)){
            if($clientProcess.HasExited -or [DateTime]::UtcNow -gt $until){throw "$phase world did not boot"}
            Start-Sleep -Milliseconds 250
        }
        if(!(Select-String -LiteralPath $script:outFile -SimpleMatch '1 enabled, 1 loaded, 0 problems' -Quiet)){throw 'Unexpected resolved mods.'}
        $socket=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
        $stream=$socket.GetStream();$stream.ReadTimeout=28000
        $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
        $null=Ask 'speed 0'
        $result=if($phase -eq 'warm'){Check-Warm $clientProcess}else{Check-Cold}
        try{$null=Ask 'quit' -AllowRefusal}catch{if(!$clientProcess.HasExited){throw}}
        if(!$clientProcess.WaitForExit(25000) -or $clientProcess.ExitCode -ne 0){throw "$phase process did not exit cleanly"}
        return $result
    }finally{
        if($socket){$socket.Dispose()}
        if(!$clientProcess.HasExited){Stop-Process -Id $clientProcess.Id}
    }
}
$save=Join-Path $slot 'quick.save'
try {
    $env:KENSHI_PATH=$game;$env:MEITOU_DATA_DIR=$profile
    $env:LEB052_LOOM_FED=$null;$env:LEB052_LOOM_EMPTY=$null
    $warm=Run-Phase warm
    $file=Get-Item -LiteralPath $save
    if($file.Length -le 0 -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw 'QA save is empty or redirected.'
    }
    $before=(Get-FileHash -LiteralPath $save).Hash
    $cold=Run-Phase cold
    if((Get-FileHash -LiteralPath $save).Hash -cne $before){throw 'Read-only cold run modified the exact save.'}
    @{warm=$warm;cold=$cold;fed=$env:LEB052_LOOM_FED;empty=$env:LEB052_LOOM_EMPTY;saveSha256=$before}|
        ConvertTo-Json|Set-Content -LiteralPath (Join-Path $run 'PASS.json') -Encoding utf8NoBOM
    "PASS warm and cold native offscreen loom: $run"
}finally{foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}}
