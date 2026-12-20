"""Validate normalized evidence only; never acts on the game or certifies provenance."""
from dataclasses import dataclass

@dataclass(frozen=True)
class Snapshot:
    phase: str
    run: str
    world: str
    machine: str
    actor: str
    depot: str
    owner: str
    variant: str
    counts: tuple[int, int, int]  # physical machine output, actor inventory, depot
    wallets: tuple[int, int]
    archive: tuple[int, int, int] | None = None

def verify(trace: list[Snapshot], *, control=False):
    """Return a rejection reason or None; control is a separate empty-source scenario."""
    phases = ('before-withdraw','after-withdraw','after-deposit','after-save','after-cold')
    if tuple(s.phase for s in trace) != phases:
        return 'phase sequence'
    first, *_, cold = trace
    identity = lambda s: (s.world,s.machine,s.actor,s.depot,s.owner,s.variant)
    if not all(identity(first)) or any(identity(s) != identity(first) for s in trace):
        return 'physical identity changed or unknown'
    if not first.run or not cold.run or cold.run == first.run or any(s.run != first.run for s in trace[:-1]):
        return 'cold process unproven'
    want = ((0,0,0),)*5 if control else ((1,0,0),(0,1,0),(0,0,1),(0,0,1),(0,0,1))
    if any(s.counts != k for s,k in zip(trace,want)):
        return 'physical transfer/delta'
    if len(first.wallets) != 2 or any(s.wallets != first.wallets for s in trace):
        return 'wallet changed'
    if any(s.archive != s.counts for s in trace[-2:]):
        return 'archive and live state disagree'
    return None

def accept(positive: list[Snapshot], control: list[Snapshot]):
    for trace, is_control in ((positive, False), (control, True)):
        reason = verify(trace, control=is_control)
        if reason: return reason
    p, c = positive[0], control[0]
    if p.world == c.world or {s.run for s in positive} & {s.run for s in control}:
        return 'control not isolated'
    if (p.machine,p.actor,p.depot,p.owner,p.variant) != (c.machine,c.actor,c.depot,c.owner,c.variant):
        return 'control differs in fixture identity'
    return None
