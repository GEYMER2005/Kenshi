#!/usr/bin/env python3
"""Run the tracked structural tests only. Never opens Kenshi or a save."""
import argparse
import concurrent.futures
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

SUITES = {
  "carried-envelope": [
    "CarriedEnvelope/Program.cs",
    [
      "CarriedCheckoutEnvelope.cs"
    ]
  ],
  "warehouse-consent": [
    "WarehouseConsent/Program.cs",
    [
      "WarehouseConsentBridge.cs"
    ]
  ],
  "business-journal": [
    "BusinessJournalStructural/Program.cs",
    [
      "BusinessCustodyEnvelope.cs",
      "CarriedCheckoutEnvelope.cs"
    ]
  ],
  "business-budget": [
    "BusinessJournalStructural/BudgetProgram.cs",
    [
      "BusinessCustodyEnvelope.cs",
      "CarriedCheckoutEnvelope.cs"
    ]
  ],
  "business-recovery": [
    "BusinessJournalStructural/RecoveryProgram.cs",
    [
      "BusinessCustodyEnvelope.cs",
      "CarriedCheckoutEnvelope.cs",
      "BusinessCustodyRecovery.cs"
    ]
  ],
  "business-exact-consent": [
    "BusinessCustody/BusinessConsentStructural.cs",
    [
      "ExactBusinessConsent.cs",
      "WarehouseConsentBridge.cs",
      "BusinessCustodyEnvelope.cs",
      "CarriedCheckoutEnvelope.cs"
    ]
  ],
  "two-business-pilot-isolation": [
    "BusinessCustody/TwoBusinessPilotIsolationStructural.cs",
    ["TwoBusinessPilotIsolation.cs", "BusinessCustodyEnvelope.cs", "CarriedCheckoutEnvelope.cs"]
  ],
  "before-pickup-cold": [
    "BusinessCustody/BeforePickupColdStructural.cs",
    ["BusinessCustodyEnvelope.cs", "CarriedCheckoutEnvelope.cs", "CustodySaveFence.cs"]
  ],
  "archive-stock-proof": [
    "NativeReturnArchive/ArchiveStockProofStructural.cs",
    [
      "NativeArchiveStockProof.cs"
    ]
  ],
  "native-write-guard": [
    "NativeWriteGuard/Program.cs",
    ["PreparedCustodyJournal.cs", "CustodySaveFence.cs"]
  ],
  "procurement-bill": [
    "ProcurementBill/ProcurementBillStructural.cs",
    [
      "ProcurementBillPlan.cs"
    ]
  ]
}
ROOT = Path(__file__).resolve().parent
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <NuGetAudit>false</NuGetAudit>
    <RestoreSources></RestoreSources>
  </PropertyGroup>
</Project>"""


def run_suite(name, dotnet, root, source, tmp, env):
    main, dependencies = SUITES[name]
    directory = tmp / name
    directory.mkdir()
    shutil.copyfile(root / main, directory / "Program.cs")
    if name == "native-write-guard":
        shutil.copyfile(root / "NativeWriteGuard/Stubs.cs", directory / "Stubs.cs")
    for item in dependencies:
        shutil.copyfile(source / item, directory / item)
    (directory / "Structural.csproj").write_text(PROJECT, encoding="utf-8")
    (directory / "NuGet.Config").write_text(
        '<?xml version="1.0" encoding="utf-8"?><configuration>'
        '<packageSources><clear /></packageSources></configuration>',
        encoding="utf-8",
    )
    return subprocess.run(
        [dotnet, "run", "--project", str(directory / "Structural.csproj"), "-c", "Release"],
        cwd=directory, env=env, text=True, stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT, timeout=150, check=False,
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet", help="Path to dotnet with a local .NET 10 SDK")
    parser.add_argument("--jobs", default=2, choices=range(1, 5), type=int)
    parser.add_argument("suites", nargs="*", metavar="SUITE",
                        help="Default: all. Options: " + ", ".join(SUITES))
    args = parser.parse_args()
    chosen = dict.fromkeys(args.suites or SUITES)
    invalid = sorted(chosen.keys() - SUITES.keys())
    if invalid:
        parser.error("unknown suite: " + ", ".join(invalid))
    dotnet = shutil.which(os.path.expanduser(args.dotnet))
    if not dotnet:
        parser.error("dotnet not found")
    dotnet = str(Path(dotnet).resolve())
    source = ROOT.parents[2] / "ConnectedOrder036"
    if not source.is_dir():
        parser.error("missing tracked meitou/ConnectedOrder036 source directory")
    with tempfile.TemporaryDirectory(prefix="kenshi-structural-") as work:
        tmp = Path(work)
        env = dict(os.environ, DOTNET_CLI_HOME=str(tmp / "cli"), DOTNET_NOLOGO="1",
                   DOTNET_CLI_TELEMETRY_OPTOUT="1")
        (tmp / "cli").mkdir()
        # Warm up one isolated CLI home before using independent per-suite builds.
        subprocess.run([dotnet, "--info"], cwd=tmp, env=env, check=True,
                       stdout=subprocess.DEVNULL, timeout=30)
        failed = 0
        with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
            jobs = {name: pool.submit(run_suite, name, dotnet, ROOT, source, tmp, env)
                    for name in chosen}
            for name in jobs:
                try:
                    result = jobs[name].result()
                    print(f"== {name} (exit={result.returncode}) ==")
                    print(result.stdout.strip())
                    failed += result.returncode != 0
                except (OSError, subprocess.TimeoutExpired) as error:
                    failed += 1
                    print(f"== {name}: FAILED: {error} ==")
        print(f"KENSHI_STRUCTURAL_END suites={len(jobs)} failures={failed} nativeGame=False")
        return int(failed != 0)


if __name__ == "__main__":
    raise SystemExit(main())
