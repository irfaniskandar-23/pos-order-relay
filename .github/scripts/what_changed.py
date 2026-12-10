"""What a change touches, from the paths of the files it changed: the map in ADR-0025 §1 and §4.

Usage: <one changed path per line> | python .github/scripts/what_changed.py
It prints name=true|false lines, the format of $GITHUB_OUTPUT. The pull-request checks
and the deploy both use it, so the two can't disagree about what a change touches.
"""
import re
import sys

# infra/, and the build files at the root: they hold the .NET version, which the Bicep reads,
# and the package versions. A change to any of them runs Bicep, then deploys every app.
BICEP = re.compile(r"^(infra/|Directory\.Build\.props$|Directory\.Packages\.props$|global\.json$)")

# CI files the scenario tests never use: a change to only these still builds, but skips them (ADR-0025 §1).
# It lists what may skip, so a new file runs the scenario tests until it's added here.
CI_ONLY = re.compile(r"^\.github/(scripts/|CODEOWNERS$|labeler\.yml$|workflows/(pull-request-details|merge-checklist)\.yml$)")

# Each deployed app and its folder. A change in shared/ deploys all three.
APPS = {
    "mock_pos": "simulators/MockPos/",
    "order_plane": "order-plane/",
    "ops_portal": "ops-portal/",
}


def what_changed(paths):
    # Only code counts: files outside docs/ that don't end in .md (ADR-0025 §1).
    # So a README inside an app's folder deploys nothing.
    code = [path for path in paths if path and not path.startswith("docs/") and not path.endswith(".md")]
    bicep = any(BICEP.match(path) for path in code)
    every_app = bicep or any(path.startswith("shared/") for path in code)
    scenario_tests = any(not CI_ONLY.match(path) for path in code)
    result = {"code": bool(code), "scenario_tests": scenario_tests, "bicep": bicep}
    for app, folder in APPS.items():
        result[app] = every_app or any(path.startswith(folder) for path in code)
    return result


if __name__ == "__main__":
    for name, changed in what_changed(sys.stdin.read().splitlines()).items():
        print(f"{name}={str(changed).lower()}")
