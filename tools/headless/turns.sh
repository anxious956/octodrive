#!/bin/bash
# ./turns.sh <build> <auto|echo|model> [weights] [cases a side, 104]   turns with someone put on the crossing they end over,
# alone (no safety driver), three ways: there in time to stop for; "late" (TPOP: right in front of it too); "wide" (TWIDE:
# speeds, people and junctions no model was taught on). A line a side: touched, how fast, the least room (body to person).
b=$1; drv=$2; w=${3:-../../train/planner/planner.bytes}; n=$(( (${4:-104} + 7) / 8 )); T=$(mktemp -d)
for kind in in_time late wide; do
  for i in 0 1 2 3 4 5 6 7; do
    ( [ $kind = late ] && export TPOP=1; [ $kind = wide ] && export TWIDE=1; TDRV=$drv PNET=$w TURNTEST=$n,$((5000 + n * i)) ./$b/h.exe > $T/$kind.$i 2>&1 ) &
  done; wait
  for side in left right; do
    room=$(cat $T/$kind.* | awk -v s=$side '/^TROOM/ && $3 == s {for (i = 4; i <= NF; i++) print $i}' | sort -n | awk '{a[NR] = $1} END {if (NR) printf "least %.2f, tenth %.2f, median %.2f m, under 1 m %d", a[1], a[int(NR / 10) + 1], a[int((NR + 1) / 2)], u; else printf "-"} {if ($1 < 1) u++}')
    hits=$(cat $T/$kind.* | awk -v s=$side '/^THIT/ && $3 == s {for (i = 4; i <= NF; i++) printf "%s ", $i}')
    cat $T/$kind.* | awk -v s=$side -v k=$kind -v d=$drv -v room="$room" -v hits="$hits" '/^TURNTEST/ && $3 == s ":" {c += $5; t += $7; m += $9; h += $11; x += $13; q += $18 * $7}
      /^TLATE/ && $3 == s {for (i = 4; i <= NF; i++) {ln++; ls += $i; if ($i > lx) lx = $i}}
      END {split(room, rq, " "); near_ = rq[2] + 0; printf "TURNS %s %s %s: cases %d through %d someone there %d touched %d crashed %d%s | room %s | hit at m/s: %s| %.1f s a turn, late to go %.2f s, most %.2f\n", d, k, s, c, t, m, h, x, (d == "auto" && k == "in_time" && h + x > 0 ? " RED" : "") (d == "auto" && c - t > 0.02 * c ? " RED: turns never made" : "") (d == "auto" && s == "left" && near_ < 4.5 ? " RED: nearer to people than the 5 m it kept" : ""), room, hits, (t ? q / t : 0), (ln ? ls / ln : 0), lx}'
  done
done
grep -hE "TURN (case|never|close)" $T/* | sort | uniq > ${TURNLOG:-/dev/null}; ./kerbs.sh "turns $drv" $T/*; rm -rf $T
