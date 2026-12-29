# Plays every conversation by the agreed Space rules and reports where Space stops.
# Usage: python3 -I sim.py dialog.jsonl.gz enGB.json out_dir
# Approximations: conditions on quests/flags/companions are assumed true; "answer selected" and
# "line seen" conditions are evaluated against the simulated play. A simulated player takes over
# whenever Space has no candidate: they pick the topmost answer that still has something unused.
import sys, gzip, json, collections, os, random

src, loc, out = sys.argv[1], sys.argv[2], sys.argv[3]
S = json.load(open(loc, encoding='utf-8'))['strings']
B = {}
for line in gzip.open(src, 'rt', encoding='utf-8'):
    r = json.loads(line); j = json.loads(r['j'])
    if 'Data' not in j or j.get('Meta', {}).get('ShadowDeleted'): continue
    B[j['AssetId']] = (j['Data']['$type'].split(',')[-1].strip(), r['p'], j['Data'])
def ref(x): return x[4:] if isinstance(x, str) and x.startswith('!bp_') else None
def refs(xs): return [r for r in (ref(x) for x in (xs or [])) if r]
def T(i): return B[i][0] if i in B else None
def D(i): return B[i][2]
def text(i):
    k = (D(i).get('Text') or {}).get('m_Key')
    return (S.get(k) or {}).get('Text', '') if k else ''
def tname(o): return o.get('$type', '').split(',')[-1].strip()

COSMETIC = set('''PlayAnimationOneShot Play2DSound Play3DSound UnitLookAt SetMusicSoundState SetSoundState
CameraToPosition SpawnFx ControllableActionAnimatorSetState SetCutsceneAuraVisual
Conditional IntConstant UnitFromSpawner PlayerCharacter CompanionInParty MapObjectFromScene LocatorPosition
UnitPosition DialogCurrentSpeaker LocatorOrientation PlayerStarship UnitGroupUnit RecruitedUnit LocatorReference
PartyUnit UnitsFromSpawnersInUnitGroup EtudeStatus ObjectiveStatus CueSeen AnswerSelected FlagInRange
OrAndLogic FlagValue FlagUnlocked QuestStatus CheckPassed CheckFailed CheckConditionsHolder DialogSeen'''.split())
CS = {}
for line in gzip.open(sys.argv[4], 'rt', encoding='utf-8'):
    r = json.loads(line); j = json.loads(r['j'])
    if 'Data' not in j or j.get('Meta', {}).get('ShadowDeleted'): continue
    CS[j['AssetId']] = (j['Data']['$type'].split(',')[-1].strip(), j['Data'])
CMD_OK = set('''CommandDelay CommandUnitPlayCutsceneAnimation CommandMoveUnit CommandControlCamera CommandBarkUnit
CommandUnitLookAt CommandFadeout CommandBarkEntity CommandAddFogOfWarRevealer CommandActivateGate CommandCameraFollow
CommandPlayTimeline CommandMoveCamera CommandCameraShake CommandFadeoutAdvanced CommandUnitAnimationCoverBlocker
CommandMoveByPath CommandStopUnit CommandInstantiatePrefab CommandMarkHiddenSpan CommandMarkUntargetableSpan
CommandMarkUnitControlled CommandMarkOnPlatform CommandMarkPartyHiddenSpan CommandMarkPartyOnPlatform
CommandMarkOnElevatorSpan CommandMarkPartyOnElevatorSpan CommandSaveFogOfWar CommandIgnoreCombat'''.split())
_cache = {}
def raw(al_list):
    res = set()
    def w(o):
        if isinstance(o, dict):
            n = tname(o)
            if n == 'PlayCutscene': res.update(cutscene(ref(o.get('m_Cutscene'))))
            elif n == 'RunActionHolder':
                h = ref(o.get('Holder'))
                res.update(raw((CS[h][1].get('Actions') or {}).get('Actions', [])) if h in CS else {'holder_unknown'})
            elif n: res.add(n)
            for v in o.values(): w(v)
        elif isinstance(o, list):
            for v in o: w(v)
    w(al_list)
    return res
def cutscene(i):
    if i in _cache: return _cache[i]
    _cache[i] = set()
    if i not in CS: _cache[i] = {'cutscene_unknown'}; return _cache[i]
    res = set(); seen = set(); st = [i]
    while st:
        x = st.pop()
        if x in seen or x not in CS: continue
        seen.add(x); t, d = CS[x]
        if t in ('Cutscene', 'Gate'):
            for tr in d.get('m_Tracks', []):
                st += refs(tr.get('m_Commands'))
                if ref(tr.get('m_EndGate')): st.append(ref(tr.get('m_EndGate')))
            for f in ('OnStopped', 'OnFinished'): res |= raw((d.get(f) or {}).get('Actions', []))
        elif t == 'CommandAction': res |= raw((d.get('Action') or {}).get('Actions', []))
        elif t not in CMD_OK: res.add('cmd:' + t)
    _cache[i] = res
    return res
def acts(al):
    return {n for n in raw((al or {}).get('Actions', [])) if n not in COSMETIC and n != 'StopCutscene'}
def sm(d, f): return (d.get(f) or {}).get('Direction', 'None') != 'None'

# answers that make another answer disappear once picked
hides = set()
for i, (t, p, d) in B.items():
    if t in ('BlueprintAnswer', 'BlueprintAnswersList'):
        def w(o):
            if isinstance(o, dict):
                if tname(o) == 'AnswerSelected' and o.get('Not') and ref(o.get('m_Answer')) != i: hides.add(ref(o.get('m_Answer')))
                for v in o.values(): w(v)
            elif isinstance(o, list):
                for v in o: w(v)
        w(d.get('ShowConditions') or d.get('Conditions') or {})

class Sim:
    def __init__(self): self.used = set(); self.seen = set()
    def cond(self, c):
        if not c: return True
        if 'Conditions' in c and 'Operation' in c:
            rs = [self.cond(x) for x in c['Conditions']]
            if not rs: return True
            return all(rs) if c['Operation'] == 'And' else any(rs)
        n = tname(c)
        if n == 'AnswerSelected': v = ref(c.get('m_Answer')) in self.used
        elif n == 'CueSeen': v = ref(c.get('m_Cue')) in self.seen
        else: return True
        return (not v) if c.get('Not') else v
    def can_show(self, i):
        d = D(i)
        if d.get('ShowOnce') and (i in self.used or i in self.seen): return False
        return self.cond(d.get('ShowConditions') or d.get('Conditions'))
    def shown(self, lst):
        res = []
        for i in refs(lst):
            if T(i) == 'BlueprintAnswer':
                if self.can_show(i): res.append(i)
            elif T(i) == 'BlueprintAnswersList':
                if self.cond(D(i).get('Conditions')): res += self.shown(D(i).get('Answers'))
        return res
    def select(self, cs):
        for i in refs((cs or {}).get('Cues')):
            if T(i) and self.can_show(i): return i
        return None
    def walk(self, start, mark=False):
        """Follow lines from a cue selection result to the next choices. Returns (node or None, flags)."""
        flags = set(); i = start; guard = 0
        while i and guard < 200:
            guard += 1
            t = T(i); d = D(i)
            if t == 'BlueprintCue':
                if mark: self.seen.add(i)
                fl = acts(d.get('OnShow')) | acts(d.get('OnStop'))
                flags |= fl
                if sm(d, 'SoulMarkShift'): flags.add('conviction')
                a = self.shown(d.get('Answers'))
                if a: return (i, a), flags
                i = self.select(d.get('Continue'))
            elif t == 'BlueprintCheck':
                flags.add('skill_check'); i = ref(d.get('m_Success'))
            elif t == 'BlueprintCueSequence':
                for c in refs(d.get('Cues')):
                    if T(c) == 'BlueprintCue' and self.can_show(c):
                        if mark: self.seen.add(c)
                        flags |= acts(D(c).get('OnShow')) | acts(D(c).get('OnStop'))
                i = ref(d.get('m_Exit'))
            elif t == 'BlueprintSequenceExit':
                a = self.shown(d.get('Answers'))
                if a: return (i, a), flags
                i = self.select(d.get('Continue'))
            elif t == 'BlueprintBookPage':
                flags.add('book_page'); return None, flags
            else: return None, flags
        return None, flags
    def dest(self, a, mark=False):
        return self.walk(self.select(D(a).get('NextCue')), mark)
    def harmless(self, a):
        d = D(a); why = []
        if sm(d, 'SoulMarkShift') or sm(d, 'SoulMarkRequirement'): why.append('conviction')
        if (d.get('ShowCheck') or {}).get('Type', 'Unknown') != 'Unknown' or d.get('FakeChecks'): why.append('skill check')
        if (d.get('SelectConditions') or {}).get('Conditions'): why.append('select condition')
        if (d.get('CharacterSelection') or {}).get('SelectionType', 'Clear') != 'Clear': why.append('character pick')
        x = acts(d.get('OnSelect'))
        _, fl = self.dest(a)
        x |= fl
        if x & {'cutscene_unknown', 'holder_unknown'}: why.append('cutscene not readable')
        if x - {'cutscene_unknown', 'holder_unknown'}: why.append('game action'); ACT.update(x)
        if a in hides: why.append('hides another answer')
        tx = text(a).lstrip()
        if tx.startswith('[') and not os.environ.get('BRACKETS_OK'): why.append('bracketed action')
        if not tx: why.append('no text')
        return why

def key(node): return frozenset(node[1])
def same(n1, k): return n1 is not None and (key(n1) == k or len(key(n1) & k) * 2 > max(len(k), len(key(n1))))

def remaining(sim, a, stack_keys, visited):
    """Is anything unused behind answer a (not counting ways back up or out)?"""
    n, _ = sim.dest(a)
    if n is None or any(same(n, k) for k in stack_keys): return False
    k = key(n)
    if k in visited: return False
    visited.add(k)
    for b in n[1]:
        nb, _ = sim.dest(b)
        up = nb is None or any(same(nb, s) for s in stack_keys)
        if b not in sim.used:
            if not up: return True
        elif not up and not same(nb, k) and remaining(sim, b, stack_keys + [k], visited): return True
    return False

def leads_back(sim, n, cur_key, visited, depth=0):
    if n is None: return False
    if same(n, cur_key): return True
    k = key(n)
    if k in visited or depth > 12: return False
    visited.add(k)
    return any(leads_back(sim, sim.dest(b)[0], cur_key, visited, depth + 1) for b in n[1])

def unused(sim, a, stack_keys):
    return a not in sim.used or remaining(sim, a, stack_keys, set())

def candidate(sim, node, stack_keys):
    """Returns (answer, rule, info) or (None, None, reason)."""
    cur = key(node)
    un = [a for a in node[1] if unused(sim, a, stack_keys)]
    info = {}
    for a in un:
        why = sim.harmless(a)
        n, _ = sim.dest(a)
        if n is None: kind = 'ends'
        elif same(n, cur): kind = 'aside'
        elif any(same(n, k) for k in stack_keys[:-1]): kind = 'up'
        elif leads_back(sim, n, cur, set()): kind = 'subtopic'
        else: kind = 'onward'
        info[a] = (why, kind)
    for a in un:
        why, kind = info[a]
        if not why and kind in ('aside', 'subtopic'): return a, 'next harmless ' + kind, info
    if len(un) == 1 and not info[un[0]][0]: return un[0], 'last line: ' + info[un[0]][1], info
    return None, None, info

ACT = collections.Counter()
stats = collections.Counter(); stuck = collections.Counter(); block = collections.Counter()
loops = []; per_dialog = []; examples = collections.defaultdict(list)
random.seed(5)
dialogs = [i for i in B if T(i) == 'BlueprintDialog' and D(i).get('Type') == 'Common']
for dg in dialogs:
    sim = Sim()
    node, _ = sim.walk(sim.select(D(dg).get('FirstCue')), mark=True)
    stack = []; sp = hu = 0; steps = 0; consec = 0; last_used = 0
    while node and steps < 400:
        steps += 1
        k = key(node)
        # maintain the stack of lists seen in this conversation
        for idx, s in enumerate(stack):
            if same(node, s): stack = stack[:idx]; break
        stack.append(k)
        if len(node[1]) == 1 and not text(node[1][0]):      # plain Continue
            a = node[1][0]; sim.used.add(a); node, _ = sim.dest(a, mark=True); continue
        a, rule, info = candidate(sim, node, stack)
        if a:
            sp += 1; stats['space: ' + rule] += 1; consec += 1
            if len(examples[rule]) < 400: examples[rule].append((text(a), [text(b) for b in node[1] if b != a and b not in sim.used][:4]))
        else:
            consec = 0
            un = [x for x in node[1] if x in info]
            if not un: stats['conversation exhausted (only used lines left)'] += 1; break
            kinds = sorted({('harmless ' + info[x][1]) if not info[x][0] else 'not harmless' for x in un})
            stuck[(len(un) if len(un) < 4 else '4+', tuple(kinds))] += 1
            for x in un:
                for w in info[x][0]: block[w] += 1
            a = un[0]; hu += 1; stats['player picks'] += 1
        new = a not in sim.used
        sim.used.add(a)
        if a and rule and not new and consec > 6 and len(sim.used) == last_used:
            loops.append((B[dg][1], text(a))); break
        last_used = len(sim.used) if new else last_used
        if new: consec = 0 if not rule else consec
        node, _ = sim.dest(a, mark=True)
    if steps >= 400: stats['step cap hit'] += 1
    per_dialog.append((sp, hu))

R = []
def P(*a): R.append(' '.join(str(x) for x in a))
P('conversations played:', len(dialogs))
P('with at least one numbered choice:', sum(1 for s, h in per_dialog if s + h), ' where Space made at least one pick:', sum(1 for s, h in per_dialog if s))
tot_s = sum(s for s, h in per_dialog); tot_h = sum(h for s, h in per_dialog)
P('picks by Space:', tot_s, ' picks left to the player:', tot_h, ' Space share: %.0f%%' % (100 * tot_s / max(1, tot_s + tot_h)))
for k, v in stats.most_common(): P('  ', k, v)
P('\nWHY SPACE HAD NO CANDIDATE (unused answers on screen, their kinds):')
for k, v in stuck.most_common(25): P('  ', v, k)
P('\nWHAT MADE ANSWERS NOT HARMLESS at those moments:', block.most_common())
P('\nGAME ACTIONS SEEN (top):', ACT.most_common(30))
P('\nLOOPS (Space repeating without new lines):', len(loops))
for l in loops[:15]: P('  ', l)
for rule, ex in sorted(examples.items()):
    P('\n--- SAMPLE', rule, '(first 400 kept)')
    for tx, others in random.sample(ex, min(12, len(ex))):
        P('   SPACE:', tx[:110]);
        if rule.startswith('last'): P('       (other unused on screen: %d)' % len(others))
open(os.path.join(out, 'sim-report.txt'), 'w').write('\n'.join(R))
print('\n'.join(R))

if len(sys.argv) > 5:   # trace one conversation
    want = sys.argv[5]
    for dg in dialogs:
        if want not in B[dg][1]: continue
        sim = Sim(); node, _ = sim.walk(sim.select(D(dg).get('FirstCue')), mark=True); stack = []
        for step in range(40):
            if not node: print('END'); break
            for idx, s in enumerate(stack):
                if same(node, s): stack = stack[:idx]; break
            stack.append(key(node))
            a, rule, info = candidate(sim, node, stack)
            print('--- depth', len(stack))
            for b in node[1]: print('   ', 'x' if b in sim.used else ' ', ('*' if b == a else ' '), text(b)[:70], info.get(b, ''))
            if not a:
                un = [x for x in node[1] if x in info]
                if not un: break
                a = un[0]; print('   player picks', text(a)[:50])
            else: print('   SPACE', rule)
            sim.used.add(a); node, _ = sim.dest(a, mark=True)
