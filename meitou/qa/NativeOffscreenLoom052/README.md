# Offscreen native automatic loom, Meitou 0.52.0 (QA only)

Paired port of .36 `NativeConsumingAutomationLiveQa.cs` /
`NativeConsumingAutomationColdQa.cs`. Compiles separately; never include this
package in the release build or the user's mod list.

## Automated isolated runner

From this directory, when the exclusive QA slot is free:

    ./Run-Isolated.ps1 -ClientDirectory <0.52.0> -Dotnet <.NET 11 SDK executable> -LaunchApproved -Port 38443

Builds and copies the one probe, starts a new vanilla profile, moves only its one
selected observer, waits for warm and cold witnesses, and saves only the exact
new QA slot after warm PASS. The observer positions are re-read from native
snapshots after each teleport and after reload. Results, native logs and
responses stay in the run folder. PASS.json is written only on both positive
proofs and an unchanged save hash through the cold run. This wrapper has been
syntax-checked; its runtime has not been exercised by the author.

## Setup

- Run PowerShell 7 `Build-Package.ps1 -ClientDirectory <0.52.0> -Dotnet <.NET 11
  SDK executable> -NewPackageRoot <new %LOCALAPPDATA%\Kenshi-OffscreenLoom052-Package-*>`.
  Copy only `LEBOffscreenLoom052QA` to an isolated game shell's own mods directory;
  use the generated `mods.cfg`. Keep vanilla `data` and `locale` read-only and use
  a dedicated copy of the Meitou client. Never run in the user's game process.
- Create a real non-junction `%LOCALAPPDATA%\Kenshi-OffscreenLoom052-Run-<id>\profile`.
  Launch only when the isolated QA slot is free. Set `KENSHI_PATH` to that game shell,
  `MEITOU_DATA_DIR` to that exact new profile, and `LEB052_LOOM_PHASE=warm`.
  Start a fresh vanilla game (prefer default Wanderer, one selected player on open
  ground) using options `--no-gpu --action-log off --mods-cfg "<staged mods.cfg>"
  --new-game --control-port <dedicated local port> --quit-after 320`.
  Confirm one loaded mod and zero problems.

## Live proof

1. Step to observe `OFFAUTO052_READY`. Setup places two exact vanilla automatic
   looms `62379-rebirth.mod` in the same active zone, plus a native wind generator.
   It creates precisely three hemp `1965-gamedata.base` in the observer's empty
   test input bag (explicit fixture staging); the observer then uses the native
   `PutInMachine` transfer to one loom. The other machine remains untouched.
   A positive fixture requires the bag to be empty and at least 2.5 traceable units
   in the native machine, with both outputs still zero. This does not prove a
   supply chain or autonomous construction.
2. As soon as ready is logged, move **every** test player far away by the QA
   transport, e.g. native console `tp Адмаг` and matching camera focus for a Hub
   origin. Confirm there is no observer left near the source. Continue simulation
   steps; moving the camera alone is not evidence. The test stops unless the
   actual source zone's `ActiveZones`, `LoadedZones` and `RequestedZones` all
   become false and stay false for both machines, with native offscreen
   production enabled, both machines powered and operator count zero.
3. At `OFFAUTO052_FULLY_FAR`, both outputs must be zero and the fed loom must
   retain identifiable unspent input. The first output must appear after this
   checkpoint. Continue until `OFFAUTO052_END pass=True`: cloth
   `584-gamedata.base` 0→1 with the fed input exhausted, empty twin still 0 for
   3100+ ticks after the first output. No mod code produces the output, advances
   production progress, or replenishes inputs.
4. Only after warm PASS, retain exact `fed` and `empty` site IDs from the marker
   and return the observer to the logged `returnX`, `returnZ` if needed to
   initialize the source area on cold start. Step and verify the actual player
   coordinate before saving. Save to the new slot
   `Bridge-QA-OffscreenLoom052`, wait for `quick.save`, then quit the QA client.
5. Cold: change `LEB052_LOOM_PHASE=cold`,
   `LEB052_LOOM_FED=<fed>`, `LEB052_LOOM_EMPTY=<empty>`; cold launch the same
   isolated client with `--load "<profile>\save\Bridge-QA-OffscreenLoom052"`
   instead of `--new-game`. Step until cold result. Cold probe is read-only,
   requires exact native machine IDs, owner, output and item, and independently
   checks the save's `InventoryState` `out` section. `pass=True` means fed one
   and empty zero both on disk and in the native runtime, with both inputs empty.

Failing ground, wind, identities, or load observations disqualify that trial
rather than induce a fake pass. This is native *unattended* production; it does not
prove offscreen staffed jobs, NPC supply delivery, trade, or a full release.
