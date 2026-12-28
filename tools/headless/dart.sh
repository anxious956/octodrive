#!/bin/bash
# ./dart.sh <build> <auto|echo|model> [weights]   a child running out from in front of a parked car, hidden by it until then
# (P.cs DartTest), 400 cases, alone. PARKV=<m/s>: at most that fast past parked cars. Not every hit can be avoided: "no way".
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; T=$(mktemp -d)
for i in 0 1 2 3 4 5 6 7; do TDRV=$drv PNET=$w DARTTEST=50,$((9000 + 50 * i)) ./$b/h.exe > $T/$i 2>&1 & done; wait
# Room to stop: by over half a metre, and by less; then shown nearer than it can stop, where some hits cannot be helped.
cat $T/* | awk -v d=$drv '/^DARTTEST/ {c += $4; h += $6; split($0, a, "stop "); split(a[2], q, " of "); n += q[1]; m += q[2] + 0; split($0, a, "tight "); split(a[2], q, " of "); tn += q[1]; tm += q[2] + 0}
  /^DART case/ && /hit at/ {split($0, r, "hit at "); v = r[2] + 0; if ($0 ~ /no way/) {s += v; if (v > x) x = v} else if (v > y) y = v}
  END {printf "DART %s: room to stop, over 0.5 m: hit in %d of %d%s, less: %d of %d, most %.1f m/s | shown nearer than it can stop: hit in %d of %d, at %.1f m/s, most %.1f\n", d, h - n - tn, c - m - tm, (d == "auto" && h > n ? " RED" : ""), tn, tm, y, n, m, n ? s / n : 0, x}'
grep -h "^DART case" $T/* > ${DARTLOG:-/dev/null}; ./kerbs.sh "dart $drv" $T/*; rm -rf $T
