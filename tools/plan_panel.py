"""Several planner models in one file (OPL2): the car does the middle of their answers (Planner.cs, PlannerNet.Run).

    python tools/plan_panel.py train/planner/planner_15p.bytes train/planner/planner_15a.bytes train/planner/planner_15b.bytes ...
"""
import struct, sys

out, parts = sys.argv[1], [open(f, "rb").read() for f in sys.argv[2:]]
assert parts and all(p[:4] == b"OPL1" for p in parts), "each must be a single model (OPL1)"
with open(out, "wb") as f:
    f.write(b"OPL2" + struct.pack("<i", len(parts)))
    for p in parts:
        f.write(struct.pack("<i", len(p)) + p)
print(f"wrote {out}: {len(parts)} models")
