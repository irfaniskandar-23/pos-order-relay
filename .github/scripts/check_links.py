"""Check every relative link and anchor in the project's Markdown files.

Usage: python .github/scripts/check_links.py <repository root>
Anchors follow GitHub's rules: lowercase, punctuation dropped, spaces to hyphens,
duplicates numbered; explicit <a id="..."> anchors count too. Code fences are skipped.
"""
import pathlib
import re
import sys
from collections import Counter

root = pathlib.Path(sys.argv[1]).resolve()
LINK = re.compile(r"\]\(([^)\s]+)\)")
HEADING = re.compile(r"^(#{1,6})\s+(.*?)\s*#*\s*$")


def slug(text):
    text = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", text)  # a link in a heading keeps only its text
    text = text.strip().lower()
    text = re.sub(r"[^\w\- ]", "", text)
    return text.replace(" ", "-")


def strip_fences(lines):
    out, fence = [], None
    for line in lines:
        m = re.match(r"^\s*(```|~~~)", line)
        if m:
            fence = None if fence == m.group(1) else (fence or m.group(1))
            out.append("")
            continue
        out.append("" if fence else line)
    return out


anchors_cache = {}


def anchors(path):
    if path not in anchors_cache:
        seen, result = Counter(), set()
        lines = strip_fences(path.read_text(encoding="utf-8").split("\n"))
        for line in lines:
            m = HEADING.match(line)
            if m:
                s = slug(m.group(2))
                result.add(s if seen[s] == 0 else f"{s}-{seen[s]}")
                seen[s] += 1
            result.update(re.findall(r'<a id="([^"]+)"', line))
        anchors_cache[path] = result
    return anchors_cache[path]


errors, checked = [], 0
# node_modules holds other people's READMEs, installed by npm for the React page.
SKIPPED_FOLDERS = {".git", "node_modules"}
for md in sorted(p for p in root.rglob("*.md") if SKIPPED_FOLDERS.isdisjoint(p.parts)):
    for n, line in enumerate(strip_fences(md.read_text(encoding="utf-8").split("\n")), 1):
        for target in LINK.findall(line):
            if re.match(r"^[a-z]+:", target):
                continue
            checked += 1
            path, _, anchor = target.partition("#")
            dest = (md.parent / path).resolve() if path else md
            where = f"{md.relative_to(root).as_posix()}:{n}"
            if not dest.exists():
                errors.append(f"{where}: missing file {target}")
            elif anchor and dest.suffix == ".md" and anchor not in anchors(dest):
                errors.append(f"{where}: missing anchor {target}")

print(f"checked {checked} links")
print("\n".join(errors) if errors else "all links and anchors resolve")
sys.exit(1 if errors else 0)
