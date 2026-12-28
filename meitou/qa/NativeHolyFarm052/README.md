# Native Holy Farm observer for Meitou 0.52.0

A bounded QA-only observer. Does not create, hydrate, move, assign, feed,
irrigate, save, change weather or time, or mutate any engine inventory. No
client run or observed worker is claimed by this package build.

## Exact native candidate

Four base DB files only: gamedata.base, Newwworld.mod, Dialogue.mod,
rebirth.mod. Authored TownPlacement record: Holy Farm, 7-Newwworld-INGAME,
town record 18024-Newwworld.mod, Holy Nation 1083-gamedata.base, center XZ
(-36079.906,-30346.535). The three actual intact Wheat Farm S layout entries
are 24.25:2742-Newwworld-INGAME (-36209.316,-29984.549), 24.25:2745
(-36326.484,-29869.574), and 24.25:2748 (-36440.48,-29764.658), all with
suffix -Newwworld-INGAME. Model 40548-small_changes_otto.mod. The observer
admits only their exact native townwork: keys, reports nearby same-model
aliases separately, and does not access or credit them. Authored well
24.25:2948-Newwworld-INGAME, model 1921-gamedata.base, XZ
(-36031.113,-30444.201), exact same owner. No evidence yet that the well
outputs or water reaches the fields.

Native town residents, not faction guesses: local squad templates
43928-rebirth.mod (farm village barracks) and 43930-rebirth.mod (farm village
residential) reference Holy Farmer 43929-rebirth.mod (7–10 in squad links)
and AI package 42198-rebirth.mod (working mines and farms). Native leader
goal 5261-gamedata.base is task enum 189 AutoLabouringMines, available 0–24;
the separate 43932-rebirth.mod enum 190 is AutoLabouringMinesPretend and
does not qualify as work. Package inherits 14461-rebirth.mod's night
scheduling: leader sleep 23–08, first squad sleep 22–10, squad2 sleep
10–22. Aim to observe active non-player operators during local 08–20,
preferably 10–18; actual native behaviour, not the clock alone, qualifies.

Wheat data 40545-small_changes_otto.mod: 25 plants, authored growth 22,
harvest 48, consumption rate 2, drought multiplier 0, fertility multipliers
green 1 / arid 0.5 / swamp 0. Functionality 1912-gamedata.base consumes
Water 1914-gamedata.base and produces Wheatstraw 1913-gamedata.base. The raw
water row's values 10/200 are not a claim about actual inventory uptake.
Inspect live crop match, power, phase, wetness, input count/level and
machine output blocking. A dry, resource-starved, hungry, sleeping or
contested worker is diagnostically distinct from a working operator.
Water/power, food and rain must arrive natively, not from QA commands.
Growth or Harvest status alone is not produced inventory.

## Isolated run and approach

* Build with .NET 11: dotnet build NativeHolyFarm052.csproj -c Release
  -p:MeitouClientDirectory=<0.52.0>. Stage only LebHolyFarmQa052.dll and the
  supplied meitou.json with one empty LebHolyFarmQa052.mod marker in the
  isolated game; use an explicit single-mod mods.cfg.
* Set MEITOU_DATA_DIR to a non-reparse LocalAppData direct child
  Kenshi-HolyFarm052-Run-<unique>\profile. Set LEB052_HOLY_FARM_MODE=fresh and
  start clean 0.52.0 with --new-game "Гражданин Святой Нации"; the known
  runtime launch point was Bad Teeth (-33385,-19953), about 10.74k from
  this farm. Mode copy allows only exact existing
  profile\save\Bridge-QA-HolyFarm052 with an unchanged copied save.
* The observer starts when the real player is within 1.5k of the exact
  Holy Farm. Normal route: walk from Bad Teeth toward XZ (-36360,-30060),
  a spectator point near the wheat but outside the middle of the field.
  In a separated QA scene, operator may move only the player observer
  (for example control command tp -36360 -30060, followed by step and
  observe to attest the actual position). The observer never moves a
  character. Fresh headless relocation may fail to materialize native
  town squads; verify active/loaded and roster or stop inconclusive. In a
  subsequent approved copied QA load, use the same physical spectator
  location. Do not fast-forward or change time by bypassing native systems.
* Inspect LEB_HOLY_FARM052 field/sources rows. They sample every 300 native
  ticks for up to 300 nearby observations (through the following native morning). A HARVEST_WITNESS requires
  exact native field identity and the same machine instance in two samples,
  same real awake actor with exact native WorkOperate and WorkActive at both
  ends (explicit pretend task excluded), positive native operator count,
  increasing native harvested count and physical wheat output. Start with
  zero, or document the initial nonzero inventory and require the separate
  increment. This is native loaded harvest in a bounded interval, not
  automated irrigation logistics, offscreen production or cold durability.
* Negative comparators: Swamp Village 55-Newwworld-INGAME previously
  showed growth/Harvest with zero proven labor or output at
  townwork:18.39:717-rebirth-INGAME. A town/field absent from the active
  registry, a worker targeting a different field or merely a WorkPost,
  AutoLabouringMinesPretend, missing true hydrated/powered output, or
  indefinitely unchanged inventory is not a pass. Inspect separate water
  and role evidence; do not stage actors or inputs to rescue this proof.

On the project's established isolated Windows shell, `Run-Isolated.ps1
-ClientDirectory <0.52.0> -IsolatedSourceGame <qa052/game> -Dotnet <.NET 11>
-LaunchApproved` automates the fresh observer-only run. It refuses to open
a second game, verifies the exact player position after the QA-only move,
issues only native bounded steps, and does not save. `-PrepareOnly` builds
and stages without a client. `OBSERVATION.json` reporting zero harvest is
not success.

### Optional cold archive check (no offline production claim)

The normal fresh runner stays read-only and never saves. In a separate
exclusive run, only after an exact native `HARVEST_WITNESS`, pause before any
more steps, record the **latest actual** units at the central field
`24.25:2745-Newwworld-INGAME` (not necessarily the quantity in the first
witness), confirm the observer is still near the farm, and use the native
`quicksave Bridge-QA-HolyFarm052` only in this QA profile. Do not copy items
or change farms. Wait for the new native save, then quit cleanly. Hash the
native slot files you intend to verify before and after the read-only run.

Using the same isolated client/shell/profile and only this rebuilt mod, start
a separate process with `--load "<profile>\save\Bridge-QA-HolyFarm052"`,
`LEB052_HOLY_FARM_MODE=cold-archive`, and
`LEB052_HOLY_FARM_EXPECTED_WHEAT=<exact pre-save integer>`. Advance only
enough for the exact native field to load. Require
`HOLY_FARM052_COLD_END pass=True`: an independently read native inventory
out section bound to a single exact authored field instance and the first
exact live machine both match the pre-save count of Wheatstraw. No seeding,
mover, archive restorer, native save write, migration, or retries. Archive
reader accepts only the unique authored base ID or its exact zone-qualified
ID under zone 24.25, expected native model and XZ, linked inventory state,
and wheat in its native `out` section. Missing layout/links, unsupported
serialization, ambiguity or count divergence remain negative results;
this is not evidence that no other native serialization route exists.

A later offscreen production test must be independent of this persistence
test. Known automatic loom evidence is unattended only; do not infer a
staffed TownWork route. If a native read-only farm witness is retained after
observer departure, require actual distance and source Active/Loaded/Requested
all false, record same exact output baseline at the offscreen transition and
observe a native increment while absent, not after returning. An unresolved
or absent live machine is unknown, not zero output and not permission to
rehydrate. This phase tests no labor compensation or wheat delivery.
