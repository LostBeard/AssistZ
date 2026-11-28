"""
The rifle check live, scored by the limits in docs/PLAN.md (written before the runs): own shots named gunshot or automatic fire at most 10% of fire-phase gunfire events; the check calls the rifle up on at most 1% of passes outside the fire phase and its 2 s after. A name's time is its log line minus 1 s (the clip and CLAP).
Usage: rifle_live.py <live folder> [...]
"""
import collections, datetime as dt, json, re, sys

total = collections.Counter()
for folder in sys.argv[1:]:
    lines = open(f"{folder}/console.txt", encoding="utf-8").read().splitlines()
    d = json.load(open(f"{folder}/drive.json"))
    fire = [(dt.datetime.fromisoformat(p["start_utc"]), dt.datetime.fromisoformat(p["end_utc"])) for p in d["phases"] if p["name"] == "fire"][0]
    first, last = dt.datetime.fromisoformat(d["phases"][0]["start_utc"]), dt.datetime.fromisoformat(d["phases"][-1]["end_utc"])
    c = collections.Counter()
    rifle = [l for l in lines if "[AssistZ] rifle utc=" in l]
    loaded = next((l for l in lines if "rifle loaded" in l or "rifle failed" in l), "no rifle line")
    for l in rifle:
        t = dt.datetime.fromisoformat(l.split(" ")[0])
        if not first <= t <= last:
            continue
        up = " up=1" in l
        if fire[0] + dt.timedelta(seconds=1.5) <= t <= fire[1]:
            c["fire passes"] += 1; c["fire up"] += up
        elif not (fire[0] <= t <= fire[1] + dt.timedelta(seconds=2)):
            c["other passes"] += 1; c["other up"] += up
    for l in lines:
        m = re.search(r"label utc=\S+ end=\d+ label=(.+?) raw=", l)
        if not m:
            continue
        t = dt.datetime.fromisoformat(l.split(" ")[0]) - dt.timedelta(seconds=1.0)
        if fire[0] <= t <= fire[1] + dt.timedelta(seconds=1):
            if m[1] in ("gunshot", "automatic fire"):
                c["fire gunfire"] += 1
            elif m[1] == "own shot":
                c["fire own shot"] += 1
    c["ownshot relabels"] = sum("[AssistZ] ownshot " in l for l in lines)
    rifle_line = next((l for l in lines if "mode 32 rifle" in l), "")
    print(f"=== {folder}: {loaded[loaded.find('[AssistZ]'):][:90]}")
    print("  ", dict(c))
    total += c
shots = total["fire gunfire"] + total["fire own shot"]
print(f"LIMIT own shots named gunfire: {total['fire gunfire']}/{shots} = {100 * total['fire gunfire'] / max(shots, 1):.1f}% (at most 10%): {'PASS' if total['fire gunfire'] <= 0.10 * shots else 'FAIL'}")
print(f"LIMIT rifle up outside firing: {total['other up']}/{total['other passes']} = {100 * total['other up'] / max(total['other passes'], 1):.2f}% (at most 1%): {'PASS' if total['other up'] <= 0.01 * total['other passes'] else 'FAIL'}")
print(f"rifle up while firing: {total['fire up']}/{total['fire passes']}")
