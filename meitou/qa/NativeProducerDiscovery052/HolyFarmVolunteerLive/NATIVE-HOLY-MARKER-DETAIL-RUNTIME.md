# Holy Farm endpoint detail: actual native marker and floor

Fresh exact read-only run 013213848, two matched marker pairs t3930,
t4050 with actual authored free candidate generations. Last pair actor1.0:

- Well 24.25:2948-Newwworld-INGAME has eight actual native use nodes;
  WorkMarker coincides with node index7, distance from center27.64972.
  Native raw -> walkable floor offset4.5567017; raw and snapped surfaces
  exterior, loaded/active/requested, walkable/onSurface/TryStand true.
  Detached snapped pose passes native AtWorkplace. Actual NPC not there.
  Original strict marker gate rejected this valid-looking candidate.
- Wheat farm 24.25:2745-Newwworld-INGAME has zero native use nodes.
  WorkFunctionality returns its exact center by native design (not
  arbitrary substitute). Native floor offset .8746338; exterior and
  walkable/stand true; detached pose native AtWorkplace true.
  Original gate rejected center. Farm origin is actor snapshot here,
  not a valid second-leg origin because well gate had rejected.

Exact negative at18030 native-authored-free-farmer-absent-or-ambiguous;
no path query/physical walking or pickup. Native quit18242 with no
saved state/commands and empty stderr. Compare exact node/floor constraints
prospectively, not a blanket center fallback.

- RESULT.json 7DD31178CF8DD9C684B614D99F92ECFDBB61DD88883E75AE9439B03486C71EC5
- stdout.txt E01E65C6633AA66A2CC581377EEBAAD8A923ACC7C6B5AD0C1F39DA3B86930A6F
- control.jsonl 1D4410434FC555DF2A38412BA84CE393FDD5D128FB863B07E6EDEB89D8082196
