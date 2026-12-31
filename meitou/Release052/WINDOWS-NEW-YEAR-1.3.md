# New Year QA 1.3 — single-pass candidate census and strict marker diagnosis

The existing opt-in generic discovery scanned the entire native squad membership list once per local worker. This change first fixes the local roster bound, then scans native membership once and keeps only potentially eligible actor identities. Duplicate counts saturate at two; a truncated global census cannot prove uniqueness. The 262144 visit ceiling denies rather than returning an incomplete authorization. Separate indexed endpoint/actor counts preserve old cross-role conflict rejection exactly. No new actor enrolment, native writes or task delegation.

Windows source test (real stock SDK, actual base and private authored FCS read-only plus detached synthetic stress):
UTC: 2026-12-31T20:36:18.0528381+00:00

Actual FCS: buildings=287, passive output candidates=72, classes=farm,mine,processor, eligible distinct recipe edges=223, SKUs=13
Actual vanilla authored packages=219, nonurgent fill role rows=0, nonurgent storage role rows=0
Stock chooser actual mappings: native FillMachine=None, OperateStorage=None (declarations are not dispatch).
Bounded census: 16387 native identity visits vs 4227846 old repeated comparisons; 1000 equivalence batches elapsedMs=818 (not game FPS)
PASS 52 native SDK/catalog/role/identity/chooser checks; no game launch or production/haul claim.

All three release variants rebuilt again, zero errors and warnings. The test compares old vs new behavior across 1000 seeded candidate batches; it does not prove live FPS.

## Native route diagnostic
The previous active two-lot warehouse test blocked after one real delivery. Added only serial read-only diagnostics: native marker/floor, snap, actual distance, prospective native contact, spacing, and building-center distinction. The original refusal and physical guards are unchanged. Offline engine compile and opt-in canary: 121 native-source checks, zero build errors/warnings; selected no-claim canary emits expected refusal diagnostics. A sealed D-only control/active live pair is underway. No fix or live positive yet; 0/30 unified Windows acceptance.