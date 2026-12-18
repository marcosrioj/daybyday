"""Fail on broken relative links without contacting external sites."""
import re
from pathlib import Path
from urllib.parse import unquote, urlsplit

root = Path(__file__).resolve().parents[1]
count = 0
for file in [root / 'README.md', *(root / 'docs').rglob('*.md')]:
    for value in re.findall(r'\]\(([^)]+)\)', file.read_text()):
        url = urlsplit(value)
        if url.scheme or not url.path:
            continue
        target = (file.parent / unquote(url.path)).resolve()
        assert target.is_relative_to(root) and target.exists(), (file, value)
        count += 1
print('Relative files checked', count)
