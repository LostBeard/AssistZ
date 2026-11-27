"""Does the app's veto give the names Lab/veto_cv.py gave? Compares replay<app>_s0 with replay_veto_s0 (offline veto over _g), and replay<off>_s0 (the app, ?veto=0) with _g, by event position. Usage: veto_same.py <run> [app tag _vapp] [off tag _v0]"""
import json, sys
run = sys.argv[1].replace("\\", "/")
app, off = (sys.argv[2] if len(sys.argv) > 2 else "_vapp"), (sys.argv[3] if len(sys.argv) > 3 else "_v0")


def read(tag):
    return {e["sample"]: e for e in (json.loads(x) for x in open(f"{run}/replay{tag}_s0.jsonl", encoding="utf-8"))}


for a, b, what in ((app, "_veto", "app with veto against offline veto"), (off, "_g", "app ?veto=0 against the shipped replay _g")):
    A, B = read(a), read(b)
    both = sorted(set(A) & set(B))
    diff = [(s, B[s]["label"], A[s]["label"]) for s in both if A[s]["label"] != B[s]["label"]]
    print(f"{what}: {len(both)} events in both, {len(set(A) ^ set(B))} in one only, labels differ {len(diff)}")
    for s, x, y in diff[:12]:
        print(f"   sample {s}: {b} {x}  {a} {y}")
A = read(app)
print("vetoed in the app:", sum(e["label"] == "unnamed" for e in A.values()))
