"""Export the Windows prompt source for the native macOS app. No model calls."""
import argparse
import json
import pathlib
import re

root = pathlib.Path(__file__).resolve().parents[1]
source = (root / 'native/DictationInstructions.cs').read_text(encoding='utf-8')
literal = r'"(?:[^"\\]|\\.)*"'
expression = re.search(r'internal const string Restructure\s*=\s*((?:' + literal + r'\s*\+\s*)*' + literal + r')\s*;', source)
if expression is None:
    raise SystemExit('Could not parse the complete Windows prompt constant')
constant = expression.group(1)
system = ''.join(json.loads(s) for s in re.findall(literal, constant))
examples = [[json.loads(a), json.loads(b)] for a, b in re.findall(r'Add\(messages,\s*(' + literal + r'),\s*(' + literal + r')\);', source)]
assert system and len(examples) == 5
data = json.dumps({'system': system, 'examples': examples}, ensure_ascii=False, indent=2) + '\n'
target = root / 'shared/dictation.json'
parser = argparse.ArgumentParser()
parser.add_argument('--check', action='store_true')
args = parser.parse_args()
if args.check:
    if not target.exists() or target.read_text(encoding='utf-8') != data:
        raise SystemExit('Shared prompts are stale. Run python scripts/export-prompts.py')
else:
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(data, encoding='utf-8')
print('Shared dictation instructions match Windows source.')
