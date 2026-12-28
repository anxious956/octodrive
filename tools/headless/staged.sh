#!/bin/bash
# ./staged.sh <build> <auto|echo|model> [weights]   what no ordinary drive shows, put in front of a driver alone: a car over its
# red light and one that stops at it (side.sh), the car ahead stopping dead (P.cs LeadTest), someone on the crossing a turn
# at the roundabout ends over, in time and late (P.cs TurnTest, TROUND). turns.sh has the ordinary turns.
# Then a child from between parked cars (dart.sh).
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; T=$(mktemp -d); red() { [ $drv = auto ] && [ $1 -gt 0 ] && echo " RED"; }
./side.sh $b $drv $w
for i in 0 1 2 3 4 5 6 7; do TDRV=$drv PNET=$w LEADTEST=13,$((7000 + 13 * i)) ./$b/h.exe > $T/lead.$i 2>&1 & done; wait
h=$(cat $T/lead.* | awk '/^LEADTEST/ {n += $6} END {print n + 0}')
echo "LEAD $drv: cases 104 hit $h$(red $h) $(grep -h '^LEAD case.*hit at' $T/lead.* | awk '{for (i = 1; i < NF; i++) if ($i == "at" && $(i-1) == "hit") {s += $(i+1); if ($(i+1) > m) m = $(i+1); n++}} END {if (n) printf "at %.1f m/s, most %.1f", s / n, m}')"
for i in 0 1 2 3 4 5 6 7; do ( [ $i -gt 3 ] && export TPOP=1; TROUND=1 TDRV=$drv PNET=$w TURNTEST=13,$((5000 + 13 * (i % 4))) ./$b/h.exe > $T/ring.$i 2>&1 ) & done; wait
for k in "in_time 0 1 2 3" "late 4 5 6 7"; do set -- $k; n=$1; shift
  t=$(for i in $@; do cat $T/ring.$i; done | awk '/^TURNTEST/ {c += $5; t += $7; m += $9; h += $11 + $13} /^TROOM/ {for (i = 4; i <= NF; i++) if (l == "" || $i < l) l = $i} END {printf "%d %d %d %d %.2f", c, t, m, h, l}'); set -- $t
  echo "RING $drv $n: cases $1 through $2 someone there $3 touched or crashed $4$([ $n = in_time ] && red $4), least room $5 m"
done
./dart.sh $b $drv $w
# Speeds and timings no lesson has (TWIDE): for a model the only rows here that are not what it was taught.
echo "-- not taught in kind:"; TWIDE=1 ./side.sh $b $drv $w
for i in 0 1 2 3 4 5 6 7; do TWIDE=1 TDRV=$drv PNET=$w LEADTEST=13,$((7000 + 13 * i)) ./$b/h.exe > $T/leadw.$i 2>&1 & done; wait
echo "LEAD wide $drv: cases 104 hit $(cat $T/leadw.* | awk '/^LEADTEST/ {n += $6} END {print n + 0}')"
[ -n "$STAGELOG" ] && grep -hE "^LEAD case|TURN (case|never)" $T/* > $STAGELOG; rm -rf $T
