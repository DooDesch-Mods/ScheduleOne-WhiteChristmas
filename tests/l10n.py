"""Checks that every text a player sees has a translation in all seven files. Run: python -I tests/l10n.py"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
CODES = ['de', 'es', 'fr', 'it', 'ja', 'pt', 'zh']
STRING = r'"((?:[^"\\\n]|\\.)*)"'


def keys():
    found = set()
    for file in ROOT.rglob('*.cs'):
        if {'obj', 'bin', 'unity'} & set(file.relative_to(ROOT).parts): continue
        text = file.read_text(encoding='utf8')
        found |= set(re.findall(r'L10n\.T\(\s*' + STRING, text))
        found |= {b for a in re.findall(r'\?\s*L10n\.T\(.*', text) for b in re.findall(r'L10n\.T\(' + STRING, a)}
        if file.name in ('Reactions.cs', 'SantaNight.cs', 'NewYear.cs', 'Onlookers.cs'):
            for block in re.findall(r'(?:\[Mood\.\w+\] = new\[\] \{(.*?)\}|string\[\] \w+ =\s*(?:new\[\]\s*)?\{(.*?)\})', text, re.S):
                found |= set(re.findall(STRING, ''.join(block)))
        if file.name == 'Friends.cs':
            joined = re.sub(r'"\s*\+\s*"', '', text)
            found |= {s for s in re.findall(r'(?<!\$)' + STRING, joined) if ' ' in s and len(s) > 30}
    return {json.loads(f'"{k}"') for k in found}


wanted, bad = keys(), 0
for code in CODES:
    have = json.loads((ROOT / 'Localization' / f'{code}.json').read_text(encoding='utf8'))
    missing = sorted(wanted - have.keys())
    unused = sorted(have.keys() - wanted)
    holes = [k for k, v in have.items() if sorted(re.findall(r'\{\d\}', k)) != sorted(re.findall(r'\{\d\}', v)) or not v.strip()]
    ok = not missing and not holes
    bad += not ok
    print('PASS' if ok else 'FAIL', code, f'{len(have)} texts', *(f'\n  missing: {k!r}' for k in missing), *(f'\n  placeholder: {k!r}' for k in holes), *(f'\n  not in the code: {k!r}' for k in unused))
sys.exit(1 if bad else 0)
