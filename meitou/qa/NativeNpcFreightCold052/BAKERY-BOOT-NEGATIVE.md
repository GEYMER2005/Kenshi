# Bakery 044727338: cold boot not reached (D-only QA)

Existing watched directory:
D:\Kenshi-LEB-Test\NpcFreightCold052-Run-20261229-044727338-bakery.

- RESULT SHA CD5514DA44AB0CCC582EB8052D3AF8CF780688C99CA57148E3C4715AF956304F:
  status boot-failed, error bakery world did not boot, cleanNativeExit=false.
- stdout SHA C971AB1C6AF161D1A2AF2F935C59E1E437BAF8936606C97CFF3282E8C3F33491;
  stderr SHA 2E650ED52390AC2AA9613C2008D47CD1D5ACC1A2726E26A4459108B179E6EF8B.
  No control.jsonl. Native console never reached runner's ready/connect branch.
- Log: native heightmap repair 103.1 s, terrain initialization 121556 ms,
  world loaded in 141341 ms, home registration 36241 ms. One code mod/API11
  loaded; exact disk projection and same native save intake (1 player, 1
  roaming, 34 town and 3 wild). Last binding attempt tick 0 unresolved; only
  stderr soft timeout says player navmesh not ready after 15s. No native mesh
  witness, READY, market gate, door or route result. Run-Annex.ps1 never
  attaches the control socket before native "no-gpu world ready"; lacking
  it is not evidence that the game opened a port and the runner missed it.
- Original and copied quick.save still independently hash
  6F8B9E106DA372524DC5C37CB2FAD5A7ACE7D8B64C3B98088944AAFD0B648DB3.
  Prior archive pin for 45-file tree:
  6E15B87B15C9A9A5DF739A797EB2B43B00CC5983204FE1CA1789168ADCB8E736.
  Neither this run nor comparison grants entry, movement or route acceptance.

## Cache disposition and material next step

No profile/navmesh directory or native 43.11.nav exists in this exact
scene. Neither clean-exit proof nor own nav tiles exist; the one-shot
known-clean nav replay contract cannot admit it. No previous V3/other shell
navmesh may be imported. The second bakery directory 044634494 is
PrepareOnly, not a native prime. The exact boot attempt did produce
profile/terrain/heightmap-repair-c3691987b033b23e.bin (17136 bytes,
SHA 994EE0B62CD1794598162D4B1B7F1BE354168D8CB32FEEA23922631423766C72).
Identical terrain payload appears in clean D watch and paid-flour profiles,
but under distinct engine cache names. This is native terrain preprocessing,
not a nav tile or readiness proof. Do not copy/rename a foreign cache or
designate this unclean profile an authorized replay.

Smallest distinct future runtime test is a dedicated uncontended D slot after
the ordinary game is voluntarily idle/closed, with unchanged permitted
Idle/two CPU limits. Known exact vanilla 43.11 watch cold boot had heightmap
repair 17.3 s (rather than 103.1 s), world load 25.2 s, and reached control
and actual carrier in an isolated run; this is evidence of a feasible
environment, not proof why the bakery startup did not complete. Use actual
process utilization and stage/native ready, not repeated 360 s timeouts or
increasing limits while the user is playing. If justified as a separate
engineering experiment, the identical own terrain-repair bytes can at most
be an in-place native read-back on a separately screened restart with
pre/post original hashes and distinct receipts; do not lower or bypass
engine guards and do not call it a cached nav replay. No launcher or game
was invoked by this inspection.
