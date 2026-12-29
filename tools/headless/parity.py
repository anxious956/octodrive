# python parity.py <bench file> <unity file>   the same three drives by the bench (PARITY=1 h.exe) and by Unity (Capture.Parity): the first line on which
# each number differs, and how far apart the car is as the drive goes on.
import sys
rd = lambda p: [l.split() for l in open(p) if l[:3] == "489"]
a, b = rd(sys.argv[1]), rd(sys.argv[2])
names = "seed time x z heading v accel steer seen cars folk takeovers crashes".split()
for seed in sorted({r[0] for r in b}):
    A = [r for r in a if r[0] == seed]; B = [r for r in b if r[0] == seed]; first = {}
    for r, q in zip(A, B):
        for n, u, w in zip(names, r, q):
            if abs(float(u) - float(w)) > (0.0021 if n in ("x", "z", "v", "accel", "steer") else 0.05 if n in ("cars", "folk") else 0.0002) and n not in first: first[n] = (r[1], u, w)
    print("==", seed, "first difference (s, bench, unity):", first or "NONE in %d lines" % min(len(A), len(B)))
    for t in (0, 9, 19, 39, 59, 79):
        if t < min(len(A), len(B)): print("  t %s  apart %.3f m  v %s %s  seen %s %s  cars %s %s  folk %s %s" % (A[t][1], ((float(A[t][2]) - float(B[t][2])) ** 2 + (float(A[t][3]) - float(B[t][3])) ** 2) ** .5, A[t][5], B[t][5], A[t][8], B[t][8], A[t][9], B[t][9], A[t][10], B[t][10]))
