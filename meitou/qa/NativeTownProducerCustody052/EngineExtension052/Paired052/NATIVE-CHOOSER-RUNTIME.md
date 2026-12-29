# Native chooser sampled carry, but never started it

Meitou 0.52, isolated paired packet 084652146, PINS.json SHA-256
7C1634EE98BE2E5C29076E58424A642818FF428AEE932CF665B9F902805A86B0.
Base diagnostic code: f5fe1fdb9135fa5d684227d9290c4b5ba2218dfc.

Control 084703938: worker 1.0 produced one stone natively at tick 5348.
At 6549 the quarry retained the stone, the worker held no stone and the
processor had neither input nor output. Native quit at 6600.

Active 084802083: same worker mined at 5228. Both exact native routes passed
at 5230. Worker stayed on non-urgent native goal 189 (OperateMachinery).
By 5392 the native chooser had asked the carry goal 11 times and received
11 positive answers, but never called its Start. This rules out a missing
evaluation and a Start refusal for this run, not the precise numerical
ranking that kept the existing goal. The pre-pickup guard stopped because
the mesh identity changed; navigation wrapper, nav and door identity were
unchanged, age was only 163 ticks, and origin displacement was zero.
Native quit at 5393. Both arms had empty stderr and no created save files.

No pickup, held walk, delivery or refinery output was observed. Do not
relax freshness: stale paths were correctly rejected. Investigate the
native handoff before attempting another active run.

Artifact SHA-256 (control, then active):

- PAIR-ARM.json: 4A613EB975ABBCB6A66CA8BCE3FC4B6FB1FA0B14E2050A4C8D99FB7FF311E7F8 / 22ACE310C0A7C79807D76F23BDB2F32D6C6CD7C5CF5C6AE111156302E4EFB7AD
- stdout.txt: 9B224B84C370609DD804780E8053873EF9757890AD62441DA06C737A1835397F / A4DD02CDDD6D54912B6D7A143C0EDBC20960135C47BC469CBB00D116C149CB77
- control.jsonl: 208E9D21275B0C9851302868D4884CA173F3A533AD9916CDCE5EE23EDE1AD9CF / 6273C54B34CD4C7EA50FF919A8F944BE4F06B331B392E075920149858B2ACC9C
