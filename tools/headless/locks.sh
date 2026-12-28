#!/bin/bash
# ./locks.sh <build> [auto|echo|model] [weights]   two cars that would each let the other go, staged (P.cs MergeTest, OppTest): where the inner lane ends
# before the roundabout, with and without motorcycles, the ego coming over or going on; and a car standing in its left turn
# with the ego standing in the junction before it. Then backing out of that one's way with a car, a
# motorcycle or someone on foot behind (OPPBACK). RED for the autopilot: any not through, any touch. LOCKLOG=<file> keeps the cases.
b=$1; export TDRV=${2:-auto} PNET=${3:-../../train/planner/planner.bytes}; T=$(mktemp -d)
for i in 0 1 2 3; do OPPTEST=26,$((8500 + 26 * i)) ./$b/h.exe > $T/opp.$i 2>&1 & done
for i in 0 1 2 3; do MERGETEST=${MERGES:-52},$((8000 + ${MERGES:-52} * i)) ./$b/h.exe > $T/merge.$i 2>&1 & done; wait
sum() { awk -v w="$1" -v names="$2" -v d="$TDRV" 'BEGIN {split(names, m, ",")} $1 == w {n[$2] += $3; th[$2] += $4; t[$2] += $5; c[$2] += $6; if (w == "MERGETEST") k[$2] += $7}
  END {for (i = 0; i in n; i++) printf "LOCKS " d " %s: cases %d through %d touches %d crashes %d%s%s\n", m[i + 1], n[i], th[i], t[i], c[i], (w == "MERGETEST" && i == 1 ? sprintf(", a motorcycle set off behind it as it moved over in %d", k[i]) : ""), (d == "auto" && (th[i] < n[i] || t[i] + c[i] > 0) ? " RED" : "")}'; }
cat $T/merge.* | sum MERGETEST "lane end; it comes over; cars,lane end; it comes over; motorcycles,lane end; it goes on; cars,lane end; it goes on; motorcycles"
cat $T/opp.* | sum OPPTEST "opposite left turner; it turns left too,opposite left turner; it goes straight on"
for i in 0 1 2 3; do OPPBACK=1 OPPTEST=52,$((8500 + 52 * i)) ./$b/h.exe > $T/back.$i 2>&1 & done; wait
cat $T/back.* | awk -v d="$TDRV" '/^BACKTEST/ {n[$2] += $3; b[$2] += $4; h[$2] += $5} END {split("a car,a motorcycle,someone on foot", w, ","); for (i = 0; i < 3; i++) printf "BACKS %s, %s behind: cases %d, backed %d, touched %d%s\n", d, w[i + 1], n[i], b[i], h[i], (d == "auto" && h[i] > 0 ? " RED" : "")}'
# In the junction to turn left at the red, one opposite standing over its line: out within 12 s, or both roads wait for each other.
for i in 0 1 2 3; do OVERTEST=26,$((9600 + 26 * i)) ./$b/h.exe > $T/over.$i 2>&1 & done; wait
cat $T/over.* | awk -v d=$TDRV '/^OVERTEST/ {n += $2; l += $3; v += $4; t += $5 + $6; s += $7; if ($8 > m) m = $8} END {printf "OVER %s: cases %d, in the junction over 12 s %d, never out %d, touched %d%s, %.1f s on average, %.1f at most\n", d, n, l, v, t, (d == "auto" && l + t > 0 ? " RED" : ""), s / n, m}'
# The same, but that car does not stay (208 cases): its light goes green, or it drives off over its red, looking at nothing.
# RED: any touch by one with a green; by one over its red more than 3 in 104 (it can run into the ego's tail), or a crash.
for i in 0 1 2 3; do OVERGO=1 OVERTEST=52,$((10600 + 52 * i)) ./$b/h.exe > $T/overgo.$i 2>&1 & done; wait
cat $T/overgo.* | awk -v d=$TDRV '/^OVERTEST/ {n += $2; l += $3; k += $6; if ($8 > m) m = $8} /^OVER case/ && !/touches 0 crashes 0/ {if (/goes green/) g++; else r++} /^OVER case/ && /touches 0 crashes 0/ && !/ego out after (1[2-9]|[2-9][0-9])/ {c++} END {printf "OVER goes %s: cases %d, touched by one with a green %d of %d, by one over its red %d of %d, crashes %d%s, clean but within 0.5 m %d, over 12 s %d (%.1f at most)\n", d, n, g, n / 2, r, n / 2, k, (d == "auto" && (g + k > 0 || r > 3 * n / 208) ? " RED" : ""), c, l, m}'
# And one coming up from there to turn left itself, on a green for both: the two do not stop for each other.
for i in 0 1 2 3; do OVERLEFT=1 OVERTEST=26,$((10900 + 26 * i)) ./$b/h.exe > $T/overleft.$i 2>&1 & done; wait
cat $T/overleft.* | awk -v d=$TDRV '/^OVERTEST/ {n += $2; l += $3; t += $5 + $6; s += $7; if ($8 > m) m = $8} END {printf "OVER both left %s: cases %d, in the junction over 12 s %d, touched %d%s, %.1f s on average, %.1f at most\n", d, n, l, t, (d == "auto" && l + t > 0 ? " RED" : ""), s / n, m}'
# And one over its red while someone is on the crossing the turn ends over. RED: the person touched. (The car that runs its red is counted
# only: braking for the person comes first, and it is the other one that is at fault.)
for i in 0 1 2 3; do OVERMAN=1 OVERGO=1 OVERTEST=26,$((11000 + 26 * i)) ./$b/h.exe > $T/overman.$i 2>&1 & done; wait
cat $T/overman.* | awk -v d=$TDRV 'BEGIN {m = 99} /^OVERMAN [0-9]/ {n += $2; p += $3; c += $4; x += $5; if ($6 > h) h = $6; if ($7 < m) m = $7} END {printf "OVER and someone on foot %s: cases %d, person touched %d%s, least room %.2f m; car over its red touched %d, crashed %d (%.1f m/s at most)\n", d, n, p, (d == "auto" && p > 0 ? " RED" : ""), m, c, x, h}'
# Stuck askew part way into a lane change, and backing off (the autopilot does that whoever drives, so only for it).
[ $TDRV = auto ] && { for i in 0 1 2 3; do ANGLETEST=26,$((9400 + 26 * i)) ./$b/h.exe > $T/angle.$i 2>&1 & done; wait
cat $T/angle.* | awk '/^ANGLETEST/ {n += $2; b += $3; p += $4; k += $5; t += $6 + $7; if ($8 > f) f = $8} END {printf "ANGLE: cases %d, backed off %d (%.1f m at most), tail over the kerb %d, touched %d, past the van in 45 s %d%s\n", n, b, f, k, t, p, (k + t > 0 ? " RED" : "")}'; }
grep -hE "^(MERGE|OPP) case|^   BACK case" $T/* | cut -c1-330 | head -8; [ -n "$LOCKLOG" ] && grep -hE "^(MERGE|OPP) case" $T/* > $LOCKLOG; ./kerbs.sh "locks $TDRV" $T/*; rm -rf $T
