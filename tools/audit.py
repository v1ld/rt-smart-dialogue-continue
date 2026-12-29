# Dialogue audit for the "Space picks harmless conversation" idea.
# Usage: python3 -I audit.py dialog.jsonl.gz enGB.json out_dir
import sys, gzip, json, collections, os, random

src, loc, out = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(out, exist_ok=True)
S = json.load(open(loc, encoding='utf-8'))['strings']

B = {}
for line in gzip.open(src, 'rt', encoding='utf-8'):
    r = json.loads(line); j = json.loads(r['j'])
    if 'Data' not in j: continue
    if j.get('Meta', {}).get('ShadowDeleted'): continue
    B[j['AssetId']] = (j['Data']['$type'].split(',')[-1].strip(), r['p'], j['Data'])

def ref(x): return x[4:] if isinstance(x, str) and x.startswith('!bp_') else None
def refs(xs): return [r for r in (ref(x) for x in (xs or [])) if r]
def T(i): return B[i][0] if i in B else None
def D(i): return B[i][2]
def text(i):
    k = D(i).get('Text', {}).get('m_Key') if i in B else None
    e = S.get(k) if k else None
    return (e or {}).get('Text', '') if e else ''
def tname(o): return o.get('$type', '').split(',')[-1].strip()

# Actions that only affect presentation, or are evaluators/containers, not game state.
COSMETIC = set('''PlayAnimationOneShot Play2DSound Play3DSound UnitLookAt SetMusicSoundState SetSoundState
CameraToPosition SpawnFx ControllableActionAnimatorSetState SetCutsceneAuraVisual PlayCutscene StopCutscene
Conditional IntConstant UnitFromSpawner PlayerCharacter CompanionInParty MapObjectFromScene LocatorPosition
UnitPosition DialogCurrentSpeaker LocatorOrientation PlayerStarship UnitGroupUnit RecruitedUnit LocatorReference
PartyUnit UnitsFromSpawnersInUnitGroup RunActionHolder EtudeStatus ObjectiveStatus CueSeen AnswerSelected FlagInRange
OrAndLogic FlagValue FlagUnlocked QuestStatus CheckPassed CheckFailed CheckConditionsHolder DialogSeen
PlayBark ShowBark FadeOut CameraFollowUnit'''.split())
# PlayCutscene / RunActionHolder are counted separately as "staging" because they can hide anything.
STAGING = {'PlayCutscene', 'StopCutscene', 'RunActionHolder'}

def action_types(al):
    res = set()
    def w(o):
        if isinstance(o, dict):
            n = tname(o)
            if n: res.add(n)
            for v in o.values(): w(v)
        elif isinstance(o, list):
            for v in o: w(v)
    w((al or {}).get('Actions', []))
    return res

def sm(d, f):
    x = d.get(f) or {}
    return x.get('Direction', 'None') != 'None'

def expand_answers(lst):
    """Answer ids shown for a list of answer-base refs (AnswersLists expanded)."""
    res = []
    for i in refs(lst):
        if T(i) == 'BlueprintAnswer': res.append(i)
        elif T(i) == 'BlueprintAnswersList': res += expand_answers(D(i).get('Answers'))
    return res

# ---- choice points: any node that shows answers
CP = {}  # node id -> [answer ids]
for i, (t, p, d) in B.items():
    if t in ('BlueprintCue', 'BlueprintSequenceExit', 'BlueprintBookPage'):
        a = expand_answers(d.get('Answers'))
        if a: CP[i] = a
home = collections.defaultdict(set)   # answer -> choice points showing it
for c, al in CP.items():
    for a in al: home[a].add(c)

# ---- follow what happens after an answer until the next choice point or the end
def follow(start_refs):
    """Returns (terminals, flags, cues_passed). terminals: set of choice-point ids or 'END'."""
    terms, flags, passed = set(), collections.Counter(), []
    seen = set()
    stack = list(start_refs)
    if not stack: terms.add('END')
    while stack:
        i = stack.pop()
        if i in seen: continue
        seen.add(i)
        t = T(i)
        if t is None: terms.add('END'); continue
        d = D(i)
        if t == 'BlueprintCue':
            passed.append(i)
            for f in ('OnShow', 'OnStop'):
                for n in action_types(d.get(f)):
                    if n in STAGING: flags['staging:' + n] += 1
                    elif n not in COSMETIC: flags['action:' + n] += 1
            if sm(d, 'SoulMarkShift'): flags['cue_conviction_shift'] += 1
            if i in CP: terms.add(i); continue
            nxt = refs((d.get('Continue') or {}).get('Cues'))
            if nxt: stack += nxt
            else: terms.add('END')
        elif t == 'BlueprintCheck':
            flags['skill_check'] += 1
            for f in ('OnCheckSuccessActions', 'OnCheckFailActions'):
                for n in action_types(d.get(f)):
                    if n not in COSMETIC: flags['action:' + n] += 1
            stack += [x for x in (ref(d.get('m_Success')), ref(d.get('m_Fail'))) if x]
        elif t == 'BlueprintCueSequence':
            stack += refs(d.get('Cues'))
            e = ref(d.get('m_Exit'))
            if e: stack.append(e)
            else: terms.add('END')
        elif t == 'BlueprintSequenceExit':
            if i in CP: terms.add(i); continue
            nxt = refs((d.get('Continue') or {}).get('Cues'))
            if nxt: stack += nxt
            else: terms.add('END')
        elif t == 'BlueprintBookPage':
            flags['book_page'] += 1; terms.add(i if i in CP else 'END')
        else:
            terms.add('END')
    return terms, flags, passed

# ---- dialog membership (reachability from each dialog)
member = collections.defaultdict(set)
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
dialogs = [i for i in B if T(i) == 'BlueprintDialog']
for dg in dialogs:
    seen = set(); st = [dg]
    while st:
        i = st.pop()
        if i in seen: continue
        seen.add(i); member[i].add(dg); st += children(i)
dtype = {dg: D(dg).get('Type') for dg in dialogs}

# ---- who checks later: every AnswerSelected / CueSeen / AnswerListShown in all blueprints
checked = collections.defaultdict(list)   # target id -> [(referrer id, where, negated, current_dialog_only)]
def scan(owner, o, where):
    if isinstance(o, dict):
        n = tname(o)
        tgt = None
        if n == 'AnswerSelected': tgt = ref(o.get('m_Answer'))
        elif n == 'CueSeen': tgt = ref(o.get('m_Cue'))
        elif n == 'AnswerListShown': tgt = ref(o.get('m_AnswersList'))
        if tgt: checked[tgt].append((owner, where, bool(o.get('Not')), bool(o.get('CurrentDialog'))))
        for k, v in o.items(): scan(owner, v, k if k in ('ShowConditions', 'SelectConditions', 'Conditions', 'OnSelect', 'OnShow', 'OnStop') and where == '' else where)
    elif isinstance(o, list):
        for v in o: scan(owner, v, where)
for i, (t, p, d) in B.items(): scan(i, d, '')

def check_kinds(targets, self_id, own_dialogs):
    """Classify later checks of an answer (and the lines it plays)."""
    kinds = collections.Counter()
    for tg in targets:
        for owner, where, neg, cur in checked.get(tg, []):
            if owner == self_id: continue
            ot = T(owner)
            same = bool(member.get(owner, set()) & own_dialogs)
            if not same or ot not in ('BlueprintAnswer', 'BlueprintCue', 'BlueprintAnswersList', 'BlueprintCheck', 'BlueprintCueSequence', 'BlueprintBookPage', 'BlueprintDialog'):
                kinds['outside:' + (ot or '?')] += 1
            elif ot == 'BlueprintDialog':
                kinds['dialog_actions_check_it'] += 1
            elif ot in ('BlueprintAnswer', 'BlueprintAnswersList'):
                kinds['same_dialog_answer_' + ('hidden_after' if neg else 'unlocked_by')] += 1
            else:
                kinds['same_dialog_line_varies'] += 1
    return kinds

# ---- classify every answer that is actually shown somewhere
rows = []
for a, (t, p, d) in B.items():
    if t != 'BlueprintAnswer' or a not in home: continue
    txt = text(a)
    own = []   # reasons on the answer itself
    if sm(d, 'SoulMarkShift'): own.append('conviction_shift')
    if sm(d, 'SoulMarkRequirement'): own.append('conviction_requirement')
    if (d.get('ShowCheck') or {}).get('Type', 'Unknown') != 'Unknown': own.append('shown_skill_check')
    if d.get('FakeChecks'): own.append('fake_check')
    if (d.get('SelectConditions') or {}).get('Conditions'): own.append('select_condition')
    if (d.get('CharacterSelection') or {}).get('SelectionType', 'Clear') != 'Clear': own.append('character_selection')
    at = action_types(d.get('OnSelect'))
    own += ['action:' + n for n in at if n not in COSMETIC and n not in STAGING]
    own += ['staging:' + n for n in at if n in STAGING]
    terms, flags, passed = follow(refs((d.get('NextCue') or {}).get('Cues')))
    homes = home[a]
    home_lists = set()
    ret = [x for x in terms if x != 'END' and a in CP[x]]
    other = [x for x in terms if x != 'END' and a not in CP[x]]
    # "same hub" also when the destination shares most of the answers with a home
    sibs = set()
    for h in homes: sibs |= set(CP[h])
    hub_like = [x for x in other if len(set(CP[x]) & sibs) >= max(2, len(CP[x]) // 2)]
    other = [x for x in other if x not in hub_like]
    if 'END' in terms and not ret and not other and not hub_like: dest = 'ends_dialogue'
    elif (ret or hub_like) and 'END' not in terms and not other: dest = 'returns_to_same_choices'
    elif other and not ret and not hub_like and 'END' not in terms:
        # sub-topic: the new choices contain an answer that leads back to our home choices
        back = False
        for x in other:
            for b in CP[x]:
                t2, _, _ = follow(refs((D(b).get('NextCue') or {}).get('Cues')))
                if any(y != 'END' and (y in homes or len(set(CP[y]) & sibs) >= max(2, len(CP[y]) // 2)) for y in t2): back = True
        dest = 'sub_topic' if back else 'moves_on'
    else: dest = 'mixed'
    own_d = member.get(a, set())
    ck = check_kinds([a] + passed, a, own_d)
    max_sibs = max(len(CP[h]) for h in homes)
    rows.append(dict(id=a, path=p, text=txt, own=own, chain=dict(flags), dest=dest, checks=dict(ck),
                     sibs=max_sibs, q=txt.rstrip(' "”’\'').endswith('?'), lines=len(passed),
                     dtypes=sorted({dtype[x] for x in own_d}) or ['orphan'],
                     book=any(T(h) == 'BlueprintBookPage' for h in homes),
                     has_show_cond=bool((d.get('ShowConditions') or {}).get('Conditions')),
                     dlc=p.startswith('DLC')))
json.dump(rows, open(os.path.join(out, 'answers.json'), 'w'))

# ---- report
R = []
def P(*a): R.append(' '.join(str(x) for x in a))
N = len(rows)
P('ANSWERS SHOWN SOMEWHERE:', N, ' dialogues:', len(dialogs))
P('by dialogue type:', collections.Counter(t for r in rows for t in r['dtypes']).most_common())
P('book-event answers:', sum(r['book'] for r in rows), ' empty text (system continue etc):', sum(not r['text'] for r in rows))
P('lone answer at its choice point:', sum(r['sibs'] == 1 for r in rows))
conv = [r for r in rows if not r['book'] and 'StarSystemEvent' not in r['dtypes'] and 'Book' not in r['dtypes'] and r['sibs'] > 1 and r['text']]
P('\nCONVERSATION ANSWERS WITH A REAL CHOICE (not book events, not lone, has text):', len(conv))
def harmful_own(r): return [x for x in r['own'] if not x.startswith('staging:')]
def harmful_chain(r): return [x for x in r['chain'] if x.startswith('action:') or x in ('skill_check', 'cue_conviction_shift', 'book_page')]
def outside(r): return [k for k in r['checks'] if k.startswith('outside:')]
P('destination:', collections.Counter(r['dest'] for r in conv).most_common())
tiers = collections.Counter(); reasons = collections.Counter()
for r in conv:
    why = []
    if harmful_own(r): why.append('own')
    if harmful_chain(r): why.append('chain')
    if r['dest'] != 'returns_to_same_choices': why.append('dest:' + r['dest'])
    r['why'] = why
    r['pass_core'] = not why
    r['staged'] = any(x.startswith('staging:') for x in r['own']) or any(x.startswith('staging:') for x in r['chain'])
    r['outside'] = outside(r)
    for x in harmful_own(r): reasons['answer ' + x] += 1
    for x in harmful_chain(r): reasons['after ' + x] += 1
core = [r for r in conv if r['pass_core']]
P('\nRULE (core): no consequence on the answer, none in the lines it plays, returns to the same choices')
P('  pass:', len(core), ' fail:', len(conv) - len(core))
P('  fail reasons (an answer can have several):', collections.Counter(tuple(r['why']) for r in conv if r['why']).most_common(12))
P('  top blocking reasons:'); [P('    ', k, v) for k, v in reasons.most_common(40)]
P('\nAMONG CORE PASSES:')
P('  with staging (cutscene / action holder) somewhere:', sum(r['staged'] for r in core))
P('  checked later OUTSIDE its own dialogue:', sum(bool(r['outside']) for r in core), collections.Counter(k for r in core for k in r['outside']).most_common())
P('  checked later inside the same dialogue:', collections.Counter(k for r in core for k in r['checks'] if not k.startswith('outside:')).most_common())
strict = [r for r in core if not r['staged'] and not r['outside']]
P('  STRICT pass (no staging, nothing outside checks it):', len(strict))
P('  ends with a question mark: core', sum(r['q'] for r in core), 'of', len(core), '; strict', sum(r['q'] for r in strict), 'of', len(strict))
P('\nQUESTION MARK vs RULE (conversation answers):')
for q in (True, False):
    sub = [r for r in conv if r['q'] == q]
    P('  question' if q else '  not a question', len(sub), 'core pass', sum(r['pass_core'] for r in sub),
      'own consequence', sum(bool(harmful_own(r)) for r in sub), 'conviction shift', sum('conviction_shift' in r['own'] for r in sub),
      'outside-checked', sum(bool(r['outside']) for r in sub))
P('\nFAILS ONLY BECAUSE OF DESTINATION (no consequence found):', collections.Counter(r['dest'] for r in conv if r['why'] and all(w.startswith('dest:') for w in r['why'])).most_common())
P('\nPER CHOICE POINT: how many of the conversation choice points have at least one core-pass answer')
cps = collections.Counter(); cpp = collections.Counter()
conv_ids = {r['id']: r for r in conv}
n_cp = n_with = 0; dist = collections.Counter()
for c, al in CP.items():
    rs = [conv_ids[a] for a in al if a in conv_ids]
    if len(rs) < 2: continue
    n_cp += 1; k = sum(r['pass_core'] for r in rs); n_with += k > 0; dist[min(k, 6)] += 1
P('  choice points:', n_cp, ' with >=1 pass:', n_with, ' passes per point:', sorted(dist.items()))
P('  lines played per core-pass answer:', sorted(collections.Counter(min(r['lines'], 8) for r in core).items()))

random.seed(7)
def sample(title, rs, n=25):
    P('\n--- SAMPLE:', title, '(%d total)' % len(rs))
    for r in random.sample(rs, min(n, len(rs))):
        extra = ','.join(harmful_own(r) + harmful_chain(r) + r['outside'])
        P('  [%s] %s  <%s>' % (r['dest'], r['text'][:150], extra))
sample('strict pass, question', [r for r in strict if r['q']])
sample('strict pass, NOT a question', [r for r in strict if not r['q']], 40)
sample('core pass but checked outside its dialogue', [r for r in core if r['outside']], 30)
sample('core pass with staging', [r for r in core if r['staged']], 15)
sample('question that FAILS for an own/chain consequence', [r for r in conv if r['q'] and (harmful_own(r) or harmful_chain(r))], 30)
sample('no consequence, ends dialogue', [r for r in conv if r['why'] == ['dest:ends_dialogue']], 20)
sample('no consequence, moves on', [r for r in conv if r['why'] == ['dest:moves_on']], 30)
sample('no consequence, sub-topic', [r for r in conv if r['why'] == ['dest:sub_topic']], 20)
sample('no consequence, mixed', [r for r in conv if r['why'] == ['dest:mixed']], 20)
open(os.path.join(out, 'report.txt'), 'w').write('\n'.join(R))
print('\n'.join(R))
