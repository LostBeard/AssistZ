"""The own sounds filter live: what the app named in each driver phase, by wall clock (a name comes about 1 s after its sound). Limits as on replay: movement at most 5% gunfire or infected, at least 70% own. Usage: own_live_score.py <console> <drive json> <app log> [lab run dir]
With the lab run dir, names while the game's log has an infected within 30 m (env.csv, clock from pose.csv) are left out and counted apart: a real infected attacked during a mode 32 run (2026-11-28) and its attack names were scored as false."""
import collections, datetime, json, re, sys
pat = re.compile(r"\[AssistZ\] label utc=(\d+):(\d+):([\d.]+) end=\d+ label=(.+?) raw=")
drive = json.load(open(sys.argv[2]))
print("driver:", "stopped: " + drive["stopped"] if drive.get("stopped") else f"{len(drive['phases'])} phases")
ph = [(p["name"], datetime.datetime.fromisoformat(p["start_utc"]), datetime.datetime.fromisoformat(p["end_utc"])) for p in drive["phases"]]
near_infected = []
if len(sys.argv) > 4:
    run = sys.argv[4]
    pose = list(__import__("csv").DictReader(open(run + "/pose.csv")))
    day = ph[0][1].date() if ph else datetime.date.today()
    tz = ph[0][1].tzinfo if ph else None
    # game ms to UTC: the median of (utc of each pose row - its game ms), as phase_gates7.py does.
    offs = sorted(sum(int(v) * k for v, k in zip(r["utc"].split(":"), (3600, 60, 1))) + 0.5 - int(r["game_ms"]) / 1000 for r in pose)
    off = offs[len(offs) // 2]
    for r in __import__("csv").DictReader(open(run + "/env.csv")):
        d = float(r["infected_nearest"]) if r["infected_nearest"] not in ("", None) else -1
        if 0 <= d < 30:
            s_ = int(r["game_ms"]) / 1000 + off
            near_infected.append(datetime.datetime.combine(day, datetime.time(0), tz) + datetime.timedelta(seconds=s_))
skipped = collections.Counter()
by = collections.defaultdict(collections.Counter)
n = 0
for line in open(sys.argv[1], encoding="utf-8"):
    m = pat.search(line)
    if not m:
        continue
    n += 1
    stamp = datetime.datetime.fromisoformat(line.split(" ")[0]) - datetime.timedelta(seconds=1.0)
    name = next((a for a, lo, hi in ph if lo <= stamp < hi), "outside")
    if any(abs((t - stamp).total_seconds()) <= 2 for t in near_infected):
        skipped[m[4]] += 1
        continue
    by[name][m[4]] += 1
print(f"{n} names" + (f"; left out with an infected within 30 m: {sum(skipped.values())} {dict(skipped.most_common(4))}" if near_infected else ""))
for a, _, _ in ph:
    print(f"  {a:<13} {sum(by[a].values()):>4}  {dict(by[a].most_common(5))}")
print(f"  {'outside':<13} {sum(by['outside'].values()):>4}  {dict(by['outside'].most_common(5))}")
move = collections.Counter()
for a, _, _ in ph:
    if a != "fire" and not a.startswith("still"):
        move += by[a]
total = sum(move.values())
bad = move["gunshot"] + move["automatic fire"] + move["infected attack"]
own = move["own move"]
print(f"{'PASS' if bad <= 0.05 * total else 'FAIL'} movement named gunfire or infected {bad}/{total} (at most 5%)")
print(f"{'PASS' if own >= 0.70 * total else 'FAIL'} movement named own {own}/{total} (at least 70%)")
print("fire:", dict(by["fire"].most_common(5)))
log = open(sys.argv[3], encoding="utf-8", errors="replace").read()
for key in ("Stream", "Audio lost", "Skipped"):
    m = re.search(key + r"\s+([^\r\n]+)", log)
    print(f"on screen {key}: {m[1] if m else '?'}")
m = re.search(r"=== toast: ([^\r\n]*)", log)
print("toast:", m[1] if m else "?")
