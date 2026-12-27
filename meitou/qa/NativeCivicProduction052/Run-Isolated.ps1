[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,
      [Parameter(Mandatory)][string]$Dotnet,
      [Parameter(Mandatory)][string]$AutonomyPackage,
      [ValidateRange(35000,49000)][int]$Port=38445,
      [switch]$PostLoadFixture,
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
$run=Join-Path $env:LOCALAPPDATA "Kenshi-CivicProduction052-Run-$tag"
$package=Join-Path $env:LOCALAPPDATA "Kenshi-CivicProduction052-Package-$tag"
if(Test-Path -LiteralPath $run){throw 'Run directory is not virgin.'}
& (Join-Path $PSScriptRoot 'Build-Package.ps1') -ClientDirectory $client -Dotnet $Dotnet -NewPackageRoot $package
$game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$runClient=Join-Path $run 'client'
$slot=Join-Path $profile 'save\Bridge-QA-CivicProduction052'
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
Copy-Item -LiteralPath (Join-Path $package 'LEBCivicProduction052QA') -Destination (Join-Path $game 'mods') -Recurse
$original=(Resolve-Path -LiteralPath $AutonomyPackage).Path
if((Split-Path -Leaf $original) -ne 'LivingEconomyBridge'){throw 'Choose the fresh Autonomy LivingEconomyBridge package (not the surrounding package root).'}
$release=Join-Path $game 'mods\LivingEconomyBridge'
New-Item -ItemType Directory -Path $release|Out-Null
foreach($file in 'LivingEconomyBridge.mod','LivingEconomyBridge.Release052.dll','meitou.json'){
    Copy-Item -LiteralPath (Join-Path $original $file) -Destination $release
}
$config=Join-Path $run 'mods.cfg'
@('LivingEconomyBridge.mod','LEBCivicProduction052QA.mod')|Set-Content -LiteralPath $config -Encoding utf8NoBOM
$save=Join-Path $slot 'quick.save'
$old=@{}; foreach($key in 'KENSHI_PATH','MEITOU_DATA_DIR','LEB052_CIVIC_QA','LEB052_CIVIC_FED','LEB052_CIVIC_EMPTY','LEB052_CIVIC_POSTLOAD'){$old[$key]=[Environment]::GetEnvironmentVariable($key)}
$seq=0
function Ask([string]$cmd,[switch]$AllowRefusal){
    $id="civic"+(++$script:seq)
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
function Observe-Phase([string]$phase,$clientProcess){
    $null=Ask 'speed 0'
    $null=Ask 'speed 1'; Start-Sleep -Seconds 7; $null=Ask 'speed 0'
    $pattern=if($phase -eq 'seed'){'CIVICQA052_SEED_END (.+)'}else{'CIVICQA052_OBSERVE_END (.+)'}
    $step=if($phase -eq 'active'){500}else{180}
    $tries=if($phase -eq 'active'){115}else{70}
    $marker=$null
    for($i=0;$i -lt $tries -and !$marker;$i++){
        Advance $step
        $marker=Mark $pattern
        if($clientProcess.HasExited -and !$marker){break}
    }
    $line=if($marker){$marker.Matches[0].Groups[1].Value}else{''}
    if($line -cnotmatch '^pass=True '){throw "$(if($line){$line}else{"No bounded $phase result"})"}
    if($PostLoadFixture -and $phase -ne 'seed'){
        $fixture=Mark ('CIVICQA052_POSTLOAD pass=True mode='+$phase+' fed=([0-9A-Za-z.:-]+) empty=([0-9A-Za-z.:-]+) input=2/0 output=0/0 jobs=0/0 ')
        if(!$fixture){throw 'Post-load preparation was not witnessed.'}
        $fedNow=$fixture.Matches[0].Groups[1].Value;$emptyNow=$fixture.Matches[0].Groups[2].Value
        if($phase -eq 'control'){$env:LEB052_CIVIC_FED=$fedNow;$env:LEB052_CIVIC_EMPTY=$emptyNow}
        elseif($fedNow -cne $env:LEB052_CIVIC_FED -or $emptyNow -cne $env:LEB052_CIVIC_EMPTY){throw 'Different post-load station IDs in active world.'}
    }
    if($phase -eq 'seed'){
        $seed='^pass=True town=155-rebirth-INGAME fed=([0-9A-Za-z.:-]+) empty=([0-9A-Za-z.:-]+) .* input=2/0 output=0/0 jobs=0/0 .*noAssignment=True '
        if(Test-Path -LiteralPath $slot){throw 'Non-virgin seed.'}
        if($PostLoadFixture){
            if($line -cnotmatch '^pass=True town=155-rebirth-INGAME .* sites=0 input=0 noAssignment=True postLoadFixture=True '){throw 'Invalid post-load empty seed.'}
        }else{
            if($line -cnotmatch $seed){throw 'Invalid loaded-station seed.'}
            $env:LEB052_CIVIC_FED=$Matches[1];$env:LEB052_CIVIC_EMPTY=$Matches[2]
        }
        $null=Ask 'quicksave Bridge-QA-CivicProduction052'
        $wall=[DateTime]::UtcNow.AddSeconds(35)
        while(!(Test-Path -LiteralPath $save -PathType Leaf)){
            if($clientProcess.HasExited -or [DateTime]::UtcNow -gt $wall){throw 'Native QA save did not appear.'}
            Start-Sleep -Milliseconds 250
        }
    }elseif($phase -eq 'control'){
        if($line -cnotmatch '^pass=True mode=control .* input=2/0 output=0/0 jobs=0/0 eligibleObserved=True writes=False' -or
           (Mark 'LEB052 civic production QA: exact scope armed')){
            throw 'Cold disabled control failed to preserve the same virgin physical state.'
        }
    }else{
        $nativeId=[regex]::Escape($env:LEB052_CIVIC_FED)
        $assignment=@(Select-String -LiteralPath $script:outFile -Pattern ('LEB052 civic production QA: native job assigned in town=155-rebirth-INGAME; station='+$nativeId+'; worker=([0-9.]+); tick=[0-9]+'))
        if(!(Mark 'LEB052 civic production QA: exact scope armed') -or $assignment.Count -ne 1 -or
           $line -cnotmatch ('\bworker='+[regex]::Escape($assignment[0].Matches[0].Groups[1].Value)+'\b') -or
           $line -cnotmatch '^pass=True mode=active .* jobs=1/0 input=.* output=1/0 workSamples=[1-9][0-9]* noDuplicateTicks=[0-9]+ writes=False'){
            throw 'Native job attribution or active physical/no-duplicate evidence failed.'
        }
    }
    return $line
}
function Run-Phase([string]$phase){
    CheckSlot
    $env:LEB052_CIVIC_QA=$phase
    $script:outFile=Join-Path $run "$phase.out.txt"
    $err=Join-Path $run "$phase.err.txt"
    $args=@('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f $config),'--control-port',"$Port",'--quit-after','340')
    if($phase -eq 'seed'){$args+=@('--new-game','"Гражданин Империи"')}else{$args+=@('--load',('"{0}"' -f $slot))}
    $clientProcess=Start-Process -FilePath (Join-Path $runClient 'MeitouClient.exe') -ArgumentList $args -WorkingDirectory $profile -WindowStyle Hidden -RedirectStandardOutput $script:outFile -RedirectStandardError $err -PassThru
    $socket=$null
    try {
        try{$clientProcess.PriorityClass='BelowNormal'}catch{}
        $until=[DateTime]::UtcNow.AddSeconds(115)
        while(!(Select-String -LiteralPath $script:outFile -Pattern 'no-gpu\s+world ready' -Quiet)){
            if($clientProcess.HasExited -or [DateTime]::UtcNow -gt $until){throw "$phase world did not boot"}
            Start-Sleep -Milliseconds 250
        }
        if(!(Select-String -LiteralPath $script:outFile -SimpleMatch '2 enabled, 2 loaded, 0 problems' -Quiet)){throw 'Unexpected resolved mods.'}
        $socket=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
        $stream=$socket.GetStream();$stream.ReadTimeout=28000
        $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
        $result=Observe-Phase $phase $clientProcess
        try{$null=Ask 'quit' -AllowRefusal}catch{if(!$clientProcess.HasExited){throw}}
        if(!$clientProcess.WaitForExit(25000) -or $clientProcess.ExitCode -ne 0){throw "$phase process did not exit cleanly"}
        return $result
    }finally{
        if($socket){$socket.Dispose()}
        if(!$clientProcess.HasExited){Stop-Process -Id $clientProcess.Id}
    }
}
try {
    $env:KENSHI_PATH=$game;$env:MEITOU_DATA_DIR=$profile
    $env:LEB052_CIVIC_POSTLOAD=if($PostLoadFixture){'fixture'}else{$null}
    $env:LEB052_CIVIC_FED=$null;$env:LEB052_CIVIC_EMPTY=$null
    $activation=Join-Path $release 'civic-production052.json'
    if(Test-Path -LiteralPath $activation){throw 'Unexpected active system in seed/control.'}
    $seed=Run-Phase seed
    $before=(Get-FileHash -LiteralPath $save).Hash
    $control=Run-Phase control
    if((Get-FileHash -LiteralPath $save).Hash -cne $before){throw 'Disabled control did not preserve the exact seed.'}
    @{Enabled=$true;SaveFolder=$slot;Towns=@('155-rebirth-INGAME')} | ConvertTo-Json |
        Set-Content -LiteralPath $activation -Encoding utf8NoBOM
    $active=Run-Phase active
    if((Get-FileHash -LiteralPath $save).Hash -cne $before){throw 'Active test modified its exact input seed on disk.'}
    @{seed=$seed;control=$control;active=$active;fed=$env:LEB052_CIVIC_FED;empty=$env:LEB052_CIVIC_EMPTY;seedSha256=$before}|
        ConvertTo-Json|Set-Content -LiteralPath (Join-Path $run 'PASS.json') -Encoding utf8NoBOM
    "PASS virgin, disabled-control and active native civic staffing qualification: $run"
}finally{foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}}
