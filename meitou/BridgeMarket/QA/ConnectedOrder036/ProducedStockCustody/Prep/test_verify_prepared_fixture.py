import tempfile
import unittest
from pathlib import Path
from verify_prepared_fixture import checked_fixture

RUN = "prep-21"
SAVE = "workshop-prepared"
FIX = "mod QA: WORKSHOP_PREP_FIXTURE depot=7-zone18.35-INGAME depotRecord=5351-furniture_otto.mod carrier=91 producer=3-zone18.35-INGAME producerRecord=65084-Moisture Farming.mod product=1914-gamedata.base"
END = "mod QA: WORKSHOP_PREP_END pass=True source=1 carrier=0 depot=0 powerOn=False gap=20.0 fixtureOnly=True"

class FixtureTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        (self.root / ".bridge-market-qa").write_text("BRIDGE-MARKET-QA/1\n")
        self.slot = self.root / RUN / "profile" / "save" / SAVE
        self.slot.mkdir(parents=True)
        self.file = self.slot / "quick.save"
        self.file.write_bytes(b"synthetic test marker")
        self.log = self.root / RUN / "stdout.log"
        self.saved = f"save      {self.slot}: captured in 144,8 ms, written in 91 ms"
    def write(self, *lines):
        self.log.write_text("\n".join(lines)+"\n", encoding="utf-8")
    def check(self):
        return checked_fixture(self.root, RUN, SAVE)
    def test_exact_good_case(self):
        self.write(FIX, END, self.saved)
        self.assertEqual(self.check()["Carrier"], 91)
        self.assertEqual(self.check()["ProducerRecord"], "65084-Moisture Farming.mod")
    def test_end_false(self):
        self.write(FIX, END.replace("pass=True","pass=False"), self.saved)
        with self.assertRaises(ValueError): self.check()
    def test_native_record_order(self):
        self.write(FIX, self.saved, END)
        with self.assertRaises(ValueError): self.check()
    def test_other_native_folder(self):
        self.write(FIX, END, self.saved.replace(SAVE,"other-slot"))
        with self.assertRaises(ValueError): self.check()
    def test_duplicated_proof(self):
        self.write(FIX, END, END, self.saved)
        with self.assertRaises(ValueError): self.check()
    def test_duplicated_fixture(self):
        self.write(FIX, FIX, END, self.saved)
        with self.assertRaises(ValueError): self.check()
    def test_power_and_empty_required(self):
        for text in (END.replace("powerOn=False","powerOn=True"), END.replace("carrier=0","carrier=4")):
            with self.subTest(text=text):
                self.write(FIX, text, self.saved)
                with self.assertRaises(ValueError): self.check()
    def test_missing_native_file(self):
        self.file.unlink()
        self.write(FIX, END, self.saved)
        with self.assertRaises(ValueError): self.check()
    def test_linked_native_file(self):
        self.file.rename(self.root / "different-save")
        self.file.symlink_to(self.root / "different-save")
        self.write(FIX, END, self.saved)
        with self.assertRaises(ValueError): self.check()
    def test_safe_paths(self):
        self.write(FIX, END, self.saved)
        for run, save in [(RUN,"../other"), (RUN,"bridge-qa-limits"), ("../other",SAVE)]:
            with self.subTest(run=run,save=save):
                with self.assertRaises(ValueError): checked_fixture(self.root,run,save)
    def test_contradictory_physical_ids(self):
        self.write(FIX.replace("7-zone18.35-INGAME","3-zone18.35-INGAME"), END, self.saved)
        with self.assertRaises(ValueError): self.check()

if __name__ == "__main__":
    unittest.main()
