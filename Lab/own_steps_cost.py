"""
The own-steps rule's cost (docs/PLAN.md, limit written 2026-11-29 before the run): lab mode 28 (AI shooters), the player moving through drive_own.py's
'see' phases and never firing, so every gunfire sound is someone else's. The rule (MotionState.OwnSteps) logs "ownsteps end=<sample> was=<label>" and the
event's label line then says "own move". Counted by where the APP hears each sound (its az=), as own_cost.py learned: of the names within 10 degrees of
centre, while the driver is in a moving phase, and within 1 s of an AI shot's report, how many the rule renamed.
Usage: own_steps_cost.py <live folder> <lab run dir>
"""
import csv, datetime as dt, json, re, sys

live, run = sys.argv[1], sys.argv[2].replace("\\", "/")
CENTRE, WINDOW = 10.0, 1.0
MOVING = ("walk", "jog", "sprint", "crawl")
drive = json.load(open(live + "/drive.json"))
day = dt.datetime.fromisoformat(drive["phases"][0]["start_utc"]).replace(tzinfo=None).date()
moves = [(dt.datetime.fromisoformat(p["start_utc"]).replace(tzinfo=None), dt.datetime.fromisoformat(p["end_utc"]).replace(tzinfo=None))
         for p in drive["phases"] if any(w in p["name"] for w in MOVING)]
pose = list(csv.DictReader(open(run + "/pose.csv")))
offsets = sorted(sum(int(v) * k for v, k in zip(p["utc"].split(":"), (3600, 60, 1))) + 0.5 - int(p["game_ms"]) / 1000 for p in pose)
off = offsets[len(offsets) // 2]
reports = sorted(dt.datetime.combine(day, dt.time(0)) + dt.timedelta(seconds=int(s["game_ms"]) / 1000 + off + float(s["distance"]) / 330.0)
                 for s in csv.DictReader(open(run + "/shots_ai.csv")))
renamed, names = set(), []
for l in open(live + "/console.txt", encoding="utf-8"):
    if m := re.search(r"ownsteps end=(\d+) was=", l):
        renamed.add(m[1])
    elif m := re.search(r"label utc=\S+ end=(\d+) label=(.+?) raw=.* az=(-?[\d.]+)", l):
        names.append((dt.datetime.fromisoformat(l.split(" ")[0]).replace(tzinfo=None) - dt.timedelta(seconds=1.0), m[1], m[2], float(m[3])))
moving = lambda t: any(a <= t <= b for a, b in moves)
near_shot = lambda t: any(abs((t - r).total_seconds()) <= WINDOW for r in reports)
print(f"AI shots {len(reports)}, moving phases {len(moves)} ({sum((b - a).total_seconds() for a, b in moves):.0f} s), rule fired {len(renamed)} times")
pool = [(t, end, lab, az) for t, end, lab, az in names if abs(az) < CENTRE and moving(t) and near_shot(t) and (lab in ("gunshot", "automatic fire") or end in renamed)]
lost = sum(end in renamed for _, end, _, _ in pool)
alone = sum(1 for t, end, _, _ in names if end in renamed and not near_shot(t))
print(f"rule fired away from any AI shot (own steps, as meant): {alone}; near an AI shot: {len(renamed) - alone}")
print(f"LIMIT AI gunfire heard within {CENTRE:.0f} deg while moving renamed own move: {lost}/{len(pool)} = {100 * lost / max(len(pool), 1):.1f}% (at most 2%): "
      f"{'PASS' if pool and lost <= 0.02 * len(pool) else ('NO DATA' if not pool else 'FAIL')}")
