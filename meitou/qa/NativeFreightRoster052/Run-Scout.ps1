[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,[Parameter(Mandatory)][string]$Dotnet,
      [ValidateRange(35000,49000)][int]$Port=38442,
      [ValidateRange(1800,48000)][int]$SamplesThroughTick=36000,[switch]$LaunchApproved)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
if(!$LaunchApproved){throw 'Use only the exclusive isolated QA client slot.'}
if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Game/QA client slot occupied.'}
$tag=Get-Date -Format yyyyMMdd-HHmmssfff
$root=Join-Path $env:LOCALAPPDATA "Kenshi-FreightScout052-Run-$tag"
$game=Join-Path $root 'game';$profile=Join-Path $root 'profile';$runClient=Join-Path $root 'client'
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$source=(Resolve-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Kenshi-LEB-052-QA\qa052\game')).Path
New-Item -ItemType Directory -Path $game,$profile,$runClient,(Join-Path $game 'mods')|Out-Null
"QA root: $root"
foreach($name in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $source $name)
    $assetRoot=if($asset.LinkType){@($asset.Target)[0]}else{$asset.FullName}
    New-Item -ItemType Junction -Path (Join-Path $game $name) -Target $assetRoot|Out-Null
}
Get-ChildItem -LiteralPath $source -File|Where-Object Name -Match '^(?:kenshi(_x64\.exe|\.cfg)|currentVersion\.txt|resources\.cfg|settings\.cfg|steam_appid\.txt|controls\.cfg)$'|Copy-Item -Destination $game
Get-ChildItem -LiteralPath $client|Where-Object {
    (!$_.LinkType -or $_.LinkType -eq 'HardLink') -and (($_.PSIsContainer -and $_.Name -in @('Assets','locale','licenses')) -or (!$_.PSIsContainer -and $_.Name -match '\.(dll|exe|so|json|dat|bin)$'))
}|Copy-Item -Destination $runClient -Recurse
& (Join-Path $PSScriptRoot 'Build-Scout.ps1') -RunRoot $root -ClientDirectory $client -Dotnet $Dotnet
$config=Join-Path $root 'scout.mods.cfg'
if(!(Test-Path -LiteralPath $config -PathType Leaf)){throw 'Scout load order missing.'}
$old=@{};foreach($key in 'KENSHI_PATH','MEITOU_DATA_DIR','LEB052_SCOUT_MODE'){$old[$key]=[Environment]::GetEnvironmentVariable($key)}
$out=Join-Path $root 'stdout.txt';$err=Join-Path $root 'stderr.txt'
$proc=$null;$socket=$null
try {
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Game/QA client slot occupied.'}
    $env:KENSHI_PATH=$game;$env:MEITOU_DATA_DIR=$profile;$env:LEB052_SCOUT_MODE='LEB052-NATIVE-FREIGHT-SCOUT'
    $proc=Start-Process -FilePath (Join-Path $runClient 'MeitouClient.exe') -ArgumentList @('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f $config),'--new-game','"Гражданин Империи"','--control-port',"$Port",'--quit-after','240') -WorkingDirectory $profile -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
    try{$proc.PriorityClass='BelowNormal'}catch{}
    $until=[DateTime]::UtcNow.AddSeconds(115)
    while(!(Select-String -LiteralPath $out -Pattern 'no-gpu\s+world ready' -Quiet)){
        if($proc.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Scout world did not boot.'}
        Start-Sleep -Milliseconds 250
    }
    if(!(Select-String -LiteralPath $out -SimpleMatch '1 enabled, 1 loaded, 0 problems' -Quiet) -or
       !(Select-String -LiteralPath $out -SimpleMatch 'FREIGHT052_SCOUT armed readOnly=True' -Quiet)){throw 'Wrong mod list or QA guard failed.'}
    $socket=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$socket.GetStream();$stream.ReadTimeout=24000
    $writer=[IO.StreamWriter]::new($stream);$writer.AutoFlush=$true;$reader=[IO.StreamReader]::new($stream)
    $script:seq=0
    function Ask([string]$cmd){
        $id="scout"+(++$script:seq);$writer.WriteLine("$id $cmd")
        do{
            $line=$reader.ReadLine(); if(!$line){throw "No response: $cmd"}
            [IO.File]::AppendAllText((Join-Path $root 'control.jsonl'),$line+[Environment]::NewLine)
            $v=$line|ConvertFrom-Json
        }until($v.id -eq $id)
        if(!$v.ok){throw "Native command refused: $cmd"}
        return $v.data
    }
    $null=Ask 'speed 1'; Start-Sleep -Seconds 8; $null=Ask 'speed 0'
    $lastTick=0
    for($i=0;$i -lt 100 -and $lastTick -lt $SamplesThroughTick;$i++){
        if(Get-Process -Name kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Yielding to the user game.'}
        $v=Ask 'step 600';$lastTick=$v.tick
        if(Select-String -LiteralPath $out -Pattern 'FREIGHT052_SCOUT_LIVE ' -Quiet){break}
        Start-Sleep -Milliseconds 100
    }
    try{$null=Ask 'quit'}catch{if(!$proc.HasExited){throw}}
    if(!$proc.WaitForExit(25000) -or $proc.ExitCode -ne 0){throw 'Scout client did not quit cleanly.'}
    $summary=[ordered]@{
        LastTick=$lastTick
        Source=@(Select-String -LiteralPath $out -SimpleMatch 'FREIGHT052_SCOUT_SOURCE ').Count
        MapCandidates=@(Select-String -LiteralPath $out -SimpleMatch 'FREIGHT052_SCOUT_MAP ').Count
        LiveWitnesses=@(Select-String -LiteralPath $out -SimpleMatch 'FREIGHT052_SCOUT_LIVE ').Count
        deliveryProven=$false
    }
    $summary|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $root 'SCOUT.json') -Encoding utf8NoBOM
    $summary|ConvertTo-Json
} finally {
    if($socket){$socket.Dispose()}
    if($proc -and !$proc.HasExited){Stop-Process -Id $proc.Id}
    foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}
}
