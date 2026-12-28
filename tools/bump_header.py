# File: bump_header.py
# Description: Updates "Last edit date" and "Version" in the branding header of changed files, sized by lines changed versus git HEAD.
# Author: Jose-Jorge HERNANDEZ
# Company: N/A (personal open-source project, MIT licensed)
# Date: 2026-12-28
# Last edit date: 2026-12-28
# Version: 1.0.0
"""Usage: python tools/bump_header.py [YYYY-MM-DD]

Reads each modified tracked file's version from HEAD (so re-running never double-bumps)
and applies the project rule: 1-2 lines = patch, 3-49 = minor, 50+ = major.
"""
import datetime
import re
import subprocess
import sys


def git(*args):
    """Returns git output as text, always decoded as UTF-8."""
    return subprocess.run(["git", *args], capture_output=True, check=True).stdout.decode("utf-8", "replace")


today = sys.argv[1] if len(sys.argv) > 1 else datetime.date.today().isoformat()
version_re = re.compile(r"(\*{0,2}Version:\*{0,2}\s*)(\d+)\.(\d+)\.(\d+)")
date_re = re.compile(r"(\*{0,2}Last edit date:\*{0,2}\s*)\d{4}-\d{2}-\d{2}")

for row in git("diff", "HEAD", "--numstat", "--diff-filter=M").splitlines():
    added, removed, path = row.split("\t")
    if added == "-":  # binary file
        continue
    old_head = "\n".join(git("show", f"HEAD:{path}").splitlines()[:15])
    with open(path, encoding="utf-8", newline="") as handle:
        text = handle.read()
    # Only ever touch the header, never a "Version:" further down the file.
    cut = len("".join(text.splitlines(keepends=True)[:15]))
    head, body = text[:cut], text[cut:]
    old = version_re.search(old_head)
    if not old or not version_re.search(head):
        continue
    changed = max(int(added), int(removed))
    major, minor, patch = (int(old[i]) for i in (2, 3, 4))
    if changed >= 50:
        new = f"{major + 1}.0.0"
    elif changed >= 3:
        new = f"{major}.{minor + 1}.0"
    else:
        new = f"{major}.{minor}.{patch + 1}"
    head = version_re.sub(lambda m: m[1] + new, head, count=1)
    head = date_re.sub(lambda m: m[1] + today, head, count=1)
    with open(path, "w", encoding="utf-8", newline="") as handle:
        handle.write(head + body)
    print(f"{path}: {new}")
