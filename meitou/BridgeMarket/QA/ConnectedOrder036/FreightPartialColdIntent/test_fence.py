from fence import *
import unittest

class Fence(unittest.TestCase):
    def test_matrix(self):
        old = Native(Key("route","carrier","depot","lot"),"save-branch","before",2,1,140,22)
        i = Intent(1,9,"attempt-unique",old)
        moved = replace(old,sample="cold-pair",carrier=1,depot=2)
        args = dict(journal_revision=9,armed_nonce="attempt-unique",expected_sample="cold-pair",live=moved)
        cases = [
            ("cold partial", i, {}, "journal-only"),
            ("unchanged", i, {"live":replace(old,sample="cold-pair")}, "not-observed"),
            ("replayed after CAS",i,{"journal_revision":10},"reject"),
            ("old attempt",i,{"armed_nonce":"new-attempt"},"reject"),
            ("unarmed",i,{"armed_nonce":None},"reject"),
            ("bad schema",replace(i,version=2),{},"reject"),
            ("stale observation",i,{"expected_sample":"fresh-pair"},"reject"),
            ("same pre-move snapshot",i,{"expected_sample":"before","live":old},"reject"),
            ("wrong save lineage",i,{"live":replace(moved,generation="other-copy")},"reject"),
            ("missing at source only",i,{"live":replace(moved,depot=1)},"reject"),
            ("two units",i,{"live":replace(moved,carrier=0,depot=3)},"reject"),
            ("cash change",i,{"live":replace(moved,squad_cash=141)},"reject"),
            ("player cash change",i,{"live":replace(moved,player_cash=21)},"reject"),
            ("wrong lot",i,{"live":replace(moved,key=replace(moved.key,lot="other"))},"reject"),
            ("wrong depot",i,{"live":replace(moved,key=replace(moved.key,depot="other"))},"reject"),
            ("wrong carrier",i,{"live":replace(moved,key=replace(moved.key,carrier="other"))},"reject"),
        ]
        for description,intent,overrides,expected in cases:
            with self.subTest(description=description):
                self.assertEqual(expected,reconcile(read_intent(write_intent(intent)),**(args|overrides)))
        with self.assertRaises(ValueError):
            read_intent('{"version":1,"version":2}')

if __name__ == "__main__":
    unittest.main()
