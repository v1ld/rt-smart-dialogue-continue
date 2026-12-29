# One pass over Owlcat's modding template (<game>/Modding/WhRtModificationTemplate.tar): keeps every
# blueprint that concerns dialogue, as one gzipped JSON-lines file. Game data: never commit the output.
# Usage: python3 extract.py WhRtModificationTemplate.tar dialog.jsonl.gz
import sys, tarfile, json, gzip, re
src, out = sys.argv[1], sys.argv[2]
KEEP = re.compile(rb'Blueprint(Dialog|Cue|Answer|AnswersList|CueSequence|Check|BookPage|SequenceExit)\b|AnswerSelected|CueSeen|AnswerListShown|DialogSeen')
n = kept = 0
with tarfile.open(src, 'r|') as tf, gzip.open(out, 'wt', encoding='utf-8') as o:
    for m in tf:
        if not m.isfile() or '/Blueprints/' not in m.name or not m.name.endswith('.jbp'): continue
        n += 1
        b = tf.extractfile(m).read()
        if KEEP.search(b):
            kept += 1
            o.write(json.dumps({'p': m.name.split('/Blueprints/', 1)[1], 'j': b.decode('utf-8', 'replace')}) + '\n')
print(n, 'blueprints read,', kept, 'kept')
