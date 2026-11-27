"""Chooses a detector's setup by docs/PLAN.md's rule (D-FINE-S, 2026-11-27): bars for the whole frame and tiles, and the strong box, on the runs that chose setup 4, scored by see_score.py plan4.
Picks the most 10-30 m slots sighted with no false sighting at rest and no more during slots than the yardstick (YOLOv8n setup 4) on the same runs; ties to the higher bars.
Usage: see_sweep.py <results suffix, e.g. dfs> <yardstick suffix, e.g. yolo> <condition=run,run,...> ..."""
import itertools, os, re, subprocess, sys
F = "L:/AssistZLabWork/frames"
HERE = os.path.dirname(os.path.abspath(__file__))
SUF, YARD = sys.argv[1], sys.argv[2]
CONDS = [(c.split("=")[0], c.split("=")[1].split(",")) for c in sys.argv[3:]]
BARS = [float(x) for x in os.environ.get("SWEEP_BARS", "0.3,0.35,0.4,0.45,0.5,0.6").split(",")]
STRONG = [float(x) for x in os.environ.get("SWEEP_STRONG", "0.6,0.7").split(",")]


def score(suffix, runs, env):
    args = [sys.executable, os.path.join(HERE, "see_score.py"), "0", "plan4"]
    for r in runs:
        args += [f"{F}/{r}", f"{F}/{r}_{suffix}.json"]
    out = subprocess.run(args, capture_output=True, text=True, env={**os.environ, **env}).stdout
    seen = re.search(r"sighted within 5 s: (\d+) \(", out)
    slots = re.search(r"10-30 m for 5 s or more: (\d+)", out)
    rest = re.search(r"LIMIT false: (\d+) sightings", out)
    during = re.search(r"during slots, away from the infected \(no limit written, reported\): (\d+) in", out)
    k = re.search(r"K that would fit here (\d+)", out)
    return dict(seen=int(seen.group(1)), slots=int(slots.group(1)), rest=int(rest.group(1)), during=int(during.group(1)) if during else -1, k=int(k.group(1)) if k else 0, out=out)


yard = {c: score(YARD, runs, {}) for c, runs in CONDS}
for c in yard:
    print(f"yardstick {c}: sighted {yard[c]['seen']}/{yard[c]['slots']}, false rest {yard[c]['rest']}, during slots {yard[c]['during']}")
rows = []
for fb, tb, st in itertools.product(BARS, BARS, STRONG):
    env = dict(SEE_FULL=str(fb), SEE_TILE=str(tb), SEE_CONF=str(st))
    r = {c: score(SUF, runs, env) for c, runs in CONDS}
    seen = sum(x["seen"] for x in r.values())
    ok = all(r[c]["rest"] == 0 and r[c]["during"] <= max(yard[c]["during"], 0) for c in r)
    rows.append((ok, seen, fb, tb, st, r))
    print(f"full {fb} tile {tb} strong {st}: " + "; ".join(f"{c} {r[c]['seen']}/{r[c]['slots']} rest {r[c]['rest']} slots {r[c]['during']}" for c in r) + ("  OK" if ok else ""), flush=True)
good = [x for x in rows if x[0]]
if not good:
    sys.exit("no setting meets the rule")
best = max(good, key=lambda x: (x[1], x[2] + x[3], x[4]))
print(f"\nCHOSEN full {best[2]} tile {best[3]} strong {best[4]}: sighted {best[1]}; K fits " + ", ".join(f"{c} {best[5][c]['k']}" for c in best[5]))
