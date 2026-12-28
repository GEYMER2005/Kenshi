# Flour observer: read-only civilian census for isolated Meitou 0.52 QA

Replace the existing FlourObserver package, do not co-load both observers.
Same ID, assembly, guard, modes and terminal assertions. Disabled control still
requires eligible workers sampled after ten paid units were observed. This
variant with LEB052_FLOUR_CENSUS_ONLY=exact-cold-cohort logs a census when the exact registered pair first exists
(without paying or filling it), then at most every 3000 ticks. Only control
emits the new census. No game state is written.

Keep exact copied Bridge-QA-FlourInput052 slot and FED/EMPTY environment IDs,
LEB052_FLOUR_OBSERVE=control, real Civic disabled. For a route/site census only,
do not run the input mutator; step through the early checkpoint and regular
samples. A 1500-unit owner/living cohort count, cumulative reject-mask histogram,
5 nearest and 5 workers with only spatial rejections expose viable legal
surfaces (position and native interior). Rows are a bounded convenience sample,
not proof of no workers globally. If no qualifying outside surface, stop or
choose a new exact native cohort/QA placement; do not broaden the real gate.

Build: dotnet build NativeFlourObserver052.csproj -c Release
-p:MeitouClientDirectory=D:\Kenshi-LEB-Test\client\0.52.0
Copy meitou.json and LebNativeFlourObserver052.dll into the separate QA package.

Paid modes retain the unchanged strict acceptance gates and additionally log
empty, bounded loading, exactly first-ten (same tick as independent INPUT),
and disabled hold/final cohort snapshots. The selected native 54021 archetype
is sampled up to 4000 world units (four rows max), not only the 1500 local
cohort. This does not grant authority to edit the cohort or weaken eligibility.
