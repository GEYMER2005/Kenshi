"""Isolated QA runner contract tests using a fake client, never Kenshi."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

RUNNER=Path(__file__).with_name("Run-Isolated.ps1").resolve()
PWSH=os.environ.get("TEST_PWSH","pwsh")
FAKE=r'''#!/bin/sh
set -eu
control=""
cfg=""
while [ "$#" -gt 0 ]; do
 case "$1" in
  --control-dir) control="$2"; shift ;;
  --mods-cfg) cfg="$2"; shift ;;
 esac
 shift
done
test -n "$control" && test -f "$cfg"
echo 'world ready'
while :; do
 if [ -f "$control/cmd" ]; then
  line=$(cat "$control/cmd")
  rm "$control/cmd"
  set -- $line
  case "$2" in
   speed)
      case "$LEB_LIMIT_MODE" in
        fail) echo 'QA_END pass=False mock' ;;
        duplicate) printf 'QA_END pass=True mock\nQA_END pass=True duplicate\n' ;;
        *) echo 'QA_END pass=True mock' ;;
      esac ;;
   quicksave)
      dest="$MEITOU_DATA_DIR/save/$3"
      mkdir "$dest"
      printf 'fake checkpoint\n' > "$dest/quick.save"
      if [ "$LEB_LIMIT_MODE" = 'fileonly' ]; then exit 0; fi
      printf 'save      %s: captured in 1.0 ms, written in 1 ms\n' "$dest" ;;
   quit) exit 0 ;;
  esac
 fi
 sleep 0.025
done
'''

@unittest.skipUnless(os.name=="posix" and shutil.which(PWSH),"requires PowerShell on POSIX")
class IsolatedRunner(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory(prefix="workshop-qa-runner-")
        self.addCleanup(tmp.cleanup)
        self.root=Path(tmp.name)/"test workspace"
        self.origin=self.root/"prior"/"fixture"
        self.origin.mkdir(parents=True)
        (self.origin/"quick.save").write_bytes(b"untouched source")
        (self.root/".bridge-market-qa").write_text("BRIDGE-MARKET-QA/1\n")
        client=self.root/"client"/"MeitouClient.exe"
        client.parent.mkdir()
        client.write_text(FAKE)
        client.chmod(0o700)
        for mod in ("WorkshopQa","Moisture Farming"):
            folder=self.root/"test-game"/"mods"/mod
            folder.mkdir(parents=True)
            (folder/(mod+".mod")).touch()

    def run_qa(self,*,mode="ok",extra="Moisture Farming",save="workshop-live",preflight=False,source=None,run="run"):
        def quoted(s):
            return "'" + str(s).replace("'", "''") + "'"
        command=f"& {quoted(RUNNER)} -QaRoot {quoted(self.root)} -SourceCopy {quoted(source or self.origin)} -RunName {quoted(run)} -Addon WorkshopQa -Mode {quoted(mode)} -Timeout 30"
        if extra is not None: command+=f" -ExtraMods {quoted(extra)}"
        if save is not None: command+=f" -SavePositiveAs {quoted(save)}"
        if preflight: command+=" -Preflight"
        result=subprocess.run([PWSH,"-NoLogo","-NoProfile","-NonInteractive","-Command",command],
                              stderr=subprocess.STDOUT,stdout=subprocess.PIPE,text=True,timeout=18)
        self.assertEqual((self.origin/"quick.save").read_bytes(),b"untouched source")
        return result

    def test_exact_extra_and_named_save(self):
        result=self.run_qa()
        self.assertEqual(result.returncode,0,result.stdout)
        self.assertIn("nativeSaved=workshop-live",result.stdout)
        self.assertEqual((self.root/"run/mods.cfg").read_text().splitlines(),["WorkshopQa.mod","Moisture Farming.mod"])
        self.assertTrue((self.root/"run/profile/save/workshop-live/quick.save").is_file())

    def test_followup_load_copies_new_checkpoint_into_fresh_profile(self):
        warm=self.run_qa()
        self.assertEqual(warm.returncode,0,warm.stdout)
        saved=self.root/"run/profile/save/workshop-live"
        cold=self.run_qa(mode="cold",save=None,source=saved,run="cold-run")
        self.assertEqual(cold.returncode,0,cold.stdout)
        original=(saved/"quick.save").read_bytes()
        copied=(self.root/"cold-run/profile/save/Bridge-QA-Limits/quick.save").read_bytes()
        self.assertEqual(original,copied)
        self.assertNotIn("nativeSaved=",cold.stdout)

    def test_negative_witness_never_saves(self):
        result=self.run_qa(mode="fail")
        self.assertIn("Named save requires exactly one positive",result.stdout)
        self.assertFalse((self.root/"run/profile/save/workshop-live").exists())

    def test_duplicate_witness_never_saves(self):
        result=self.run_qa(mode="duplicate")
        self.assertIn("Named save requires exactly one positive",result.stdout)
        self.assertFalse((self.root/"run/profile/save/workshop-live").exists())

    def test_file_alone_not_a_native_write(self):
        result=self.run_qa(mode="fileonly")
        self.assertIn("not confirmed by the native writer",result.stdout)

    def test_no_write_preflight(self):
        result=self.run_qa(preflight=True)
        self.assertEqual(result.returncode,0,result.stdout)
        self.assertFalse((self.root/"run").exists())

    def test_repeated_or_malformed_mod_stops(self):
        for extra in ("workshopqa","../other","Missing"):
            with self.subTest(extra=extra):
                self.assertNotEqual(self.run_qa(preflight=True,extra=extra).returncode,0)
                self.assertFalse((self.root/"run").exists())

    def test_source_slot_cannot_be_replace_target(self):
        self.assertIn("overwrite the input slot",self.run_qa(preflight=True,save="bridge-qa-limits").stdout)

    def test_linked_source_ancestor_refused(self):
        alias=self.root/"alias"
        alias.symlink_to(self.origin.parent,target_is_directory=True)
        self.assertIn("linked directory",self.run_qa(preflight=True,source=alias/"fixture").stdout)
