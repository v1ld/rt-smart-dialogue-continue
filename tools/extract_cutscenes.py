# Second pass over the modding template: cutscenes and what they run. Only needed by sim.py.
# Usage: python3 extract_cutscenes.py WhRtModificationTemplate.tar cutscenes.jsonl.gz
import sys, tarfile, json, gzip, re
src, out = sys.argv[1], sys.argv[2]
TYPE = re.compile(rb'"\$type"\s*:\s*"[^"]*,\s*(\w+)"')
kept = 0
with tarfile.open(src, 'r|') as tf, gzip.open(out, 'wt', encoding='utf-8') as o:
    for m in tf:
        if not m.isfile() or '/Blueprints/' not in m.name or not m.name.endswith('.jbp'): continue
        b = tf.extractfile(m).read()
        tm = TYPE.search(b)
        ty = tm.group(1).decode() if tm else '?'
        if ty in ('Cutscene', 'Gate', 'ActionsHolder') or ty.startswith('Command'):
            kept += 1
            o.write(json.dumps({'p': m.name.split('/Blueprints/', 1)[1], 'j': b.decode('utf-8', 'replace')}) + '\n')
print(kept, 'kept')
