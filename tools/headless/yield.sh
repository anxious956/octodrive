#!/bin/bash
# ./yield.sh <build>   the regression's 400 crossings from a YOL VER side road, in eight parts.
T=$(mktemp -d); for f in 100 125 150 175 51000 51025 73000 73025; do DURTEST=1 YIELDRUNS=25,$f ./$1/h.exe 1 1 > $T/$f 2>&1 & done; wait
cat $T/* | grep "DUR test" | awk '{n += $3; t += $5; split($0, p, "priority runs "); pr += p[2] + 0; split($0, w, "waited mean "); s += w[2] + 0; split($0, c, "crashes "); cr += c[2] + 0; k++} END {printf "YOL VER crossed %d times: not through in a minute %d (%.1f%%), out in front of a car %d, crashes %d, waited %.1f s\n", n, n - t, 100 * (n - t) / n, pr, cr, s / k}'
grep -h "DUR case" $T/* > ${YIELDLOG:-/dev/null}; ./kerbs.sh "yield" $T/*; rm -rf $T
