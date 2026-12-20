import unittest
from dataclasses import replace
from verify import Snapshot, accept

def trace(control=False):
    result=[]
    counts=((1,0,0),(0,1,0),(0,0,1),(0,0,1),(0,0,1))
    for i,phase in enumerate(('before-withdraw','after-withdraw','after-deposit','after-save','after-cold')):
        v=(0,0,0) if control else counts[i]
        result.append(Snapshot(phase, f'run-{control}-{i==4}', f'copy-{control}', 'machine', 'carrier',
                               'store', 'owner', 'variant', v, (50,100), v if i>2 else None))
    return result

class TestProductionTrace(unittest.TestCase):
    def rejects(self, index, **kw):
        case=trace(); case[index]=replace(case[index],**kw)
        self.assertIsNotNone(accept(case,trace(True)))
    def test_baseline(self):
        self.assertIsNone(accept(trace(),trace(True)))
    def test_no_physical_pickup(self): self.rejects(1,counts=(1,0,0))
    def test_no_physical_deposit(self): self.rejects(2,counts=(0,1,0))
    def test_new_process_required(self): self.rejects(4,run=trace()[0].run)
    def test_wrong_depot(self): self.rejects(2,depot='wrong')
    def test_wrong_variant(self): self.rejects(2,variant='other')
    def test_wrong_owner(self): self.rejects(2,owner='other')
    def test_duplicate_output(self): self.rejects(4,counts=(1,0,1))
    def test_disk_mismatch(self): self.rejects(4,archive=(0,0,0))
    def test_wallet_mutation(self): self.rejects(2,wallets=(49,101))
    def test_empty_control_mints(self):
        control=trace(True); control[1]=replace(control[1],counts=(0,1,0))
        self.assertIsNotNone(accept(trace(),control))
    def test_same_copy(self):
        control=[replace(s,world=trace()[0].world) for s in trace(True)]
        self.assertIsNotNone(accept(trace(),control))
