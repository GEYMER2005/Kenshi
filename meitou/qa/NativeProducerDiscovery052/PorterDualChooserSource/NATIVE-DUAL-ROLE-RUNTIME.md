# First native dedicated city porter chooser receipt

Fresh isolated Meitou 0.52 run 012954510, exact code mod SHA
958647B4F65BB8CB1282764BC834AEFBA50EE5F2E420D4E49004CFD43EBEF8A1.
Different native adult free residents, authored home and roles:

- VIRGIN t30: quarry and recipient input zero.
- MINER t750 actor2.0 nativeOperate=True.
- STOCK t5400 same miner2.0, native existing stock1.
- OFFER t19950 actor1.0, distinct from miner, nonce1, input slot0,
  raw1515-gamedata.base, actual stock4, expiry20550.
- START t19964 actor1.0 nonce1 native callback, pending native hold.
- HOLD same tick actor1.0 nonce1 nativeHeld=True chooserAccepted=True.
- NATIVE_END t19979 reason Displaced; exact END pass=true,
  native-chooser-start-hold-end-no-custody, no stock mutation.

Native quit20161, clean, no save or NPC orders, stderr empty.
This establishes a separate free native role can autonomously accept
and end a city cargo vacancy, without taking miner away from mine.
Actual 15-tick hold in this read-only test is not a walking trip.
No pickup authorized, no stock transfer, no warehouse/trade/wage proof.

- RESULT.json 140A61DC4E4CC96EC4E85C183D8DCA12AE6DB993EA59DFEE09EFA5872301F7FE
- stdout.txt 5679DD85CA788D804CA5CC79CF574932875CA5E1B36E42160CD388F591E2FDD6
- control.jsonl 656C61D6CE170F418C185447A891A3E23B1A6FCA22E23F071E63E670A9C7B1BD
