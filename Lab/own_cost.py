"""
The own-shot rule's cost (docs/PLAN.md): real shots from AI shooters while the player aims and never fires (lab mode 28 with -Rifle and drive_own.py aim). Every gunfire sound here is someone else's, so every one the app names "own shot" is a real shot lost. Each shot's bearing relative to the view (yaw + free-look, as see_manifest.py) at its report time; the app's name is the label line nearest the report (a name logs about 1 s after its sound). Reported by bearing band and by aiming or lowered.
Usage: own_cost.py <live folder> <lab run dir> [centre degrees, default 25]
"""
import bisect, csv, datetime as dt, json, math, re, sys

live, run = sys.argv[1], sys.argv[2].replace("\\", "/")
CENTRE = float(sys.argv[3]) if len(sys.argv) > 3 else 25
pose = list(csv.DictReader(open(run + "/pose.csv")))
gms = [int(p["game_ms"]) for p in pose]
offsets = sorted(sum(int(v) * k for v, k in zip(p["utc"].split(":"), (3600, 60, 1))) + 0.5 - int(p["game_ms"]) / 1000 for p in pose)
off = offsets[len(offsets) // 2]
ai = {}
for r in csv.DictReader(open(run + "/aipose.csv")):
    ai.setdefault(r["ai"], []).append((int(r["game_ms"]), float(r["x"]), float(r["z"])))
drive = json.load(open(live + "/drive.json"))
day = dt.datetime.fromisoformat(drive["phases"][0]["start_utc"]).replace(tzinfo=None).date()
aims = [(dt.datetime.fromisoformat(p["start_utc"]).replace(tzinfo=None), dt.datetime.fromisoformat(p["end_utc"]).replace(tzinfo=None)) for p in drive["phases"] if p["name"] == "aim"]
labels = []
for l in open(live + "/console.txt", encoding="utf-8"):
    m = re.search(r"label utc=\S+ end=\d+ label=(.+?) raw=", l)
    if m:
        labels.append((dt.datetime.fromisoformat(l.split(" ")[0]).replace(tzinfo=None) - dt.timedelta(seconds=1.0), m[1]))


def at(rows, ms):
    i = min(range(len(rows)), key=lambda k: abs(rows[k][0] - ms))
    return rows[i]


rows = []
for s in csv.DictReader(open(run + "/shots_ai.csv")):
    ms = int(s["game_ms"])
    p = pose[min(range(len(pose)), key=lambda k: abs(gms[k] - ms))]
    _, sx, sz = at(ai.get(s["shooter"], [(ms, float(p["x"]), float(p["z"]))]), ms)
    look = float(p["yaw"]) + float(p.get("aim_lr") or 0)
    rel = (math.degrees(math.atan2(sx - float(p["x"]), sz - float(p["z"]))) - look + 180) % 360 - 180
    report = dt.datetime.combine(day, dt.time(0)) + dt.timedelta(seconds=ms / 1000 + off + float(s["distance"]) / 330.0)
    aiming = any(a <= report <= b for a, b in aims)
    near = [n for t, n in labels if abs((t - report).total_seconds()) <= 1.0]
    rows.append((abs(rel), aiming, near))
for aiming in (True, False):
    for lo, hi in ((0, 10), (10, CENTRE), (CENTRE, 180)):
        g = [r for r in rows if r[1] == aiming and lo <= r[0] < hi]
        heard = [r for r in g if r[2]]
        own = sum(any(n == "own shot" for n in r[2]) for r in heard)
        gun = sum(any(n in ("gunshot", "automatic fire") for n in r[2]) for r in heard)
        print(f"{'aiming ' if aiming else 'lowered'} {lo:>3}-{hi:<3} deg: shots {len(g):>4}, with a name near {len(heard):>4}, named own {own:>3}, named gunfire {gun:>3}")
# Counted by where the APP hears each sound (its az=), not by truth: stereo has no front or back, so a shooter behind is heard ahead, and the first
# run's limit by truth read 0 of 0 while 67 enemy shots were renamed (2026-11-28). The player never fires here, so every "own shot" is a real shot lost.
heard_centre = own_named = 0
for l in open(live + "/console.txt", encoding="utf-8"):
    m = re.search(r"label utc=\S+ end=\d+ label=(.+?) raw=.* az=(-?[\d.]+)", l)
    if not m or m[1] not in ("gunshot", "automatic fire", "own shot") or abs(float(m[2])) >= CENTRE:
        continue
    t = dt.datetime.fromisoformat(l.split(" ")[0]).replace(tzinfo=None) - dt.timedelta(seconds=1.0)
    if any(a <= t <= b for a, b in aims):
        heard_centre += 1
        own_named += m[1] == "own shot"
print(f"LIMIT gunfire heard within {CENTRE:.0f} deg of centre while aiming named own: {own_named}/{heard_centre} = {100 * own_named / max(heard_centre, 1):.1f}% (at most 2%): {'PASS' if heard_centre and own_named <= 0.02 * heard_centre else 'FAIL'}")
inside = [r for r in rows if r[1] and r[0] < CENTRE and r[2]]
lost = sum(any(n == "own shot" for n in r[2]) for r in inside)
print(f"LIMIT real shots within {CENTRE:.0f} deg while aiming called own: {lost}/{len(inside)} = {100 * lost / max(len(inside), 1):.1f}% (at most 10%): {'PASS' if lost <= 0.10 * len(inside) else 'FAIL'}")
