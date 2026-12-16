import os, pathlib, subprocess, sys, tempfile, unittest
from check_references import check

SCRIPT = pathlib.Path(__file__).with_name("check_references.py")
FUNCTIONS = "order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj"
UNIT_TESTS = "order-plane/tests/OrderPlane.UnitTests/OrderPlane.UnitTests.csproj"
PORTAL = "ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj"
PAGE = "ops-portal/src/web/OpsPortal.Web.esproj"
ADMIN_API = "shared/AdminApi/AdminApi.csproj"
POS_API = "shared/PosApi/PosApi.csproj"
MOCK_POS = "simulators/MockPos/MockPos.csproj"
GRAB_ORDERS = "simulators/GrabOrders/GrabOrders.csproj"
GRAB_SIMULATOR = "simulators/GrabSimulator/GrabSimulator.csproj"
APP_HOST = "aspire/AppHost/AppHost.csproj"
INFRA = "infra/Infra.csproj"

def write_project(root, path, includes=()):
    """A .csproj whose ProjectReference Include values are written exactly as given."""
    refs = "".join(f'<ProjectReference Include="{i}" />' for i in includes)
    (root / path).parent.mkdir(parents=True, exist_ok=True)
    (root / path).write_text(f'<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>{refs}</ItemGroup></Project>')

def make_repo(*references):
    """Each reference is (from, to). Includes are written as Visual Studio writes them:
    relative to the referencing project, with backslashes."""
    root, projects = pathlib.Path(tempfile.mkdtemp()), {}
    for source, target in references:
        projects.setdefault(source, []).append(target)
        projects.setdefault(target, [])
    for path, targets in projects.items():
        parent = os.path.dirname(path)
        write_project(root, path, [os.path.relpath(t, parent).replace("/", "\\") for t in targets])
    return root

class AllowedReferences(unittest.TestCase):
    def test_references_the_rules_allow_pass(self):
        root = make_repo((PORTAL, ADMIN_API), (FUNCTIONS, POS_API), (MOCK_POS, POS_API),
                         (UNIT_TESTS, FUNCTIONS), (UNIT_TESTS, GRAB_ORDERS),
                         (GRAB_SIMULATOR, GRAB_ORDERS), (APP_HOST, FUNCTIONS), (APP_HOST, PORTAL),
                         (PORTAL, PAGE))
        self.assertEqual(check(root), [])

class ForbiddenReferences(unittest.TestCase):
    def assert_problems(self, root, count, *words):
        problems = check(root)
        self.assertEqual(len(problems), count, problems)
        for word in words:
            self.assertIn(word, problems[0])

    def test_products_never_reference_each_other(self):
        self.assert_problems(make_repo((PORTAL, FUNCTIONS)), 1, PORTAL, FUNCTIONS, "ADR-0024 §4")

    def test_tests_never_reference_the_other_product(self):
        self.assert_problems(make_repo((UNIT_TESTS, PORTAL)), 1, UNIT_TESTS, PORTAL)

    def test_deployed_code_never_references_the_simulators(self):
        self.assert_problems(make_repo((MOCK_POS, GRAB_ORDERS), (FUNCTIONS, GRAB_ORDERS)), 2)

    def test_shared_references_only_shared(self):
        self.assert_problems(make_repo((ADMIN_API, FUNCTIONS)), 1, ADMIN_API)

    def test_nothing_outside_aspire_references_it(self):
        self.assert_problems(make_repo((FUNCTIONS, APP_HOST)), 1, APP_HOST)

    def test_infra_references_no_project(self):
        self.assert_problems(make_repo((INFRA, ADMIN_API)), 1, INFRA)

    def test_the_react_page_references_no_project(self):
        self.assert_problems(make_repo((PAGE, ADMIN_API)), 1, PAGE)

    def test_only_the_portal_api_references_the_react_page(self):
        self.assert_problems(make_repo((FUNCTIONS, PAGE)), 1, FUNCTIONS, PAGE)

class ReviewFocus(unittest.TestCase):
    def one_problem(self, root):
        problems = check(root)
        self.assertEqual(len(problems), 1, problems)
        return problems[0]

    def test_visual_studio_backslash_paths_are_understood(self):
        root = make_repo((PORTAL, ADMIN_API))
        self.assertIn("\\", (root / PORTAL).read_text())
        self.assertEqual(check(root), [])

    def test_a_project_in_a_folder_without_a_rule_fails(self):
        root = pathlib.Path(tempfile.mkdtemp())
        write_project(root, "tools/Helper/Helper.csproj")
        problem = self.one_problem(root)
        self.assertIn("tools/Helper/Helper.csproj", problem)
        self.assertIn("no rule", problem)

    def test_a_folder_with_no_projects_fails(self):
        self.assertIn("No project files", self.one_problem(pathlib.Path(tempfile.mkdtemp())))

    def test_a_reference_that_cannot_be_resolved_fails_with_a_message(self):
        root = pathlib.Path(tempfile.mkdtemp())
        write_project(root, PORTAL, [r"$(RepoRoot)\shared\AdminApi\AdminApi.csproj"])
        self.assertIn("$(RepoRoot)", self.one_problem(root))

    def test_a_reference_outside_the_repository_fails(self):
        root = pathlib.Path(tempfile.mkdtemp())
        write_project(root, PORTAL, [r"..\..\..\..\elsewhere\Other.csproj"])
        self.assertIn("outside", self.one_problem(root))

class CommandLine(unittest.TestCase):
    def run_script(self, root):
        return subprocess.run([sys.executable, str(SCRIPT), str(root)], capture_output=True, text=True)

    def test_exit_code_0_and_a_summary_when_every_reference_is_allowed(self):
        result = self.run_script(make_repo((PORTAL, ADMIN_API)))
        self.assertEqual(result.returncode, 0)
        self.assertIn("2 projects checked", result.stdout)

    def test_exit_code_1_and_each_problem_when_one_is_not(self):
        result = self.run_script(make_repo((PORTAL, FUNCTIONS)))
        self.assertEqual(result.returncode, 1)
        self.assertIn(FUNCTIONS, result.stdout)
