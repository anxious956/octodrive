#!/bin/bash
# ./jolts.sh <build> [weights | auto] [first seed=9701] [drives=16] [minutes=6]   gas and brake by turns (P.cs Jolts), a kilometre, over drives
# alone; a model answers as often as in the game (PEVERY=3). KEEP=<file>: the JOLT lines (JWHY=1) too.
b=$1; w=${2:-auto}; f=${3:-9701}; n=$(( (${4:-16} + 7) / 8 )); m=${5:-6}; T=$(mktemp -d)
for i in 0 1 2 3 4 5 6 7; do s=$(seq -s, $((f + i * n)) $((f + i * n + n - 1)))
  if [ $w = auto ]; then PLAN=record PFIRST=1 ./$b/h.exe $m $s > $T/$i 2>&1 & else PLAN=drive PALONE=1 PFIRST=1 PEVERY=3 PNET=$w ./$b/h.exe $m $s > $T/$i 2>&1 & fi; done; wait
cat $T/* | awk -v w=$w '/^JOLTS/ {j += $3; s += $5} /^FIRST/ {km += $3 / 1000; if ($NF != "none") f++} END {printf "JOLTS %s: %d in %.1f km, %.1f a km; walking %d; ended at a fault %d\n", w, j, km, j / km, s, f}'
cat $T/* | awk -v w=$w '/^OVERRUNS/ {o += $3} /^GAVEUP/ {p += $4; a[$2]; s = $0; sub(/^[^:]*: */, "", s); n = split(s, q, "; "); for (i = 1; i <= n; i++) g += q[i] + 0} END {printf "OVERRUN %s: %d; turns planned %d, given up %d (%.0f%%)\n", w, o, p, g, (p > 0 ? 100 * g / p : 0)}'
[ -n "$KEEP" ] && grep -h "^JOLT " $T/* > $KEEP; rm -rf $T
