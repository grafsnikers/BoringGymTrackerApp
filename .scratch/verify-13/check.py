# Механическая сверка ExerciseCatalog.cs с Exercise_list.json из коммита a10c738
# (тикет 13). Запуск из корня репо:
#   git show a10c738:src/GymTracker/Exercise_list.json > .scratch/verify-13/source.json
#   python -I .scratch/verify-13/check.py
import json, re, sys

src = json.load(open('.scratch/verify-13/source.json', encoding='utf-8'))
cs = open('src/GymTracker/Services/ExerciseCatalog.cs', encoding='utf-8').read()

entries = re.findall(r'new\("((?:[^"\\]|\\.)*)",\s*"((?:[^"\\]|\\.)*)",\s*\[(.*?)\],\s*\[(.*?)\]\)', cs, re.S)
def parse_list(s):
    return [m.group(1) for m in re.finditer(r'"((?:[^"\\]|\\.)*)"', s)]

assert len(entries) == len(src) == 40, (len(entries), len(src))
mismatches = []
for i, ((name, eng, syn, mus), e) in enumerate(zip(entries, src)):
    got = (name, eng, parse_list(syn), parse_list(mus))
    want = (e['name'], e['english_name'], e['synonyms'], e['muscle_group'])
    if got != want:
        mismatches.append((i, got, want))
if mismatches:
    for m in mismatches: print('MISMATCH', m)
    sys.exit(1)
print('OK: 40 entries, order and all fields match JSON from a10c738')