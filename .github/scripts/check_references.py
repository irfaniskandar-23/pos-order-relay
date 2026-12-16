"""Check that every project reference follows the rules in ADR-0024 §4.

Usage: python .github/scripts/check_references.py <repository root>
Each .csproj and .esproj belongs to the first zone whose folder matches its path. A project in a
folder with no zone fails, so a new folder can't slip past the rules unnoticed.
"""
import os
import pathlib
import sys
import xml.etree.ElementTree as ElementTree

SKIPPED_FOLDERS = {"bin", "obj", "node_modules", ".git"}
EVERY_ZONE = "every zone"

# (zone, folder, the zones it may reference). The first matching folder wins,
# so the mock POS must come before the other simulators, and the React page before the portal app.
ZONES = [
    ("order plane app", "order-plane/src/", ["shared"]),
    ("order plane tests", "order-plane/tests/", ["order plane app", "shared", "mock POS", "simulators"]),
    ("ops portal page", "ops-portal/src/web/", []),
    ("ops portal app", "ops-portal/src/", ["shared", "ops portal page"]),
    ("ops portal tests", "ops-portal/tests/", ["ops portal app", "shared", "mock POS", "simulators"]),
    ("mock POS", "simulators/MockPos/", ["shared"]),
    ("simulators", "simulators/", ["shared", "mock POS", "simulators"]),
    ("shared", "shared/", ["shared"]),
    ("aspire", "aspire/", EVERY_ZONE),
    ("infra", "infra/", []),
]


def zone_of(path):
    """The (zone, allowed) pair for a path relative to the root, or None if no rule covers it."""
    for name, folder, allowed in ZONES:
        # Windows file names ignore case, so a folder typed differently is still the same folder.
        if path.lower().startswith(folder.lower()):
            return name, allowed
    return None


def find_projects(root):
    projects = []
    for folder, subfolders, files in os.walk(root):
        subfolders[:] = [s for s in subfolders if s not in SKIPPED_FOLDERS]
        projects += [pathlib.Path(folder, f) for f in files if f.endswith((".csproj", ".esproj"))]
    return sorted(projects)


def references(project):
    tree = ElementTree.parse(project)
    # Older project files put every element in the MSBuild namespace, so match the bare name.
    return [e.get("Include", "") for e in tree.iter() if e.tag.rsplit("}", 1)[-1] == "ProjectReference"]


def check(root):
    """One plain message per problem. An empty list means every reference is allowed."""
    root = pathlib.Path(root).resolve()
    projects = find_projects(root)
    if not projects:
        return [f"No project files found under {root}. Is that the repository root?"]

    problems = []
    for project in projects:
        source = project.relative_to(root).as_posix()
        zone = zone_of(source)
        if zone is None:
            problems.append(f"{source} is in a folder with no rule in ADR-0024 §4. Add the rule there first.")
            continue
        name, allowed = zone
        for include in references(project):
            if "$(" in include:  # an MSBuild variable is only known during a build
                problems.append(f"{source} references {include}, which can't be resolved to a file.")
                continue
            # Visual Studio writes backslashes; GitHub's Linux runners need forward slashes.
            target_path = (project.parent / include.replace("\\", "/")).resolve()
            try:
                target = target_path.relative_to(root).as_posix()
            except ValueError:
                problems.append(f"{source} references {include}, which is outside the repository.")
                continue
            target_zone = zone_of(target)
            if allowed != EVERY_ZONE and (target_zone is None or target_zone[0] not in allowed):
                problems.append(
                    f"{source} references {target}: {name} may reference only {', '.join(allowed)} (ADR-0024 §4)")
    return problems


def main(root):
    problems = check(root)
    for problem in problems:
        print(problem)
    if problems:
        return 1
    print(f"{len(find_projects(pathlib.Path(root).resolve()))} projects checked: every reference is allowed.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
