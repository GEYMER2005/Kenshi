# Native paid-wheat flour observer, Meitou 0.52 (QA only)

This is the read-only counterpart to the separate paid-wheat input adapter.
It does not place, fund, supply, move, assign, modify settings, write a save,
or perform work. Build output/CLI state can stay on D; installed 0.52
references are read-only metadata. Do not mount in normal play.

```powershell
$state='D:\Kenshi-LEB-Test\FlourObserverWorktree\.isolated-tools'
$env:DOTNET_CLI_HOME=$state; $env:NUGET_PACKAGES="$state\packages"
$env:TEMP=$state; $env:TMP=$state; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$sdk=(Get-ChildItem "$env:USERPROFILE\Documents\ChatGPT\*\.tools\dotnet11\dotnet.exe"|Select-Object -First 1).FullName
& $sdk build ./meitou/qa/NativeFlourObserver052/NativeFlourObserver052.csproj -c Release -p:MeitouClientDirectory="$env:LOCALAPPDATA\Meitou\versions\0.52.0"
```

- Stage built DLL and local `meitou.json` in the independent D game lab only.
  Load **from the first tick** of the adapter's copied
  `D:\Kenshi-LEB-Test\Flour052-Run-*/profile/save/Bridge-QA-FlourInput052`.
  `MEITOU_DATA_DIR` must be that profile. Set exact
  `LEB052_FLOUR_INPUT_FED` / `LEB052_FLOUR_INPUT_EMPTY` to the adapter's
  already saved station IDs. Pair must be distinct, same native city owner
  and active/loaded zone, natively powered (zero electrical demand), exact
  outdoor manual grain recipe and both initially empty/unassigned.
- Run two processes from the same unmodified pretrade seed in separate QA
  profiles. Set `LEB052_FLOUR_OBSERVE=control` with civic production absent
  or explicitly disabled, then `active` with the actual independent
  Autonomy DLL's `civic-production052.json` enabled for the exact copied
  save and Sho-Battai. Do not order or force anybody to work. A runner must
  verify the loaded module list and join the actual Autonomy assignment log
  to `FLOUR_OBS052_ASSIGN` by exact town, site and actor. The observer
  configuration alone does not establish who posted the native job.
- Require the independent adapter's actual paid-purchase and transfer
  receipt for **both** processes, exact Fed site and new real 10 wheat
  prework frame `FLOUR_OBS052_INPUT`. A partial input raced by assignment or
  a missed clean input frame refuses rather than attributing production.
  The observer does not itself attest purchase/cats; never count a marker
  from some other run.
- Disabled control requires zero jobs/operators/output, unchanged ten
  input and an actually eligible native civilian witnessed in the bounded
  18,000-tick window. Active requires one exclusive genuine native
  `Job/OperateMachinery` on the same actor/site over multiple frames,
  true flour 1 with exhausted input, virgin twin unchanged, and 1,800
  ticks without duplicate. Stop at `FLOUR_OBS052_END`. Preserve the same
  source save unused after loading; no cold output persistence claimed.
- An absent/recreated dynamic mill, disabled loading geometry, failure to
  purchase ten, no accepted native input, or missed interval are blockers,
  not permission to override ownership, seed goods or use the base game.
  A positive paired result proves actual paid-in wheat to native flour
  plus automatic civic assignment; procurement itself remains a separately
  prepared player trade, not autonomous NPC procurement.
