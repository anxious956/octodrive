#!/bin/bash
# ./beside.sh <build> <auto|echo|model> [weights] [cases, 208] [first queue seed] [first tail seed]   a queue standing in the other lane of the
# road turned into, and a long vehicle turning right beside the ego (P.cs BesideTest). RED: the autopilot touches anything or never gets out.
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; n=$(( (${4:-208} + 7) / 8 )); T=$(mktemp -d)
gate() { while [ $(jobs -rp | wc -l) -ge $(cat .pjobs 2>/dev/null || echo ${PJOBS:-8}) ]; do sleep 0.2; done; }
for k in "QUEUETEST ${5:-16000}" "TAILTEST ${6:-17000}"; do set -- $k; for i in 0 1 2 3 4 5 6 7; do gate; env $1=$n,$(($2 + n * i)) TDRV=$drv PNET=$w ./$b/h.exe > $T/$1.$i 2>&1 & done; done; wait
for k in QUEUETEST TAILTEST; do
  cat $T/$k.* | awk -v k=$k -v d=$drv '$1 == k && $2 != "case" {r++; c += $3; h += $4; n += $5; b += $6; s += $7; if ($8 > m) m = $8; if ($9 > w) w = $9} END {printf "%s %s: cases %d hit %d (most %.1f m/s) never out %d, braked over 5 m/s2 %d, %.1f s each, longest %.1f%s\n", k, d, c, h, w, n, b, s / (c - h - n + 0.001), m, (r < 8 || d == "auto" && h + n > 0 ? " RED" : "")}'
  grep -h "^$k case" $T/$k.* | head -${SHOW:-6}
done; rm -rf $T
