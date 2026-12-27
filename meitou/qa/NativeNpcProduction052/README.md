# Meitou 0.52: native NPC mill qualification (QA only)

`Build-Package.ps1` compiles against the installed 0.52.0 SDK and writes only
a new `%LOCALAPPDATA%\Kenshi-NpcProduction052-Package-*` directory. It does not
start Meitou. Stage its `LEBNpcProduction052QA` directory as the sole package in
an isolated game shell (data/locale read-only; distinct mods directory), and
use the generated `mods.cfg`. Use a separate copied client. The normal game,
normal mods, ordinary saves and release DLL are not inputs to this fixture.

1. Create a fresh real directory
   `%LOCALAPPDATA%\Kenshi-NpcProduction052-Run-<id>\profile`. Set
   `MEITOU_DATA_DIR` to it, `KENSHI_PATH` to the isolated shell,
   and `LEB052_NPC_PRODUCTION=warm` in the launching process. No ordinary
   save may be open. Launch the copied Meitou 0.52.0 client with
   `--no-gpu --action-log off --mods-cfg "<staged mods.cfg>" --new-game
   "Гражданин Империи" --control-port <dedicated local port> --quit-after 320`.
   Confirm exactly one mod and the Sho-Battai native start.
2. Pause, let the new world settle briefly on speed 1, pause again. Advance
   bounded chunks (`step 500`/ `step 800`) until `NPCPROD052_ARM`, then until
   `NPCPROD052_END`. No manual operate, NPC teleport, purse edits, camera shift
   away from town, or replenishment. Expect within 42,000 ticks after assignment
   a native non-player operator with exact permanent job and nonzero work
   samples, two initial raw-stone units consumed and one building material in
   native output. A failed gate does not imply the city has no residents.
3. Only on positive warm result, record the `site` and lasting `worker` IDs
   from the log, run `quicksave Bridge-QA-NpcProduction052` and wait for
   this profile's `quick.save`. Quit that client. Change
   `LEB052_NPC_PRODUCTION=cold`, `LEB052_NPC_SITE=<site>`,
   `LEB052_NPC_ACTOR=<worker>`; start the same isolated client with
   `--load "<profile>\save\Bridge-QA-NpcProduction052"` instead of the
   new game, then step until the read-only cold result. Check that the exact
   city-owned machine, owner NPC, one native job row and native output one
   survive, without seeding or reappointment. A failure is an actual unknown.
4. Save only observations and sanitized documentation in version control.

The single completed processor and initial two rocks are debug fixture
staging. Production work and output after that are entirely native.
The selected existing worker is enrolled by the fixture, not hired by the
vanilla game. The observer never moves a worker, pays wages, advances progress,
creates output, or introduces more raw stock. This test does not qualify
autonomous provisioning, offscreen staffed jobs, layoffs, repeat shifts,
NPC finance, or release behavior.