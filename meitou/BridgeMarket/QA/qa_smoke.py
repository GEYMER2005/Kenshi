"""Run a smoke comparison only in a prepared, disposable Kenshi QA sandbox.

The game executable/engine, original game files and source save are never downloaded by this script.
All process and save writes are confined to the marked QA root.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import stat
import struct
import subprocess
import sys
import time
import uuid

MARKER = "BRIDGE-MARKET-QA/1\n"
CLIENT_NAMES = {"meitouclient", "meitouclient.exe", "kenshi_x64", "kenshi_x64.exe", "kenshi", "kenshi.exe"}


def require(condition, reason):
    if not condition:
        raise RuntimeError(reason)


def no_redirect(path):
    s = path.lstat()
    require(not path.is_symlink() and not (getattr(s, "st_file_attributes", 0) & 0x400),
            "links/junctions are not allowed: " + path.name)
    return s


def checked_tree(root):
    root = Path(os.path.abspath(root))
    for node in [*reversed(root.parents), root]:
        no_redirect(node)
    require(root.is_dir(), "expected directory: " + root.name)
    for base, directories, files in os.walk(root, followlinks=False):
        for name in directories + files:
            meta = no_redirect(Path(base) / name)
            require(stat.S_ISREG(meta.st_mode) or stat.S_ISDIR(meta.st_mode), "non-file in QA tree")
            require(not stat.S_ISREG(meta.st_mode) or meta.st_nlink == 1, "hardlinked QA file")
    return root


def preflight(root, slot):
    require(re.fullmatch(r"Bridge-QA-[A-Za-z0-9_-]{1,60}", slot) is not None, "invalid QA slot")
    supplied = Path(os.path.abspath(root))
    require(supplied.name.startswith("Kenshi-Dot-QA-"), "expected a dedicated Kenshi-Dot-QA-* folder")
    for node in [*reversed(supplied.parents), supplied]:
        no_redirect(node)
    sentinel = supplied / ".bridge-market-qa"
    no_redirect(sentinel)
    require(sentinel.read_text(encoding="utf-8") == MARKER, "wrong or missing QA marker")
    root = checked_tree(supplied)
    source = root / "input" / slot
    require((source / "quick.save").is_file(), "missing copied quick.save")
    require((root / "test-game" / "data" / "gamedata.base").is_file() or
            (root / "test-game" / "gamedata.base").is_file(), "missing original game data in QA copy")
    name = "MeitouClient.exe" if os.name == "nt" else "MeitouClient"
    client = root / "client" / name
    require(client.is_file(), "missing Meitou client in QA copy")
    staged = root / "test-game" / "mods" / "BridgeMarket"
    manifest = json.loads((staged / "meitou.json").read_text(encoding="utf-8"))
    require(manifest.get("id") == "bridge-market" and manifest.get("gameVersion") == "0.36.0" and
            manifest.get("apiVersion") == 10 and (staged / "BridgeMarket.dll").is_file(),
            "expected BridgeMarket 0.36.0 package staged in QA copy")
    require((staged / "local-input" / "observe-trades").is_file(), "observer is not enabled in the disposable QA mod")
    return root, client, source, manifest["version"]


def prepare_shell(root):
    # Meitou selects a named FCS entry from mods.cfg; the DLL is loaded by the adjacent manifest.
    target = root / "test-game" / "mods" / "BridgeMarket" / "BridgeMarket.mod"
    fields = [b"GEYMER2005", b"BridgeMarket QA observer", b"", b""]
    data = struct.pack("<ii", 16, 1)
    data += b"".join(struct.pack("<i", len(f)) + f for f in fields)
    data += struct.pack("<ii", 1, 0)
    if target.exists():
        no_redirect(target)
        require(target.read_bytes() == data, "not replacing an existing FCS bridge; use a clean QA mod folder")
    else:
        with target.open("xb") as f:
            f.write(data)


def other_game_open():
    if os.name == "nt":
        lines = subprocess.check_output(["tasklist", "/FO", "CSV", "/NH"], text=True, errors="replace")
        names = [s.split('","', 1)[0].strip('"') for s in lines.splitlines()]
    else:
        names = subprocess.check_output(["ps", "-eo", "comm="], text=True, errors="replace").splitlines()
    return any(s.strip().lower() in CLIENT_NAMES for s in names)


def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


class Session:
    def __init__(self, process, control):
        self.p = process
        self.control = control
        self.next = 0

    def send(self, command, timeout=30):
        self.next += 1
        sequence = self.next
        target = self.control / "cmd"
        temp = self.control / (".send-" + str(sequence))
        output = self.control / "out"
        deadline = time.monotonic() + timeout
        while target.exists() and self.p.poll() is None and time.monotonic() < deadline:
            time.sleep(.1)
        require(not target.exists() and self.p.poll() is None, "Meitou channel is busy or stopped")
        temp.write_text(f"{sequence} {command}\n", encoding="utf-8")
        temp.rename(target)
        cursor = 0
        while time.monotonic() < deadline:
            if output.exists():
                with output.open("rb") as f:
                    f.seek(cursor)
                    while raw := f.readline():
                        if not raw.endswith(b"\n"):
                            break
                        cursor = f.tell()
                        try:
                            reply = json.loads(raw)
                        except ValueError:
                            continue
                        if reply.get("id") in (sequence, str(sequence)):
                            require(reply.get("ok") is True, command + ": " + str(reply.get("error", "refused")))
                            return reply.get("data")
            if self.p.poll() is not None:
                break
            time.sleep(.12)
        raise RuntimeError("No complete reply for " + command)

    def close(self):
        if self.p.poll() is None:
            try:
                self.send("quit", 5)
            except RuntimeError:
                pass
            try:
                self.p.wait(18)
            except subprocess.TimeoutExpired:
                self.p.terminate()
                try:
                    self.p.wait(5)
                except subprocess.TimeoutExpired:
                    self.p.kill()
                    self.p.wait(5)


def session(root, client, run, start_save, mods, steps, wait=170):
    control = run / "control"
    control.mkdir()
    profile = run / "profile"
    profile.mkdir()
    cfg = run / "mods.cfg"
    cfg.write_text(mods, encoding="utf-8")
    env = {k: v for k, v in os.environ.items() if not k.startswith(("MEITOU_", "KENSHI_"))}
    env.update(KENSHI_PATH=str(root / "test-game"), MEITOU_DATA_DIR=str(profile))
    require(not other_game_open(), "Kenshi/Meitou is already running; nothing was stopped")
    argv = [str(client), "--no-gpu", "--low-end", "--no-audio", "--no-steam-online", "--action-log", "off",
            "--mods-cfg", str(cfg), "--load", str(start_save), "--control-dir", str(control)]
    with (run / "client.log").open("wb") as out:
        p = subprocess.Popen(argv, cwd=client.parent, env=env, stdout=out, stderr=subprocess.STDOUT,
                             creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        c = Session(p, control)
        try:
            c.send(f"wait-for screen=world timeout={wait}", wait + 20)
            c.send("speed 0")
            state = c.send("state")
            require(state.get("screen") == "world", "world did not load")
            before = c.send("observe --brief")
            require(isinstance(before.get("money"), int), "player wallet was not observed")
            result = {"before": before, "screen": state["screen"]}
            if steps:
                c.send("step 300")
                after = c.send("observe --brief")
                require(isinstance(after.get("money"), int), "wallet after step unavailable")
                result["after_step"] = after
            slot = "Bridge-QA-Smoke"
            c.send("quicksave " + slot)
            save = profile / "save" / slot
            end = time.monotonic() + 40
            while not (save / "quick.save").is_file() and p.poll() is None and time.monotonic() < end:
                time.sleep(.15)
            require((save / "quick.save").is_file(), "quicksave not found in isolated profile")
            result["save"] = str(save)
            return result
        finally:
            c.close()


def run(args):
    root, client, source, version = preflight(Path(args.qa_root), args.slot)
    lock = Path(os.environ.get("TEMP", "/tmp")) / "bridge-market-qa.lock"
    with lock.open("x", encoding="utf-8") as f:
        f.write(str(os.getpid()))
    try:
        require(not other_game_open(), "Kenshi/Meitou is already running")
        prepare_shell(root)
        run_dir = root / ("market-smoke-" + uuid.uuid4().hex)
        run_dir.mkdir()
        original_sha = sha(source / "quick.save")
        result = {"version": version, "source_sha256": original_sha, "status": "incomplete"}
        try:
            for label, mods in (("clean", ""), ("observe", "BridgeMarket.mod\n")):
                run = run_dir / label
                run.mkdir()
                start = run / source.name
                shutil.copytree(source, start, symlinks=False)
                require(sha(start / "quick.save") == original_sha, "source and copy differ")
                proof = session(root, client, run, start, mods, True)
                client_tail = (run / "client.log").read_text(encoding="utf-8", errors="replace")
                marker = "bridge-market: REGISTERED mode=observe-only"
                require((marker in client_tail) == bool(mods), "unexpected BridgeMarket load status")
                result[label] = proof
                if label == "observe":
                    reload = run_dir / "reload"
                    reload.mkdir()
                    proof_reload = session(root, client, reload, Path(proof["save"]), mods, False)
                    result["reload"] = proof_reload
                    require(marker in (reload / "client.log").read_text(encoding="utf-8", errors="replace"),
                            "BridgeMarket registration missing on reload")
                    require(proof["after_step"]["money"] == proof_reload["before"]["money"], "wallet changed during reload")
            require(sha(source / "quick.save") == original_sha, "input copy changed")
            for key in ("before", "after_step"):
                require(result["clean"][key]["money"] == result["observe"][key]["money"],
                        "clean/observed wallet differs at " + key)
            result["status"] = "passed-save-reload-wallet-smoke"
        finally:
            (run_dir / "report.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
            print("Local result:", run_dir / "report.json")
    finally:
        lock.unlink()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--qa-root", required=True)
    parser.add_argument("--slot", required=True)
    args = parser.parse_args()
    run(args)


if __name__ == "__main__":
    try:
        main()
    except (OSError, RuntimeError, ValueError, subprocess.SubprocessError) as error:
        print("QA not passed:", error, file=sys.stderr)
        sys.exit(1)
