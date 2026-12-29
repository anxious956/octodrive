#!/bin/bash
# ./cross.sh <build> <auto|echo|model> [weights] [first case] [cases a run, 8 runs]   a car on the road across runs its red into the
# ego's turn, or stops at its line (P.cs CrossTest), alone. CROSSOFF=1: the autopilot before it looked for such a car.
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; first=${4:-12000}; n=${5:-13}; T=$(mktemp -d)
for i in 0 1 2 3 4 5 6 7; do TDRV=$drv PNET=$w CROSSTEST=$n,$((first + n * i)) ./$b/h.exe > $T/$i 2>&1 & done; wait
cat $T/* | awk -v d=$drv '/^CROSSTEST/ {k = $3 " " $4; n[k] += $5; t[k] += $6; c[k] += $7; h[k] += $8; l[k] += $9; v[k] += $10 * $6; s[k] += $11} END {for (k in n) printf "CROSS %s %s: cases %d touched %d crashed %d (ego at %.1f m/s) | braked over 2.5 m/s2 in %d, not out in time %d, %.1f s a turn\n", d, k, n[k], t[k], c[k], (t[k] ? v[k] / t[k] : 0), h[k], l[k], s[k] / (n[k] - t[k] - l[k] > 0 ? n[k] - t[k] - l[k] : 1)}' | sort
grep -h "^CROSS case" $T/* > ${CROSSLOG:-/dev/null}; rm -rf $T
