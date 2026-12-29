#!/bin/bash
# ./yellow.sh <build> <auto|echo|weak|model> [weights] [first case] [cases a run, 8 runs]   the light turns yellow ahead, a car or bus
# behind (P.cs YellowTest), alone. REDOFF=1: the autopilot that drove on in a late yellow. RAIN=1.
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; first=${4:-15000}; n=${5:-26}; T=$(mktemp -d)
for i in 0 1 2 3 4 5 6 7; do TDRV=$drv PNET=$w YELLOWTEST=$n,$((first + n * i)) ./$b/h.exe > $T/$i 2>&1 & done; wait
cat $T/* | awk -v d=$drv '/^YELLOWTEST/ {n += $3; g += $4; s += $5; x += $6; r += $7; o += $8; if ($9 > om) om = $9; h += $10; if ($11 > b) b = $11; w += $12; t += $13; c += $14; if ($15 > tv) tv = $15} END {printf "YELLOW %s: cases %d, went %d, stopped %d, neither %d | over the line on red %d, stood past it %d (%.2f m at most) | braked over 6 in %d, %.1f at most | someone behind in %d: touched %d, crashed %d, %.1f m/s at most\n", d, n, g, s, x, r, o, om, h, b, w, t, c, tv}'
grep -h "^YELLOW case" $T/* > ${YELLOWLOG:-/dev/null}; rm -rf $T
