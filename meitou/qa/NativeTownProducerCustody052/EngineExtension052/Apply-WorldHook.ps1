param([Parameter(Mandatory)][string]$Copy)
$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test'
$Copy=[IO.Path]::GetFullPath($Copy)
if((Split-Path -Parent $Copy) -ine $root -or (Split-Path -Leaf $Copy) -cnotmatch '^DryNativeEngine052Build-[0-9]{8}-[0-9]{9}$'){
    throw 'Only the generated D offline build copy is permitted.'
}
foreach($p in $root,$Copy,(Join-Path $Copy 'src'),(Join-Path $Copy 'src\Meitou.Simulation')){
    if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected offline copy: $p"}
}
$world=Join-Path $Copy 'src\Meitou.Simulation\World.cs'
if((Get-Item -LiteralPath $world -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
   (Get-FileHash -LiteralPath $world).Hash -cne '1124D02932F4C5475B6591061F19F73707D2F00616E671DC71F58710A5E3DDB9'){
    throw 'Exact unmodified .52 World.cs in D copy required.'
}
$old=[IO.File]::ReadAllText($world)
$commit='        table.Phase = TablePhase.SlowWorld;'
$dispose='        // a stats object kept past the world'
foreach($cut in $commit,$dispose){
    if([regex]::Matches($old,[regex]::Escape($cut)).Count -ne 1){throw 'Ambiguous engine splice.'}
}
$line=if($old.Contains("`r`n")){"`r`n"}else{"`n"}
$new=$old.Replace($commit,(@('#if MEITOU_DRY_QA','        ApplyDryQaOptionalCommit();','#endif',$commit)-join $line))
$new=$new.Replace($dispose,(@('#if MEITOU_DRY_QA','        DisposeDryQaOptionalHost();','#endif','',$dispose)-join $line))
$tickHead='    public void RunTick(bool publish = true, bool views = true)'+$line+'    {'+$line
if([regex]::Matches($old,[regex]::Escape($tickHead)).Count -ne 1){throw 'Ambiguous RunTick cut.'}
$new=$new.Replace($tickHead,($tickHead+(@('#if MEITOU_DRY_QA','        if (DryQaBlocksNextTick()) return;','#endif','')-join $line)))
foreach($faultCut in '        AfterPhase?.Invoke(this, "commit");','        FinishTick(table, prof, publish, views);'){
    if([regex]::Matches($old,[regex]::Escape($faultCut)).Count -ne 1){throw 'Ambiguous invalid-receipt tick cut.'}
    $new=$new.Replace($faultCut,(@('#if MEITOU_DRY_QA','        if (DryQaFaultBlocksRemainder()) return;','#endif',$faultCut)-join $line))
}
[IO.File]::WriteAllText($world,$new,[Text.UTF8Encoding]::new($false))
