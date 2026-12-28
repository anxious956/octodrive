#!/bin/bash
# ./side.sh <build> <auto|echo|model> [weights] [cases, 104]   a car over its red light into the ego's way, and one that stops
# at its line (P.cs SideTest), alone. ACROSS=0: the autopilot as it was before it looked where such a car will be.
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; n=$(( (${4:-104} + 7) / 8 )); T=$(mktemp -d)
# TWIDE=1: speeds and timings no lesson has.
for i in 0 1 2 3 4 5 6 7; do TDRV=$drv PNET=$w SCASES=1 SIDETEST=$n,$((6000 + n * i)) ./$b/h.exe > $T/$i 2>&1 & done; wait
for k in runs stops; do
  cat $T/* | awk -v d=$drv -v k=$k '/^SIDETEST/ && $3 == k ":" {c += $5; f += $7; l += $9; b += $11} /^SIDE case/ && $3 == k && / room / {split($0, r, "room "); v = r[2] + 0; if (v < 1) near++} /^SIDE case/ && $3 == k && /ran into/ {split($0, r, " at "); hs += r[2] + 0}
    END {printf "SIDE %s %s: cases %d ran into it %d it ran into us %d%s | under 1 m %d, at %.1f m/s, braked over 2.5 m/s2 in %d\n", d, k, c, f, l, (d == "auto" && (k == "stops" && f + l > 0 || f + l > 0.1 * c) ? " RED" : ""), near, (f + l ? hs / (f + l) : 0), b}'
done
grep -h "^SIDE case" $T/* > ${SIDELOG:-/dev/null}; ./kerbs.sh "side $drv" $T/*; rm -rf $T
