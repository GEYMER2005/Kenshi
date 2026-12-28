# Native shift observer, Meitou 0.52 (QA only)

Build only:

```powershell
$sdk=(Get-ChildItem "$env:USERPROFILE\Documents\ChatGPT\*\.tools\dotnet11\dotnet.exe"|Select-Object -First 1).FullName
& $sdk build ./meitou/qa/NativeShiftObserver052/NativeShiftObserver052.csproj -p:MeitouClientDirectory="$env:LOCALAPPDATA\Meitou\versions\0.52.0"
```

Stage the build DLL plus this directory's `meitou.json` as the sole QA mod in a
separate copied client and game shell. Copy ONLY an already-authorized native
test slot's complete files into a newly owned
`%LOCALAPPDATA%\Kenshi-NativeShift052-Run-<id>\profile\save\Bridge-QA-NativeShift052`.
Keep the source and ordinary profiles untouched. The launch must specify
`--load "<full copied slot>"`; set `MEITOU_DATA_DIR` to that profile and
`LEB052_SHIFT=observe`, `LEB052_SHIFT_SITE` to the exact native site ID,
and `LEB052_SHIFT_WORKER` to the exact native unsigned-decimal lasting ID
(not a runtime slot, never parsed as a float). No game launch from this package.

Only one exact native Sho-Battai stone processor and an independently
pre-enrolled, distinct real NPC worker are eligible. No automatic enrollment.
Require one permanent site claim across live and archived workers, stable same
live machine reference, active zones, and no continuity breaks within the
witnessed sequence. Positive requires two consecutive native asleep samples,
then awake, then exclusive actual native Job/OperateMachinery, output initially
zero, one native product and observed consumption of raw input. Confirmation is
conservative: if work stops before a qualifying output sample it refuses
rather than attributing queued or incidental output. Up to 240,000 ticks from
Ready. END reports furthest partial stage 0–4 and discontinuities; handoff is
unobserved and wage is not attempted. No save callbacks or write, inventory
operations, construction, spawn, commands, movement, assignment, or payment.

Existing historical fixture is a negative cold control, NOT a new-cycle seed:
the 0.52 NPC production run 20261228-024941988 / Bridge-QA-NpcProduction052
logged exact site `1-zone43.11-INGAME` and worker `6479644643523821569`.
Its warm run went from raw=2/output=0 to native output=1; cold logged raw=0,
native output=0, diskOutput=1. The copied cold fixture should not qualify as a
fresh shift. An independent positive needs a separately verified **pre-cycle**
native slot with an exact existing job, native live input, zero product and a
worker who can actually sleep then work. No such cold slot was found in the
checked artifacts. Neither repair nor reseeding is done by this observer.
The operational result is not yet verified by a run.
