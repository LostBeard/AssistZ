"""
First look at a rifle-up check from video (docs/PLAN.md, own shots from video), not a test: frames from lab mode 32 runs with the driver, its fire phase (after 1.5 s to raise) as "up", every other phase as "down". Features: the lower centre-right (x 600-1400, y 450-790 of 1600 x 900, above the hotbar) as a 40 x 17 grayscale thumbnail, standardised, plus an 8-bin gradient orientation histogram. Logistic regression trained on one run, read on the other.
Usage: rifle_look.py <frames dir A> <frames dir B>
"""
import datetime as dt, glob, json, os, sys
import numpy as np
from PIL import Image


def load(run):
    d = json.load(open(os.path.join(run, "drive.json")))
    ph = [(p["name"], dt.datetime.fromisoformat(p["start_utc"]).replace(tzinfo=None), dt.datetime.fromisoformat(p["end_utc"]).replace(tzinfo=None)) for p in d["phases"]]
    day = ph[0][1].date()
    fire = [(a, b) for n, a, b in ph if n == "fire"][0]
    X, y = [], []
    for f in sorted(glob.glob(os.path.join(run, "*_f.jpg"))):
        s = os.path.basename(f)[:9]
        t = dt.datetime.combine(day, dt.time(int(s[0:2]), int(s[2:4]), int(s[4:6]), int(s[6:9]) * 1000))
        if next((n for n, a, b in ph if a <= t <= b), None) is None:
            continue
        if fire[0] <= t < fire[0] + dt.timedelta(seconds=1.5):
            continue
        up = fire[0] + dt.timedelta(seconds=1.5) <= t <= fire[1]
        g = np.asarray(Image.open(f).convert("L").crop((600, 450, 1400, 790)).resize((40, 17)), dtype=np.float32) / 255.0
        gx, gy = np.diff(g, axis=1)[:-1, :], np.diff(g, axis=0)[:, :-1]
        ang, mag = np.arctan2(gy, gx) % np.pi, np.hypot(gx, gy)
        hist = np.array([mag[(ang >= k * np.pi / 8) & (ang < (k + 1) * np.pi / 8)].sum() for k in range(8)])
        X.append(np.concatenate([(g - g.mean()).ravel() / (g.std() + 1e-3), hist / (hist.sum() + 1e-6)]))
        y.append(up)
    return np.array(X), np.array(y)


def fit(X, y, l2):
    Xb = np.hstack([X, np.ones((len(X), 1))])
    w = np.zeros(Xb.shape[1])
    for _ in range(50):
        p = 1 / (1 + np.exp(-Xb @ w))
        g = Xb.T @ (p - y) / len(y) + l2 * w / len(y)
        H = (Xb.T * (p * (1 - p))) @ Xb / len(y) + np.eye(len(w)) * (l2 / len(y) + 1e-6)
        w -= np.linalg.solve(H, g)
    return w


A, B = load(sys.argv[1]), load(sys.argv[2])
for tr, te, name in ((A, B, f"train {sys.argv[1]}, read {sys.argv[2]}"), (B, A, f"train {sys.argv[2]}, read {sys.argv[1]}")):
    w = fit(tr[0], tr[1].astype(float), 5.0)
    p = 1 / (1 + np.exp(-np.hstack([te[0], np.ones((len(te[0]), 1))]) @ w))
    up = te[1]
    print(f"{name}: rifle up found {np.mean(p[up] > 0.5) * 100:.0f}% of {up.sum()}, false {np.mean(p[~up] > 0.5) * 100:.1f}% of {(~up).sum()}")
