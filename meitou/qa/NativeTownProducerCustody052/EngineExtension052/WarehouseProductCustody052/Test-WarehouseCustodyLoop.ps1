$ErrorActionPreference='Stop';. (Join-Path $PSScriptRoot 'WarehouseCustodyEvidence.ps1')
$path=Join-Path 'D:\Kenshi-LEB-Test' ('WarehouseCustodyLoopMock-'+[Guid]::NewGuid().ToString('N')+'.txt')
try{
    foreach($pass in $true,$false){
        [IO.File]::WriteAllText($path,"WAREHOUSE_CUSTODY052 BEGIN {`"Tick`":1000}`n");$script:calls=[Collections.Generic.List[string]]::new()
        $done=Invoke-WarehouseCustodyLoop -LogPath $path -RouteCut 1001 -WallSeconds 3 -Ask {param($cmd);$script:calls.Add($cmd);if($cmd -ceq 'step 1'){[IO.File]::AppendAllText($path,"WAREHOUSE_CUSTODY052 END {`"Tick`":1001,`"pass`":"+$pass.ToString().ToLowerInvariant()+"}`n")};@{tick=1002L;paused=$true}}
        if($done.pass -ne $pass -or ($script:calls -join ',') -cne 'step 1,observe --radius 1800'){throw 'Physical custody native terminal issued extra step'}
    }
    foreach($bad in 'WAREHOUSE_CUSTODY052 UNEXPECTED {"Tick":1000}','WAREHOUSE_CUSTODY052 BEGIN {"Tick":1001}','WAREHOUSE_CUSTODY052 BEGIN {"Tick":1000'){
        [IO.File]::WriteAllText($path,$bad+"`n");$denied=$false;try{Invoke-WarehouseCustodyLoop -LogPath $path -RouteCut 1001 -WallSeconds 3 -Ask {throw 'No native action allowed'}|Out-Null}catch{$denied=$_.Exception.Message -cne 'No native action allowed'};if(!$denied){throw 'Invalid native prefix advanced physical custody phase'}
    }
}finally{Remove-Item -LiteralPath $path -Force}
'PASS physical custody phase cursor native one-step boundary and strict invalid-prefix refusal mocks'
