$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test'
$a=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-PaidCargoCut.ps1'),[ref]$null,[ref]$null)
. ([scriptblock]::Create($a.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Cmd'},$true).Extent.Text))
$LaunchApproved=$true;$PrepareOnly=$false;$dLabLease='offline';$script:tcp='offline'
$script:cut=$null;$script:saved=$false;$script:seq=0;$cutSlot='Bridge-QA-PaidCargo052-Cold'
$script:current=@{Name='cargo-warm';Profile=(Join-Path $root 'never-created-profile')}
$script:writer=[IO.StringWriter]::new()
$script:reader=[IO.StringReader]::new('{"id":"flour-1","ok":true}')
$utf=[Text.UTF8Encoding]::new($false)
$script:responses=Join-Path $root ('PaidCargoCut052-Offline-'+[Guid]::NewGuid()+'.jsonl')
function Reject([scriptblock]$x,[string]$m){try{&$x}catch{if($_.Exception.Message -like "$m*"){return};throw};throw 'unexpected command accepted'}
try{
    $save="quicksave $cutSlot"
    Reject {Cmd $save} 'No virgin witnessed cargo'
    if($script:writer.ToString()){throw 'Unauthorized pre-witness write'}
    $script:cut=@{units=2}
    Reject {Cmd 'order move 1 1'} 'Movement forbidden'
    $null=Cmd $save
    if($script:writer.ToString().Trim() -cne "flour-1 $save"){throw 'Wrong native Save As command'}
    Reject {Cmd $save} 'No virgin witnessed cargo'
    $script:current.Name='cargo-cold'
    Reject {Cmd $save} 'Cold commands are read-only'
    Reject {Cmd 'order move 1 1'} 'Cold commands are read-only'
    $PrepareOnly=$true
    Reject {Cmd 'speed 0'} 'No authorized native child'
    'PASS: actual runner command gate, save blocked before witness, precisely one native Save As after witness, cold writes refused'
}finally{
    if(Test-Path -LiteralPath $script:responses){Remove-Item -LiteralPath $script:responses}
}
