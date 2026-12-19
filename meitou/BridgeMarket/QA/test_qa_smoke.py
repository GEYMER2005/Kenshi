"""Harness-only verification; the fake launcher is deliberately not the Meitou game."""
import argparse
import contextlib
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import qa_smoke as qa

FAKE = """#!/usr/bin/env python3
import json, os, sys, time
from pathlib import Path
def arg(name): return Path(sys.argv[sys.argv.index(name)+1])
d=arg('--control-dir'); profile=Path(os.environ['MEITOU_DATA_DIR'])
assert str(profile).startswith(str(d.parent))
assert Path(os.environ['KENSHI_PATH']).name=='test-game'
assert arg('--load').joinpath('quick.save').is_file()
if arg('--mods-cfg').read_text().strip()=='BridgeMarket.mod':
    print('mod bridge-market: REGISTERED mode=observe-only', flush=True)
while True:
    c=d/'cmd'
    if not c.is_file():
        time.sleep(.02); continue
    seq,cmd=c.read_text().strip().split(' ', 1); c.unlink()
    data={'screen':'world'} if 'screen' in cmd or cmd=='state' else {'money':1000}
    if cmd.startswith('quicksave '):
        save=profile/'save'/cmd.split()[1]; save.mkdir(parents=True)
        (save/'quick.save').write_text('fake-save')
    with (d/'out').open('a') as f:
        f.write(json.dumps({'event':'ignored'})+'\\n')
        f.write(json.dumps({'id':int(seq),'ok':True,'data':data})+'\\n')
    if cmd=='quit': break
"""


class HarnessTest(unittest.TestCase):
    def make_fixture(self, temp):
        root = Path(temp) / "Kenshi-Dot-QA-unit"
        source = root / "input" / "Bridge-QA-Test" / "quick.save"
        client = root / "client" / ("MeitouClient.exe" if os.name == "nt" else "MeitouClient")
        mod = root / "test-game" / "mods" / "BridgeMarket"
        (mod / "local-input").mkdir(parents=True)
        (mod / "local-input" / "observe-trades").touch()
        (mod / "BridgeMarket.dll").touch()
        (mod / "meitou.json").write_text(json.dumps({
            "version": "fixture", "id": "bridge-market", "apiVersion": 10, "gameVersion": "0.36.0"}))
        (root / "test-game" / "gamedata.base").touch()
        source.parent.mkdir(parents=True)
        source.write_text("unchanged")
        client.parent.mkdir()
        client.write_text(FAKE)
        client.chmod(0o700)
        (root / ".bridge-market-qa").write_text(qa.MARKER)
        return root, source

    def test_refuses_unmarked_or_wrong_slot(self):
        with tempfile.TemporaryDirectory() as temp:
            root, _ = self.make_fixture(temp)
            with self.assertRaises(RuntimeError):
                qa.preflight(root, "../real-save")
            (root / ".bridge-market-qa").write_text("wrong")
            with self.assertRaises(RuntimeError):
                qa.preflight(root, "Bridge-QA-Test")

    @unittest.skipIf(os.name == "nt", "symlink permissions vary on Windows")
    def test_refuses_symlink(self):
        with tempfile.TemporaryDirectory() as temp:
            root, source = self.make_fixture(temp)
            (root / "input" / "alias").symlink_to(source)
            with self.assertRaises(RuntimeError):
                qa.preflight(root, "Bridge-QA-Test")

    @unittest.skipIf(os.name == "nt", "the fixture uses a Unix executable script")
    def test_three_fake_launches_baseline_mod_reload(self):
        with tempfile.TemporaryDirectory() as temp:
            root, source = self.make_fixture(temp)
            with patch.dict(os.environ, {"TEMP": temp}), patch.object(qa, "other_game_open", return_value=False):
                with contextlib.redirect_stdout(io.StringIO()):
                    qa.run(argparse.Namespace(qa_root=str(root), slot="Bridge-QA-Test"))
            report, = root.glob("market-smoke-*/report.json")
            data = json.loads(report.read_text())
            self.assertEqual(data["status"], "passed-save-reload-wallet-smoke")
            self.assertEqual(data["reload"]["before"]["money"], 1000)
            self.assertEqual(source.read_text(), "unchanged")
            self.assertFalse((Path(temp) / "bridge-market-qa.lock").exists())
            self.assertEqual(len(list(report.parent.glob("*/client.log"))), 3)


if __name__ == "__main__":
    unittest.main()
