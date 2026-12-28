#!/bin/bash
# ./dart.sh <build> <auto|echo|model> [weights]   a child running out from in front of a parked car, hidden by it until then
# (P.cs DartTest), 104 cases, alone. PARKV=<m/s>: at most that fast past parked cars. Not every hit can be avoided: "no way".
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; T=$(mktemp -d)
for i in 0 1 2 3 4 5 6 7; do TDRV=$drv PNET=$w DARTTEST=13,$((9000 + 13 * i)) ./$b/h.exe > $T/$i 2>&1 & done; wait
cat $T/* | awk -v d=$drv '/^DARTTEST/ {c += $4; h += $6; split($0, a, "stop "); n += a[2] + 0; split(a[2], q, " of "); m += q[2] + 0} /^DART case/ && /hit at/ {split($0, r, "hit at "); v = r[2] + 0; s += v; if (v > x) x = v; if (v > 5) f++}
  END {printf "DART %s: cases %d hit %d (%d of them with no way to stop, of %d such cases) | at %.1f m/s, most %.1f, over 5 m/s %d\n", d, c, h, n, m, h ? s / h : 0, x, f}'
grep -h "^DART case" $T/* > ${DARTLOG:-/dev/null}; rm -rf $T
