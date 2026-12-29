#!/bin/bash
# ./edge.sh <build> <auto|echo|model> [weights] [first case] [cases a run, 8 runs]   let go from a side road and over the line, someone fast comes into
# sight on the main road (P.cs EdgeTest), alone. EDGEWAIT=1: until the ego is through too (does one that waited go on). LOOKOFF=1: the autopilot that did not look again once over the line.
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; first=${4:-13000}; n=${5:-26}; T=$(mktemp -d)
for i in 0 1 2 3 4 5 6 7; do TDRV=$drv PNET=$w EDGETEST=$n,$((first + n * i)) ./$b/h.exe > $T/$i 2>&1 & done; wait
cat $T/* | awk -v d=$drv '/^EDGETEST/ {k = $2; n[k] += $3; t[k] += $4; c[k] += $5; h[k] += $6; m[k] += $7; if (k == "too_late") v += $8} END {for (k in n) printf "EDGE %s %s: cases %d touched %d crashed %d, waited for it %d, clean but within 1 m %d\n", d, k, n[k], t[k], c[k], h[k], m[k]; print "never let go", v}' | sort
grep -h "^EDGE case" $T/* > ${EDGELOG:-/dev/null}; rm -rf $T
