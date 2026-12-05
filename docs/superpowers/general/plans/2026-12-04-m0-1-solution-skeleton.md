# M0.1 Solution skeleton: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The root solution builds green with every app from ADR-0024 as an empty project, and a script fails when a project references one it isn't allowed to.

**Architecture:** One solution, `PosOrderRelay.slnx`, at the root. Four root files hold what every project shares: `global.json` (the SDK), `Directory.Build.props` (the settings), `Directory.Build.targets` (the check that every project keeps the one .NET version) and `Directory.Packages.props` (the package versions). A standard-library Python script, next to the link check, enforces the reference rules.

**Tech Stack:** .NET 10 SDK, Azure Functions isolated worker (`Azure.Functions.Sdk`), ASP.NET Core, Python 3.10+ (`unittest`).

**Spec:** [M0.1 solution skeleton: design](../specs/2026-12-05-m0-1-solution-skeleton-design.md). It holds the decisions, their reasons and sources, and what is left out of this step. Read it first.

**Prerequisites:** the .NET 10 SDK and Python 3.10 or later. Nothing else: no Docker, Aspire or Functions Core Tools.

## Global Constraints

Every decision in the spec applies to every task. The ones a task most often touches:
- `global.json`: `"version": "10.0.100"`, `"rollForward": "latestFeature"`. SDK versions live only here.
- `Directory.Build.props` sets the .NET version once (`DotNetVersion`, `net10.0`), nullable, implicit usings and `TreatWarningsAsErrors` for every project. A `.csproj` never repeats them, and `Directory.Build.targets` fails the build if one sets its own .NET version.
- Package versions live only in `Directory.Packages.props`, at the latest stable release when the task runs. No `Version=` in any `.csproj`.
- Folders, names and references exactly as [ADR-0024](../../../adr/general/0024-monorepo-layout.md) §1 and §4 say.
- Template starter code only. No feature code and no folders inside an app: the code structure is [Q11](../../../open-questions.md).
- Work on the branch `chore/m0-1-solution-skeleton`, made from `main`. Conventional Commits.

## Review Focus

1. Visual Studio writes reference paths with backslashes, and the check must still read them on GitHub's Linux runners. Pinned by `test_visual_studio_backslash_paths_are_understood` (Task 1).
2. A project added in a folder the rules don't cover must fail, not pass unnoticed. Pinned by `test_a_project_in_a_folder_without_a_rule_fails` (Task 1).
3. The check pointed at the wrong folder must fail, not report "all fine". Pinned by `test_a_folder_with_no_projects_fails` (Task 1).
4. A reference the script can't resolve (an MSBuild variable, or a path outside the repo) must produce a message, not a crash or a pass. Pinned by two tests (Task 1).
5. A fresh clone must build with only the .NET 10 SDK and Python, without `local.settings.json` or anything else that isn't committed. Pinned by the fresh-clone step (Task 5).

---

### Task 1: The reference check

**Files:**
- Create: `.github/scripts/check_references.py`
- Create: `.github/scripts/test_check_references.py`

**Interfaces:**
- Produces: `check(root: pathlib.Path) -> list[str]`, one plain message per problem, where an empty list means every reference is allowed. Command line: `python .github/scripts/check_references.py <repository root>` prints `<n> projects checked: every reference is allowed.` and exits 0, or prints each problem and exits 1.

- [ ] **Step 1: Write the failing tests** in `.github/scripts/test_check_references.py`

```python
import os, pathlib, subprocess, sys, tempfile, unittest
from check_references import check

SCRIPT = pathlib.Path(__file__).with_name("check_references.py")
FUNCTIONS = "order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj"
UNIT_TESTS = "order-plane/tests/OrderPlane.UnitTests/OrderPlane.UnitTests.csproj"
PORTAL = "ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj"
ADMIN_API = "shared/AdminApi/AdminApi.csproj"
POS_API = "shared/PosApi/PosApi.csproj"
MOCK_POS = "simulators/MockPos/MockPos.csproj"
GRAB_ORDERS = "simulators/GrabOrders/GrabOrders.csproj"
GRAB_SIMULATOR = "simulators/GrabSimulator/GrabSimulator.csproj"
APP_HOST = "aspire/AppHost/AppHost.csproj"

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
                         (GRAB_SIMULATOR, GRAB_ORDERS), (APP_HOST, FUNCTIONS), (APP_HOST, PORTAL))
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
        self.assertIn("No .csproj", self.one_problem(pathlib.Path(tempfile.mkdtemp())))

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
```

- [ ] **Step 2: Run the tests and see them fail**

Run: `python -m unittest discover -s .github/scripts -v`
Expected: an error, `ModuleNotFoundError: No module named 'check_references'`

- [ ] **Step 3: Write `check(root: pathlib.Path) -> list[str]` and the command line in `.github/scripts/check_references.py`**

Find every `*.csproj` under `root`, skipping `bin`, `obj`, `node_modules` and `.git`. Read each `ProjectReference` `Include` with `xml.etree.ElementTree`, change `\` to `/`, and resolve it against the project's folder. Put each project in the first zone whose folder prefix matches, comparing case-insensitively:

| Zone | Folder prefix | May reference |
|---|---|---|
| order plane app | `order-plane/src/` | shared |
| order plane tests | `order-plane/tests/` | order plane app, shared, mock POS, simulators |
| ops portal app | `ops-portal/src/` | shared |
| ops portal tests | `ops-portal/tests/` | ops portal app, shared, mock POS, simulators |
| mock POS | `simulators/MockPos/` | shared |
| simulators | `simulators/` | shared, mock POS, simulators |
| shared | `shared/` | shared |
| aspire | `aspire/` | every zone |

Messages, with paths relative to the root and written with `/`:
- `{source} references {target}: {zone} may reference only {allowed} (ADR-0024 §4)`
- `{source} is in a folder with no rule in ADR-0024 §4. Add the rule there first.`
- `{source} references {include}, which can't be resolved to a file.` (any `Include` containing `$(`)
- `{source} references {include}, which is outside the repository.`
- `No .csproj files found under {root}. Is that the repository root?`

The file starts with a docstring giving the usage line, in the same style as `check_links.py`.

- [ ] **Step 4: Run the tests and see them pass**

Run: `python -m unittest discover -s .github/scripts -v`
Expected: `Ran 13 tests` … `OK`

- [ ] **Step 5: Commit**

```bash
git add .github/scripts/check_references.py .github/scripts/test_check_references.py
git commit -m "build: add the reference check for ADR-0024's rules"
```

### Task 2: Build settings, the solution and the shared contracts

**Files:**
- Create: `global.json`, `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, `PosOrderRelay.slnx`
- Create: `shared/SafeFields/SafeFields.csproj`, `shared/AdminApi/AdminApi.csproj`, `shared/PosApi/PosApi.csproj`

**Interfaces:**
- Produces: `PosOrderRelay.slnx` with solution folders named after the top-level folders. Every later task adds its projects to it.

- [ ] **Step 1: Write the four root files**

`global.json`:
```json
{
  "sdk": {
    "version": "10.0.100",
    "rollForward": "latestFeature"
  }
}
```

`Directory.Build.props`:
```xml
<Project>
  <PropertyGroup>
    <DotNetVersion>net10.0</DotNetVersion>
    <TargetFramework>$(DotNetVersion)</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

`Directory.Build.targets` (`BeforeBuild` makes the check run before anything compiles):
```xml
<Project>
  <!-- Read after each .csproj, so it sees the version the project really uses (ADR-0001). -->
  <Target Name="CheckDotNetVersion" BeforeTargets="BeforeBuild">
    <Error Condition="'$(TargetFramework)' != '$(DotNetVersion)' Or '$(TargetFrameworks)' != ''"
           Text="$(MSBuildProjectName) sets its own .NET version. Every project uses $(DotNetVersion), set once in Directory.Build.props (ADR-0001). Remove TargetFramework or TargetFrameworks from the .csproj." />
  </Target>
</Project>
```

`Directory.Packages.props`: `<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>` in a `PropertyGroup`, and an empty `ItemGroup` for the versions.

- [ ] **Step 2: Create the solution and the three libraries**

Run `dotnet new sln --name PosOrderRelay`. On the .NET 10 SDK this writes `PosOrderRelay.slnx`. For each of `SafeFields`, `AdminApi` and `PosApi`:
- run `dotnet new classlib --output shared/<Name>`;
- delete `Class1.cs`;
- remove the three properties `Directory.Build.props` now sets;
- run `dotnet sln PosOrderRelay.slnx add shared/<Name> --solution-folder shared`.

- [ ] **Step 3: Check that it builds**

Run: `dotnet --version`, then `dotnet build PosOrderRelay.slnx`
Expected: a version starting with `10.0.`, then `0 Warning(s)`, `0 Error(s)`

- [ ] **Step 4: Prove that a warning fails the build**

Add `shared/AdminApi/WarningCheck.cs` containing `internal static class WarningCheck { internal static void Run() { int unused; } }`. Run `dotnet build PosOrderRelay.slnx`.
Expected: FAIL with `error CS0168`. Then delete the file and build again: `0 Error(s)`.

- [ ] **Step 5: Prove that a project can't set its own .NET version**

In `shared/SafeFields/SafeFields.csproj`, add `<PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>`. Run `dotnet build PosOrderRelay.slnx`.
Expected: FAIL with `SafeFields sets its own .NET version`. Then remove the line and build again: `0 Error(s)`.

- [ ] **Step 6: Run the reference check**

Run: `python .github/scripts/check_references.py .`
Expected: `3 projects checked: every reference is allowed.`

- [ ] **Step 7: Commit**

```bash
git add global.json Directory.Build.props Directory.Build.targets Directory.Packages.props PosOrderRelay.slnx shared
git commit -m "build: add the root solution, shared build settings and the shared contracts"
```

### Task 3: The order plane's Function App

**Files:**
- Modify: `global.json`, `Directory.Packages.props`, `.gitignore`, `PosOrderRelay.slnx`
- Create: `order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj`, `Program.cs`, `host.json`; `Directory.Solution.targets`

**Interfaces:**
- Consumes: `shared/AdminApi`, `shared/PosApi` (Task 2).

The project's shape, and the Learn pages behind it, are in the spec.

- [ ] **Step 1: Pin the versions**

In `global.json`, add `"msbuild-sdks": { "Azure.Functions.Sdk": "<latest stable>" }`. In `Directory.Packages.props`, add `Microsoft.Azure.Functions.Worker` at its latest stable version. Look both up on nuget.org when the task runs.

- [ ] **Step 2: Write the project**

`OrderPlane.Functions.csproj`:
```xml
<Project Sdk="Azure.Functions.Sdk">
  <ItemGroup>
    <PackageReference Include="Microsoft.Azure.Functions.Worker" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\..\shared\AdminApi\AdminApi.csproj" />
    <ProjectReference Include="..\..\..\shared\PosApi\PosApi.csproj" />
  </ItemGroup>
</Project>
```

`Program.cs`:
```csharp
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.Build().Run();
```

`host.json`: `{ "version": "2.0" }`

Add `local.settings.json` to `.gitignore`. Run `dotnet sln PosOrderRelay.slnx add order-plane/src/OrderPlane.Functions --solution-folder order-plane`.

`Directory.Solution.targets`: the `_RecursiveGenerateFunctionsExtensionProject` target from [Learn: AZFW0108](https://learn.microsoft.com/azure/azure-functions/errors-diagnostics/msbuild-sdk-rules/azfw0108#how-to-fix), option 2, copied as-is, with a comment saying why. Without it, restoring the solution skips the Function App's after-restore step, and every clean build warns AZFW0108.

- [ ] **Step 3: Check that it builds**

Delete `order-plane/src/OrderPlane.Functions/obj` so the build starts clean. Run: `dotnet restore PosOrderRelay.slnx`, then `dotnet build PosOrderRelay.slnx --no-restore`
Expected: `0 Warning(s)`, `0 Error(s)`

- [ ] **Step 4: Run the reference check**

Run: `python .github/scripts/check_references.py .`
Expected: `4 projects checked: every reference is allowed.`

- [ ] **Step 5: Commit**

```bash
git add global.json Directory.Packages.props .gitignore PosOrderRelay.slnx order-plane Directory.Solution.targets
git commit -m "chore: add the empty order plane Function App"
```

### Task 4: The ops portal API and the simulators

**Files:**
- Create: `ops-portal/src/OpsPortal.Api/`, `simulators/MockPos/`, `simulators/GrabOrders/`, `simulators/GrabSimulator/`
- Modify: `PosOrderRelay.slnx`

**Interfaces:**
- Consumes: `shared/AdminApi`, `shared/SafeFields`, `shared/PosApi` (Task 2).

- [ ] **Step 1: Create the four projects**

| Project | Command | Then |
|---|---|---|
| `OpsPortal.Api` | `dotnet new web --output ops-portal/src/OpsPortal.Api` | reference `AdminApi`, `SafeFields` |
| `MockPos` | `dotnet new web --output simulators/MockPos` | reference `PosApi` |
| `GrabOrders` | `dotnet new classlib --output simulators/GrabOrders` | delete `Class1.cs` |
| `GrabSimulator` | `dotnet new console --output simulators/GrabSimulator` | reference `GrabOrders` |

`OpsPortal.Api` uses the empty web template, not the Web API one (the spec says why). In each `.csproj`, remove the three properties `Directory.Build.props` sets. Add references with `dotnet add <project> reference <project>`. Add each project to the solution with `--solution-folder ops-portal` or `--solution-folder simulators`.

- [ ] **Step 2: Check that it builds**

Run: `dotnet restore PosOrderRelay.slnx`, then `dotnet build PosOrderRelay.slnx --no-restore`
Expected: `0 Warning(s)`, `0 Error(s)`

- [ ] **Step 3: Prove that the check catches a forbidden reference**

Run `dotnet add ops-portal/src/OpsPortal.Api reference order-plane/src/OrderPlane.Functions`, then `python .github/scripts/check_references.py .`
Expected: exit 1, printing `ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj references order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj: …`
Then run `dotnet remove ops-portal/src/OpsPortal.Api reference order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj` (the folder alone isn't found by `remove`), and check again.
Expected: `8 projects checked: every reference is allowed.`

- [ ] **Step 4: Commit**

```bash
git add ops-portal simulators PosOrderRelay.slnx
git commit -m "chore: add the empty ops portal API and the simulators"
```

### Task 5: Commands in CLAUDE.md, and a fresh-clone check

**Files:**
- Modify: `CLAUDE.md` (the Git section)

- [ ] **Step 1: Add the commands**

After "Never push code that doesn't build." in `CLAUDE.md`'s Git section, add: `Before pushing code, run dotnet build PosOrderRelay.slnx and python .github/scripts/check_references.py . The check's own tests run with python -m unittest discover -s .github/scripts.` Put each command in backticks.

- [ ] **Step 2: Link check, then commit**

Run: `python .github/scripts/check_links.py .`
Expected: `all links and anchors resolve`

```bash
git add CLAUDE.md
git commit -m "docs: add the build and reference check commands to CLAUDE.md"
```

- [ ] **Step 3: Build a fresh clone**

Clone the branch into a temporary folder outside the repository, and in the clone run:
`dotnet restore PosOrderRelay.slnx`, `dotnet build PosOrderRelay.slnx --no-restore`, `python .github/scripts/check_references.py .` and `python -m unittest discover -s .github/scripts`.
Expected: `0 Warning(s)`, `0 Error(s)`, `8 projects checked: every reference is allowed.`, `OK`. Delete the temporary folder.
