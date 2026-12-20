"""Structural oracle. Caller must acquire coherent, exact, native witnesses."""
from dataclasses import dataclass, replace, asdict
import json

@dataclass(frozen=True)
class Key:
    route: str
    carrier: str
    depot: str
    lot: str

@dataclass(frozen=True)
class Native:
    key: Key
    generation: str          # immutable checkpoint lineage, NOT process tick
    sample: str              # caller-attested fresh coherent snapshot ID
    carrier: int
    depot: int
    squad_cash: int
    player_cash: int

@dataclass(frozen=True)
class Intent:
    version: int
    revision: int           # monotonic unload journal revision
    nonce: str              # unique durable attempt ID
    before: Native

def write_intent(intent):
    return json.dumps(asdict(intent), sort_keys=True, separators=(",", ":"))

def read_intent(data):
    def unique(pairs):
        result = {}
        for k, v in pairs:
            if k in result:
                raise ValueError("duplicate key")
            result[k] = v
        return result
    raw = json.loads(data, object_pairs_hook=unique)
    before = raw.pop("before")
    before["key"] = Key(**before["key"])
    return Intent(before=Native(**before), **raw)

def reconcile(intent, *, journal_revision, armed_nonce, expected_sample, live):
    b = intent.before
    nonempty = lambda s: type(s) is str and bool(s.strip())
    count = lambda n: type(n) is int and 0 <= n < 2**63
    if (type(intent.version) is not int or intent.version != 1
        or not count(intent.revision) or not count(journal_revision)
        or intent.revision != journal_revision or not nonempty(armed_nonce)
        or intent.nonce != armed_nonce or b.key != live.key
        or not all(nonempty(v) for v in asdict(b.key).values())
        or not nonempty(b.generation) or b.generation != live.generation
        or not nonempty(b.sample) or not nonempty(expected_sample)
        or live.sample != expected_sample or live.sample == b.sample
        or not all(count(n) for n in (b.carrier,b.depot,b.squad_cash,b.player_cash,
                                     live.carrier,live.depot,live.squad_cash,live.player_cash))
        or b.carrier < 1 or b.depot >= 2**63-1):
        return "reject"
    baseline = replace(b, sample=live.sample)
    if live == baseline:
        return "not-observed"    # caller revalidates stage/contact/capacity; never an auto retry
    if live == replace(baseline, carrier=b.carrier-1, depot=b.depot+1):
        return "journal-only"    # CAS commit rev+1 and clear nonce; do NOT transfer
    return "reject"
