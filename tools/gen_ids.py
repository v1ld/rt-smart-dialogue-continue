# Builds the id list the mod ships: answers and lines that something outside their own conversation
# (or an action) asks about, and answers that hide another answer. Ids only, no game text.
# Usage: python3 -I gen_ids.py dialog.jsonl.gz out.txt "<game version>"
import sys, gzip, json, collections
B = {}
for line in gzip.open(sys.argv[1], 'rt', encoding='utf-8'):
    r = json.loads(line); j = json.loads(r['j'])
    if 'Data' not in j or j.get('Meta', {}).get('ShadowDeleted'): continue
    B[j['AssetId']] = (j['Data']['$type'].split(',')[-1].strip(), j['Data'])
def ref(x): return x[4:] if isinstance(x, str) and x.startswith('!bp_') else None
def refs(xs): return [r for r in (ref(x) for x in (xs or [])) if r]
def T(i): return B[i][0] if i in B else None
def D(i): return B[i][1]
def tn(o): return o.get('$type', '').split(',')[-1].strip()
def children(i):
    t = T(i)
    if t is None: return []
    d = D(i); r = []
    if t == 'BlueprintDialog': r += refs((d.get('FirstCue') or {}).get('Cues'))
    if t in ('BlueprintCue', 'BlueprintSequenceExit'): r += refs(d.get('Answers')) + refs((d.get('Continue') or {}).get('Cues'))
    if t == 'BlueprintAnswersList': r += refs(d.get('Answers'))
    if t == 'BlueprintAnswer': r += refs((d.get('NextCue') or {}).get('Cues'))
    if t == 'BlueprintCheck': r += [x for x in (ref(d.get('m_Success')), ref(d.get('m_Fail'))) if x]
    if t == 'BlueprintCueSequence': r += refs(d.get('Cues')) + ([ref(d.get('m_Exit'))] if ref(d.get('m_Exit')) else [])
    if t == 'BlueprintBookPage': r += refs(d.get('Cues')) + refs(d.get('Answers'))
    return r
member = collections.defaultdict(set)
for dg in [i for i in B if T(i) == 'BlueprintDialog']:
    seen = set(); st = [dg]
    while st:
        i = st.pop()
        if i in seen: continue
        seen.add(i); member[i].add(dg); st += children(i)
DLG = ('BlueprintAnswer', 'BlueprintCue', 'BlueprintAnswersList', 'BlueprintCheck', 'BlueprintCueSequence', 'BlueprintBookPage', 'BlueprintSequenceExit')
ACTION_FIELDS = ('OnSelect', 'OnShow', 'OnStop', 'OnCheckSuccessActions', 'OnCheckFailActions', 'OnCheckSuccess', 'OnCheckFail', 'StartActions', 'FinishActions', 'ReplaceActions')
FIELDS = ACTION_FIELDS + ('ShowConditions', 'SelectConditions', 'Conditions')
checked = set(); hides = set()
def scan(owner, o, infield):
    if isinstance(o, dict):
        n = tn(o); tg = None
        if n == 'AnswerSelected': tg = ref(o.get('m_Answer'))
        elif n == 'CueSeen': tg = ref(o.get('m_Cue'))
        if tg and tg != owner and tg in B:
            ot = T(owner)
            same = bool(member.get(owner, set()) & member.get(tg, set()))
            if ot == 'BlueprintPlayerUpgrader': pass     # save-repair scripts, not consequences
            elif ot not in DLG or not same or infield in ACTION_FIELDS: checked.add(tg)
            elif n == 'AnswerSelected' and o.get('Not') and ot in ('BlueprintAnswer', 'BlueprintAnswersList') and T(tg) == 'BlueprintAnswer': hides.add(tg)
        for k, v in o.items(): scan(owner, v, k if k in FIELDS else infield)
    elif isinstance(o, list):
        for v in o: scan(owner, v, infield)
for i, (t, d) in B.items(): scan(i, d, '')
with open(sys.argv[2], 'w') as f:
    f.write('# Game data version: %s. c = asked about from elsewhere, h = hides another answer.\n' % sys.argv[3])
    for x in sorted(checked): f.write('c ' + x + '\n')
    for x in sorted(hides - checked): f.write('h ' + x + '\n')
print(len(checked), len(hides - checked))
