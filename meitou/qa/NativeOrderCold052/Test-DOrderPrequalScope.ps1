$ErrorActionPreference='Stop'
$env:TEMP=$PSScriptRoot;$env:TMP=$PSScriptRoot
$cs=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'DOrderPrequalScope.cs') -Raw
Add-Type -TypeDefinition ($cs.Replace('internal static class','public static class').Replace('internal static string? Check','public static string? Check')) -CompilerOptions /nullable:enable
$d='D:\Kenshi-LEB-Test'
$r="$d\Kenshi-OrderCold052-Run-20261229-123456789"
$plain=[Func[string,bool]]{param($q) $q -in @($d,$r,"$r\profile","$r\game")}
function Expect([bool]$ok,$opt,$profile,$game,$gate){
    if(([DOrderPrequalScope]::Check($opt,$profile,$game,$gate) -ceq $r) -ne $ok){
        throw "Unexpected acceptance for $opt $profile $game"
    }
}
Expect $true $d "$r\profile" "$r\game" $plain
Expect $false $null "$r\profile" "$r\game" $plain
Expect $false $d 'C:\Users\User\profile' "$r\game" $plain
Expect $false $d "$d\adjacent\profile" "$r\game" $plain
Expect $false $d "$r\profile" "$d\game" $plain
Expect $false $d "$r\profile" "$r\game" ([Func[string,bool]]{param($q) $q -ne "$r\game"})
'D prequalification scope denies unapproved, wrong, and aliased paths.'
