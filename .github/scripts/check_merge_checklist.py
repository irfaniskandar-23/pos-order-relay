"""Whether a pull request may merge: every "Before merging" box ticked, and no decision left "Open" (ADR-0025 §10).

Usage: python .github/scripts/check_merge_checklist.py <GitHub event file>
The body is read from the event file, never from the command line, because anyone can write a
pull request's body. Each problem is printed as a GitHub error, and any problem fails the check.
"""
import json
import re
import sys

COMMENT = re.compile(r"<!--.*?-->", re.S)
HEADING = re.compile(r"^## ", re.M)
UNTICKED = re.compile(r"^\s*- \[ \] (.+)$", re.M)
TICKED = re.compile(r"^\s*- \[[xX]\] ", re.M)
OPEN = re.compile(r"^\s*- Open: (.+)$", re.M)


def sections(body):
    # Comments are dropped first, so the template's own examples never count.
    text = COMMENT.sub("", (body or "").replace("\r\n", "\n"))
    found = {}
    for part in HEADING.split(text)[1:]:
        title, _, content = part.partition("\n")
        found[title.strip()] = content
    return found


def problems(body):
    found = sections(body)
    result = []
    checklist = found.get("Before merging")
    if checklist is None:
        result.append('The "Before merging" section is missing.')
    elif not UNTICKED.search(checklist) and not TICKED.search(checklist):
        result.append('"Before merging" has no boxes.')
    else:
        result += [f"Not ticked: {item.strip()}" for item in UNTICKED.findall(checklist)]
    result += [f"Still open: {call.strip()}" for call in OPEN.findall(found.get("Decisions", ""))]
    return result


if __name__ == "__main__":
    with open(sys.argv[1], encoding="utf-8") as event_file:
        event = json.load(event_file)
    found = problems(event["pull_request"]["body"])
    for problem in found:
        print(f"::error::{problem}")
    if found:
        sys.exit(1)
    print("Every box is ticked, and no decision is open.")
