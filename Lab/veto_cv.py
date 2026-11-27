"""
The open-set probe as a VETO over the shipped probe (docs/PLAN.md, "The veto", limits written 2026-11-27 before any number).
The shipped probe names the sound as now. If that name reaches the radar (gunfire, agroed infected, gas strike, heli crash) and the
open-set probe's top class is a kind of sound that is no threat, at probability at least v, the sound gets no name.
Steps:
  1. Whole-gun folds as Lab/open_cv.py (5 folds, balanced, lab weight 3, L2 1e-4): every clip's open-set probabilities from a model
     that never saw it (held-out guns from their fold, validation and test kinds from fold 0; no fold ever trains test kinds).
  2. Choose v on validation kinds and the non-test guns only: the smallest v where unseen guns lose no more than 2 points, both levels.
  3. Read once: test kinds and test guns (fold 0), ESC-50 (the model fitted on everything, as would ship).
  4. Write replay_veto_s0.jsonl beside each lab run's shipped replay (_g), for Lab/phase_gates7.py and the attack checks.
Usage: veto_cv.py [v to force, skips the choice]
"""
import glob, json, os, sys, time, csv
import numpy as np
from scipy.optimize import minimize
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from open_data import BANK, CLASSES, GUNLIKE, bank

FOLDS, POWER, LAB, L2 = 5, 1.0, 3.0, 1e-4
K, DIM = len(CLASSES), 512
SHIP_JSON = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "AssistZ", "wwwroot", "models", "sound-probe.json")
RUNS = "D:/users/tj/Projects/AssistZ/Lab/runs/sniper_"
GRID = [0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 0.95]
# Sources that are no threat. Thunder, explosion, other and the threat classes never veto. Nor do weather and ambience: they are
# backgrounds, not sources, and a real sound under rain comes out "weather" (v1, 2026-11-27: of 35 events vetoed on the lab replays,
# 20 were real agroed infected and 5 real shots vetoed by weather or ambience, in rain). Chosen after reading those replays, so they
# no longer test it.
NO_THREAT = ["footsteps", "voice", "player_action", "animal", "door", "birds", "water", "world_object", "vehicle", "music", "gun_handling", "infected_voice"]
# Which no-threat kinds may veto each shipped name. An infected's voice must not veto "infected, agroed".
VETO = {"gunfire": set(NO_THREAT), "gas_strike": set(NO_THREAT), "heli_crash": set(NO_THREAT), "infected_attack": set(NO_THREAT) - {"infected_voice"}}

rows, emb, y, sp, names, subs = bank()
lab = np.load(os.path.join(BANK, "open_lab.npz"))
lx, ly = lab["X"].astype(np.float64), np.array([CLASSES.index(c) for c in lab["y"]])


def fit(mask):
    Xb = emb[mask].reshape(-1, DIM).astype(np.float64)
    X = np.concatenate([Xb, lx])
    Y = np.concatenate([np.repeat(y[mask], emb.shape[1]), ly])
    src = np.concatenate([np.ones(len(Xb)), LAB * np.ones(len(ly))])
    count = np.array([src[Y == i].sum() for i in range(K)])
    w = src * np.maximum(count[Y], 1) ** -POWER
    w /= w.sum()
    n = len(Y)
    O = np.zeros((n, K))
    O[np.arange(n), Y] = 1

    def loss(v):
        A, B = v[:K * DIM].reshape(K, DIM), v[K * DIM:]
        z = X @ A.T + B
        m = z.max(axis=1, keepdims=True)
        l = float((w * (m[:, 0] + np.log(np.exp(z - m).sum(axis=1)) - z[np.arange(n), Y])).sum()) + 0.5 * L2 * float((A * A).sum())
        p = np.exp(z - m)
        p /= p.sum(axis=1, keepdims=True)
        r = (p - O) * w[:, None]
        return l, np.concatenate([(r.T @ X + L2 * A).ravel(), r.sum(axis=0)])

    res = minimize(loss, np.zeros(K * DIM + K), jac=True, method="L-BFGS-B", options=dict(maxiter=400, maxcor=20))
    return res.x[:K * DIM].reshape(K, DIM), res.x[K * DIM:]


def probs(A, B, e):
    z = e @ A.T + B
    z -= z.max(axis=-1, keepdims=True)
    p = np.exp(z)
    return p / p.sum(axis=-1, keepdims=True)


# The shipped probe, as the app runs it on a sound away from centre (own classes cannot win).
ship = json.load(open(SHIP_JSON))
SC = ship["Classes"]
SW, SB = np.array(ship["Weights"]).reshape(len(SC), -1), np.array(ship["Bias"])
SOWN = [i for i, c in enumerate(SC) if c.startswith("own_")]


def shipped(e):
    p = probs(SW, SB, e)
    p[..., SOWN] = -1
    return np.array(SC)[p.argmax(axis=-1)]


def vetoed(shipname, p, v):
    """True where the open-set probe vetoes the shipped name at bar v. p: [n, K] open-set probabilities."""
    top = p.argmax(axis=-1)
    conf = p[np.arange(len(p)), top]
    out = np.zeros(len(p), bool)
    for name, allowed in VETO.items():
        idx = [CLASSES.index(c) for c in allowed]
        out |= (shipname == name) & np.isin(top, idx) & (conf >= v)
    return out


GUNG = ["gunshot", "gunshot silenced", "gun tail", "gun handling", "gun unclear"]
isgun = np.isin(names, GUNG) & np.array([not r["path"].lower().startswith("tails/") for r in rows])
guns = sorted(set(subs[isgun & (sp != "test")].tolist()), key=lambda g: __import__("hashlib").sha1(g.encode()).hexdigest())
fold_of = {g: i % FOLDS for i, g in enumerate(guns)}
P = np.full((len(rows), 2, K), np.nan)
t0 = time.time()
for f in range(FOLDS):
    held = isgun & np.isin(subs, [g for g in guns if fold_of[g] == f])
    train = (y >= 0) & (sp != "test") & ~held & ~((sp == "val") & ~isgun)
    A, B = fit(train)
    pf = probs(A, B, emb.astype(np.float64))
    P[held] = pf[held]
    if f == 0:
        other = ((sp == "val") & ~isgun) | (sp == "test")
        P[other] = pf[other]
    print(f"fold {f}: {time.time() - t0:.0f} s", flush=True)
S = shipped(emb.astype(np.float64))     # [N, 2]


def table(part, v):
    """Shipped and veto rates on a part (val or test), both levels."""
    out = []
    for lv in range(2):
        s = S[:, lv]
        p = P[:, lv]
        ok = ~np.isnan(p[:, 0])
        k = part & ok
        vet = np.zeros(len(s), bool)
        if v is not None:
            vet[k] = vetoed(s[k], p[k], v)
        named = np.where(vet, "none", s)
        notgun = k & ((~isgun & ~np.isin(names, list(GUNLIKE))) | (isgun & (names == "gun handling")))
        notinf = k & ~np.isin(names, ["infected voice", "infected movement"])
        notart = k & ~np.isin(names, ["artillery", "explosion"])
        shots = k & isgun & (names == "gunshot")
        out.append(dict(false_gun=100 * (named[notgun] == "gunfire").mean(), false_agro=100 * (named[notinf] == "infected_attack").mean(),
                        false_gas=100 * (named[notart] == "gas_strike").mean(), shots=100 * (named[shots] == "gunfire").mean(),
                        n_notgun=int(notgun.sum()), n_shots=int(shots.sum()), unnamed=100 * vet[k].mean()))
    return out


def show(title, part, vs):
    print(f"\n=== {title}  (-6 dB | -24 dB)")
    print(f"{'v':>6} {'false gunfire %':>18} {'false agroed %':>18} {'false gas %':>16} {'unseen shots %':>18} {'vetoed %':>12}")
    for v in vs:
        a, b = table(part, v)
        print(f"{'ship' if v is None else v:>6} {a['false_gun']:>8.2f} {b['false_gun']:>8.2f} {a['false_agro']:>8.2f} {b['false_agro']:>8.2f} {a['false_gas']:>7.2f} {b['false_gas']:>7.2f} {a['shots']:>8.1f} {b['shots']:>8.1f} {a['unnamed']:>5.1f} {b['unnamed']:>5.1f}")
    a, _ = table(part, None)
    print(f"  clips: not gunfire {a['n_notgun']}, gunshots {a['n_shots']}")


val = (sp == "val") | (isgun & (sp != "test"))
show("VALIDATION: kinds never trained, guns from their own fold", val, [None] + GRID)
if len(sys.argv) > 1:
    V = float(sys.argv[1])
    print(f"\nv forced to {V}")
else:
    base = table(val, None)
    V = None
    for v in GRID:
        t = table(val, v)
        if all(base[lv]["shots"] - t[lv]["shots"] <= 2 for lv in range(2)):
            V = v
            break
    print(f"\nCHOSEN v = {V}: the smallest where unseen guns lose no more than 2 points at both levels")
if V is None:
    sys.exit("no v keeps the guns")

test = sp == "test"
print("\n######## READ ONCE: test kinds and test guns, never in any fit")
show("TEST", test, [None, V])
a, b = table(test, V)
sa, sb = table(test, None)
lim = [("false gunfire at most 2%", a["false_gun"] <= 2 and b["false_gun"] <= 2),
       ("false agroed at most 5%", a["false_agro"] <= 5 and b["false_agro"] <= 5),
       ("false gas strike at most 2%", a["false_gas"] <= 2 and b["false_gas"] <= 2),
       ("unseen guns within 3 points of shipped", sa["shots"] - a["shots"] <= 3 and sb["shots"] - b["shots"] <= 3)]
for name, ok in lim:
    print(f"LIMIT {name}: {'PASS' if ok else 'FAIL'}")

# The model that would ship: every bank clip and every lab recording, as Lab/open_replay.py fits it.
SHIPPED_VETO = os.path.join(BANK, "open_veto_ship.npz")
if not os.path.exists(SHIPPED_VETO):
    A, B = fit(y >= 0)
    np.savez(SHIPPED_VETO, A=A, B=B, classes=np.array(CLASSES))
d = np.load(SHIPPED_VETO)
A, B = d["A"], d["B"]
E = "L:/AssistZLabWork/esc50/bank"
esc = np.load(E + "/emb_000.npy").astype(np.float64)
cats = np.array([m["category"] for m in csv.DictReader(open(E + "/manifest.csv", encoding="utf-8"))])
print("\n=== ESC-50, outside the game (2,000 clips)")
for lv, level in enumerate((-6, -24)):
    s = shipped(esc[:, lv])
    vet = vetoed(s, probs(A, B, esc[:, lv]), V)
    named = np.where(vet, "none", s)
    fg, fgas = 100 * (named == "gunfire").mean(), 100 * (named == "gas_strike").mean()
    print(f"{level} dB: shipped false gunfire {100 * (s == 'gunfire').mean():.2f}%, gas {100 * (s == 'gas_strike').mean():.2f}%; with veto {fg:.2f}%, {fgas:.2f}%  "
          f"LIMIT gunfire at most 2%: {'PASS' if fg <= 2 else 'FAIL'}; gas at most 2%: {'PASS' if fgas <= 2 else 'FAIL'}")
    worst = sorted(set(cats.tolist()), key=lambda k: -(named[cats == k] == "gunfire").mean())[:5]
    print("  most called gunfire with veto:", {k: f"{100 * (named[cats == k] == 'gunfire').mean():.0f}%" for k in worst})

# Lab replays: veto applied to the shipped app's own labels (tag _g), so cadence, bursts and own sounds stay as the app made them.
WORD = {"gunshot": "gunfire", "automatic fire": "gunfire", "gas strike": "gas_strike", "heli crash": "heli_crash", "infected attack": "infected_attack"}
wrote = changed = total = 0
for run in sorted(glob.glob(RUNS + "*")):
    src = f"{run}/replay_g_s0.jsonl"
    if not os.path.exists(src):
        continue
    ev = [json.loads(x) for x in open(src, encoding="utf-8")]
    if not ev or "embed" not in ev[0]:
        continue
    with open(f"{run}/replay_veto_s0.jsonl", "w", encoding="utf-8", newline="\n") as f:
        for e in ev:
            name = WORD.get(e["label"])
            if name is not None:
                p = probs(A, B, np.array(e["embed"], dtype=np.float64))[None, :]
                if vetoed(np.array([name]), p, V)[0]:
                    e = dict(e, label="unnamed", vetoed_from=e["label"], veto_by=CLASSES[int(p[0].argmax())])
                    changed += 1
            total += 1
            f.write(json.dumps({k: v for k, v in e.items() if k != "embed"}) + "\n")
    wrote += 1
print(f"\nreplays: wrote replay_veto_s0.jsonl for {wrote} runs; {changed} of {total} events vetoed")
print(f"all {time.time() - t0:.0f} s")
