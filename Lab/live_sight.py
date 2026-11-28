"""
A live run's video and sound side by side (docs/PLAN.md, live speed of each detector layout): passes a second, ms a pass, sightings (in lab mode 32 there is no infected, so every sighting is false) with their boxes and the driver's phase, labels skipped, CLAP ms, and the own-sound score. Usage: live_sight.py <live folder> [...]
"""
import collections, datetime, json, re, sys
import numpy as np

for folder in sys.argv[1:]:
    lines = open(f"{folder}/console.txt", encoding="utf-8").read().splitlines()
    drive = json.load(open(f"{folder}/drive.json"))
    phases = [(p["name"], datetime.datetime.fromisoformat(p["start_utc"]), datetime.datetime.fromisoformat(p["end_utc"])) for p in drive["phases"]]

    def phase_at(t):
        return next((n for n, a, b in phases if a <= t <= b), "outside")

    loaded = next((l for l in lines if "sight loaded" in l), "no sight loaded line")
    ms, gaps, sightings = [], [], collections.Counter()
    boxes_seen = []
    for l in lines:
        m = re.search(r"sight utc=(\d+):(\d+):([\d.]+) .*since=(\d+) ms=([\d.]+).*seen=(\S*)", l)
        if not m:
            continue
        gaps.append(int(m.group(4)))
        ms.append(float(m.group(5)))
        if m.group(6):
            stamp = datetime.datetime.fromisoformat(l.split(" ")[0])
            sightings[phase_at(stamp)] += 1
            boxes_seen += m.group(6).split(";")
    labels = [l for l in lines if "[AssistZ] label utc=" in l]
    named = collections.Counter(re.search(r"label=(.+?) raw=", l).group(1) for l in labels)
    clap = [float(re.search(r" ms=([\d.]+)", l).group(1)) for l in labels if re.search(r" ms=([\d.]+)", l)]
    print(f"=== {folder}")
    print(" ", loaded[loaded.find("[AssistZ]"):][:160])
    if ms:
        print(f"  sight passes {len(ms)}: ms median {np.median(ms):.0f} p90 {np.percentile(ms, 90):.0f}; gap median {np.median(gaps):.0f} ms = {1000 / np.median(gaps):.2f} a second")
    print(f"  passes with a sighting (all false here) by phase: {dict(sightings)}")
    print(f"  sighting boxes (bearing:m:conf:x:y:w:h), first 6: {boxes_seen[:6]}")
    print(f"  names {len(labels)}: {dict(named)}; CLAP ms median {np.median(clap):.0f} p90 {np.percentile(clap, 90):.0f}" if clap else "  no names")
    skipped = [l for l in lines if "skipped" in l.lower() and "Named" in l]
    print(f"  telemetry: " + " ".join(open(f"{folder}/live.txt", encoding="utf-8", errors="replace").read().split("=== telemetry")[-1].split()[:60]))
