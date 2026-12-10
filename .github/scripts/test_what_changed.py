import pathlib, subprocess, sys, unittest
from what_changed import what_changed

SCRIPT = pathlib.Path(__file__).with_name("what_changed.py")
NOTHING = {"code": False, "scenario_tests": False, "bicep": False, "mock_pos": False, "order_plane": False,
           "ops_portal": False}

def expect(**changes):
    """NOTHING, with the given entries set. The scenario tests run whenever code changed, unless a test says otherwise."""
    return {**NOTHING, "scenario_tests": changes.get("code", False), **changes}

EVERY_APP = {"mock_pos": True, "order_plane": True, "ops_portal": True}

class WhatChanged(unittest.TestCase):
    def test_no_files_change_nothing(self):
        self.assertEqual(what_changed([]), NOTHING)

    def test_docs_and_markdown_change_nothing(self):
        self.assertEqual(what_changed(["docs/adr/README.md", "docs/product/prd.md", "README.md",
                                       "order-plane/NOTES.md"]), NOTHING)

    def test_each_app_folder_deploys_only_its_app(self):
        self.assertEqual(what_changed(["simulators/MockPos/Program.cs"]), expect(code=True, mock_pos=True))
        self.assertEqual(what_changed(["order-plane/src/OrderPlane.Functions/Alive.cs"]),
                         expect(code=True, order_plane=True))
        self.assertEqual(what_changed(["ops-portal/src/OpsPortal.Api/Program.cs"]),
                         expect(code=True, ops_portal=True))

    def test_shared_deploys_every_app_without_bicep(self):
        self.assertEqual(what_changed(["shared/PosApi/PosApi.csproj"]), expect(code=True, **EVERY_APP))

    def test_infra_runs_bicep_and_deploys_every_app(self):
        self.assertEqual(what_changed(["infra/main.bicep"]), expect(code=True, bicep=True, **EVERY_APP))

    def test_root_build_files_count_as_infra(self):
        for path in ["Directory.Build.props", "Directory.Packages.props", "global.json"]:
            with self.subTest(path):
                self.assertEqual(what_changed([path]), expect(code=True, bicep=True, **EVERY_APP))

    def test_code_that_is_never_deployed_deploys_nothing(self):
        self.assertEqual(what_changed(["simulators/GrabSimulator/Program.cs", "aspire/AppHost/AppHost.cs",
                                       ".github/workflows/deploy.yml"]), expect(code=True))

    def test_ci_only_changes_build_but_skip_the_scenario_tests(self):
        self.assertEqual(what_changed([".github/scripts/what_changed.py", ".github/CODEOWNERS", ".github/labeler.yml",
                                       ".github/workflows/pull-request-details.yml",
                                       ".github/workflows/merge-checklist.yml"]),
                         expect(code=True, scenario_tests=False))

    def test_what_the_scenario_tests_depend_on_runs_them(self):
        for path in [".github/actions/prepare-scenario-tests/action.yml", ".github/workflows/pull-request.yml",
                     ".github/workflows/deploy.yml"]:
            with self.subTest(path):
                self.assertEqual(what_changed([path]), expect(code=True))

    def test_a_new_ci_file_runs_the_scenario_tests_until_it_is_listed(self):
        self.assertEqual(what_changed([".github/workflows/something-new.yml"]), expect(code=True))

    def test_ci_only_changes_with_other_code_run_the_scenario_tests(self):
        self.assertEqual(what_changed([".github/labeler.yml", "aspire/AppHost/AppHost.cs"]), expect(code=True))

    def test_prints_github_outputs_from_paths_on_stdin(self):
        result = subprocess.run([sys.executable, SCRIPT], input="docs/x.md\nshared/PosApi/A.cs\n",
                                capture_output=True, text=True, check=True)
        self.assertEqual(result.stdout.splitlines(),
                         ["code=true", "scenario_tests=true", "bicep=false", "mock_pos=true", "order_plane=true",
                          "ops_portal=true"])

if __name__ == "__main__":
    unittest.main()
