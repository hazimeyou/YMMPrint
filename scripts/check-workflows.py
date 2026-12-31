"""Offline checks for YMMPrint's CI and its pinned draft-release adapter."""
import json
import re
from pathlib import Path

import yaml

if not __debug__:
    raise RuntimeError("Workflow checks require Python assertions")

root = Path(__file__).resolve().parents[1]
build, release = [yaml.safe_load((root / ".github/workflows" / name).read_text(encoding="utf-8"))
                  for name in ("build.yml", "release.yml")]
dev = json.loads((root / "global.json").read_text(encoding="utf-8"))["sdk"]
assert dev == {"version": "10.0.400", "rollForward": "major", "allowPrerelease": False}
sdk = json.loads((root / "scripts/global.json").read_text(encoding="utf-8"))["sdk"]
assert sdk["allowPrerelease"] is False
assert sdk["rollForward"] == "disable" and sdk["version"] == "10.0.404"
assert set(build["on"]) == {"push", "pull_request", "workflow_dispatch"}
assert "main" in build["on"]["push"]["branches"]
assert set(build["jobs"]) == {"build"}
assert release["on"] == {"push": {"tags": ["v*"]}, "workflow_dispatch": None}
assert set(release["jobs"]) == {"regression", "release"}
for wf in (build, release):
    assert wf["permissions"] == {"contents": "read"}

for job, runner in [(build["jobs"]["build"], "windows-latest"),
                    (release["jobs"]["regression"], "windows-2025")]:
    assert job["runs-on"] == runner
    assert job.get("permissions", {"contents": "read"}) == {"contents": "read"}
    assert not job.get("continue-on-error")
    steps = job["steps"]
    for step in steps:
        assert "if" not in step and not step.get("continue-on-error")
    # Require the reviewed revisions, including Python, in their expected order.
    actions = [
        "actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1",
        "actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73",
        "actions/setup-python@6d4fd22b20465ccc0f7354476588e8df7c9ca0e0",
    ]
    if job is build["jobs"]["build"]:
        assert "if" not in job
        actions.append("actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9")
    assert [s["uses"] for s in steps if "uses" in s] == actions
    checkout, = [s for s in steps if s.get("uses", "").startswith("actions/checkout@")]
    assert checkout["with"]["persist-credentials"] is False and checkout["with"]["fetch-depth"] == (1 if job is build["jobs"]["build"] else 0)
    setup, = [s for s in steps if s.get("uses", "").startswith("actions/setup-dotnet@")]
    assert setup["with"]["dotnet-version"] == sdk["version"]
    commands = [s.get("run", "") for s in steps]
    tests, = [i for i, cmd in enumerate(commands) if "scripts/build-package.ps1" in cmd]
    python, = [s for s in steps if s.get("uses", "").startswith("actions/setup-python@")]
    assert python["with"] == {"python-version": "3.13.5"}
    assert steps.index(checkout) < steps.index(setup) < steps.index(python) < tests
    if job is build["jobs"]["build"]:
        assert "-Version 0.0.0-rehearsal" in commands[tests]
        upload, = [i for i, s in enumerate(steps) if s.get("uses", "").startswith("actions/upload-artifact@")]
        assert tests < upload and steps[upload]["with"]["if-no-files-found"] == "error"
        # Ordinary public runs keep checksums only. The separate draft workflow
        # still requires both verified, byte-identical product archives.
        assert steps[upload]["with"]["path"] == "artifacts/package/SHA256SUMS.txt"
    else:
        assert checkout["with"]["ref"] == "${{ github.sha }}"
        assert job["if"] == ("github.event_name == 'workflow_dispatch' || (github.event_name == 'push' && "
                             "github.ref_type == 'tag' && github.event.created && !github.event.deleted && !github.event.forced)")
        assert any("get-release-version.ps1" in cmd and "-ReleaseTag" in cmd and "GITHUB_SHA" in cmd for cmd in commands[:tests])

# GitHub checks the permission ceiling even when draft is skipped. Only the
# reviewed pin may receive write permission. No user-controlled inputs or secrets.
assert release["jobs"]["release"] == {
    "needs": "regression",
    "permissions": {"contents": "write"},
    "uses": "hazimeyou/DevelopmentSupport/.github/workflows/release.yml@2fefe0ffa98263aa15e44861ae6f9d7f8a4307a9",
    "with": {
        "expected-assets": '["YMMPrint.zip","YMMPrint.ymme"]',
        "runner": "windows-2025",
        "rehearsal": "${{ github.event_name == 'workflow_dispatch' }}",
    },
}

adapter = (root / "scripts/release-build.ps1").read_text(encoding="utf-8")
for param in ("Version", "OutputDirectory", "SourceSha", "ToolchainReport"):
    assert f"[string]${param}" in adapter
assert "0.0.0-rehearsal" in adapter and "$SourceSha -cne $env:GITHUB_SHA" in adapter
assert re.search(r"\$expected = '[0-9a-f]{128}'", adapter)
assert f"dotnet-sdk-{sdk['version']}-win-x64.zip" in adapter
def in_order(script, fragments):
    position = 0
    for fragment in fragments:
        position = script.index(fragment, position) + len(fragment)


in_order(adapter, ("-Algorithm SHA512", "::ExtractToDirectory", "Push-Location $PSScriptRoot", "Select-ReleaseSdk",
                   "./build-package.ps1 -OutputDir (Join-Path $root 'artifacts') -Version $Version",
                   "foreach ($name in 'YMMPrint.zip', 'YMMPrint.ymme')", "Out-File -LiteralPath $ToolchainReport"))
driver = (root / "scripts/build-package.ps1").read_text(encoding="utf-8")
in_order(driver, ("get-repository.ps1", "Push-Location $PSScriptRoot", "if ((dotnet --version) -cne '10.0.404')",
                  "../tools/Localization/check.py", "./fetch-ymm4-libs.ps1",
                  '"-p:Version=$Version"', "dotnet restore ../YMMPrint/YMMPrint.csproj", "dotnet build ../YMMPrint/YMMPrint.csproj",
                  '$product -cne "$Version+$source"', "./test-release-guards.ps1",
                  "./package.ps1 -BuildDir $build -OutputDir $package -Version $Version",
                  "dotnet build ../tests/VideoOnlyChecks/", "Test-VideoWriter $sdk LatestPatch", "./test-package.ps1"))
assert "python -I -B ../tests/VideoOnlyChecks/verify.py" in driver
assert "git archive" not in driver
print("PASS read-only CI, standalone regression, pinned shared release, manual rehearsal and adapter order")
