"""The open-set probe that ships as the veto (Lab/veto_cv.py fits it: every bank clip and every lab recording, lab weight 3) as ClapProbe JSON for the app. Usage: export_open_probe.py"""
import json, os
import numpy as np
d = np.load("L:/AssistZLabWork/bank/open_veto_ship.npz")
A, B, C = d["A"], d["B"], [str(c) for c in d["classes"]]
out = dict(Classes=C, Dim=int(A.shape[1]), Weights=[[float(np.float32(v)) for v in row] for row in A], Bias=[float(np.float32(v)) for v in B],
           Checkpoint="Xenova/clap-htsat-unfused", Fit=dict(Steps=400, LearningRate=0, L2=1e-4, ClassBalanced=True, ExamplesPerClass=[]))
p = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "AssistZ", "wwwroot", "models", "open-probe.json")
with open(p, "w", encoding="utf-8", newline="\n") as f:
    json.dump(out, f, separators=(",", ":"))
print(p, os.path.getsize(p), "bytes,", len(C), "classes")
