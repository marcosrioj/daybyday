"""Check onboarding, guide coverage, local links, heading anchors and JSON examples offline."""

import json
import re
from pathlib import Path
from urllib.parse import unquote, urlsplit

root = Path(__file__).resolve().parents[1]
docs = root / "docs"
index = docs / "README.md"
onboarding = root / "AGENTS.md"
guides = set(docs.rglob("*.md"))
links = {}
count = 0
examples = 0


def headings(file):
    for title in re.findall(r"^#{1,6} (.+)$", file.read_text(encoding="utf-8"), re.MULTILINE):
        yield re.sub(r"[^\w -]", "", title.lower()).strip().replace(" ", "-")


for file in [root / "README.md", onboarding, *sorted(guides)]:
    links[file] = set()
    text = file.read_text(encoding="utf-8")
    for example in re.findall(r"^```json\n(.*?)^```$", text, re.MULTILINE | re.DOTALL):
        try:
            json.loads(example)
        except json.JSONDecodeError as error:
            raise AssertionError(f"Invalid JSON example in {file}: {error}") from error
        examples += 1
    for value in re.findall(r"\]\(([^)]+)\)", text):
        url = urlsplit(value)
        if url.scheme or url.netloc:
            continue
        target = (file.parent / unquote(url.path)).resolve() if url.path else file
        assert target.is_relative_to(root) and target.exists(), (file, value)
        if url.fragment and target.suffix == ".md":
            assert unquote(url.fragment) in headings(target), (file, value)
        links[file].add(target)
        count += 1

unlisted = guides - {index} - links[index]
assert not unlisted, f"Add the missing guides to docs/README.md: {unlisted}"
assert onboarding in links[root / "README.md"]
for guide in (
    index,
    docs / "execution-guide.md",
    docs / "behavior-change-playbook.md",
    docs / "backend/patterns.md",
    docs / "backend/tools/migration-tool.md",
    docs / "quality/local-verification.md",
):
    assert guide in links[onboarding], f"Missing from AGENTS.md: {guide}"
print(
    f"Verified agent onboarding, {len(guides)} guides, {count} relative links "
    f"and {examples} JSON examples."
)
