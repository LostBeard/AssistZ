"""
Rifle up from DINOv2 features of the lower centre-right (docs/PLAN.md, own shots from video). Each run's frames embedded by Lab/harness/vision_embed.py with ?crop= (kind "crop"); truth from the driver: the fire phase from 1.5 s after it starts is "up", every other phase "down", the first 1.5 s of firing left out. Each run is held out in turn: trained on the others, read on it. Not a test until its limits are written.
Usage: rifle_dino.py <frames root> <run> [<run> ...]   (expects <root>/<run>/drive.json and <root>/<run>_dino.npz)
"""
import datetime as dt, json, os, sys
import numpy as np

ROOT, RUNS = sys.argv[1], sys.argv[2:]


def load(run):
    d = json.load(open(os.path.join(ROOT, run, "drive.json")))
    ph = [(p["name"], dt.datetime.fromisoformat(p["start_utc"]).replace(tzinfo=None), dt.datetime.fromisoformat(p["end_utc"]).replace(tzinfo=None)) for p in d["phases"]]
    day = ph[0][1].date()
    fire = [(a, b) for n, a, b in ph if n == "fire"][0]
    z = np.load(os.path.join(ROOT, f"{run}_dino.npz"))
    V, N = z["v_crop"], z["n_crop"]
    X, y = [], []
    for v, name in zip(V, N):
        s = os.path.basename(str(name))[:9]
        t = dt.datetime.combine(day, dt.time(int(s[0:2]), int(s[2:4]), int(s[4:6]), int(s[6:9]) * 1000))
        if next((n for n, a, b in ph if a <= t <= b), None) is None:
            continue
        if fire[0] <= t < fire[0] + dt.timedelta(seconds=1.5):
            continue
        X.append(v)
        y.append(fire[0] + dt.timedelta(seconds=1.5) <= t <= fire[1])
    return np.array(X, dtype=np.float64), np.array(y)


def fit(X, y, l2=1.0):
    Xb = np.hstack([X, np.ones((len(X), 1))])
    w = np.zeros(Xb.shape[1])
    pos = y.mean()
    sw = np.where(y, 0.5 / pos, 0.5 / (1 - pos))   # class balanced
    for _ in range(30):
        p = 1 / (1 + np.exp(-Xb @ w))
        g = Xb.T @ (sw * (p - y)) / len(y) + l2 * w / len(y)
        H = (Xb.T * (sw * p * (1 - p))) @ Xb / len(y) + np.eye(len(w)) * (l2 / len(y) + 1e-6)
        w -= np.linalg.solve(H, g)
    return w


data = {r: load(r) for r in RUNS}
for held in RUNS:
    Xtr = np.concatenate([data[r][0] for r in RUNS if r != held])
    ytr = np.concatenate([data[r][1] for r in RUNS if r != held]).astype(float)
    w = fit(Xtr, ytr)
    X, y = data[held]
    p = 1 / (1 + np.exp(-np.hstack([X, np.ones((len(X), 1))]) @ w))
    for bar in (0.5, 0.8):
        print(f"{held} held out, bar {bar}: up found {np.mean(p[y] > bar) * 100:.0f}% of {y.sum()}, false {np.mean(p[~y] > bar) * 100:.1f}% of {(~y).sum()}")
