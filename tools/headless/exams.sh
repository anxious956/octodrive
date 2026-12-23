#!/bin/bash
# usage: exams.sh outNN [forms]  -> the exam's own checks on one build, the forms eight at a time:
#   examNN.txt (the autopilot, 30 forms), manualNN.txt (a scripted person), badNN.txt (drivers who must fail),
#   guardNN.txt (what the safety driver makes of stand-in models), standinNN.txt (stand-in models take the exam)
B=$1; N=${B#out}; F=${2:-30}
seq 0 $((F - 1)) | xargs -P 8 -I{} sh -c "EXAM=$F EFORM={} ./$B/h.exe 2>&1 | grep -v '^EXAM forms' > exam${N}_{}.part"
for f in $(seq 0 $((F - 1))); do cat exam${N}_$f.part; done > exam$N.txt; rm -f exam${N}_*.part
grep "/ 100" exam$N.txt | awk -v n=$F '{s += $1; if ($4 == "PASSED") p++} END {printf "EXAM forms %d: passed %d, mean %.1f\n", n, p, s / n}' >> exam$N.txt
MANUALTEST=1 ./$B/h.exe > manual$N.txt 2>&1 &
BADTEST=1 ./$B/h.exe > bad$N.txt 2>&1 &
GUARDTEST=1 ./$B/h.exe > guard$N.txt 2>&1 &
for m in echo straight nobrake; do (EMODEL=$m EXAM=3 ./$B/h.exe 2>&1 | tail -2 > standin${N}_$m.part) & done
(EMODEL=straight EALONE=1 EXAM=3 ./$B/h.exe 2>&1 | tail -2 > standin${N}_zalone.part) &
wait
cat standin${N}_*.part > standin$N.txt; rm -f standin${N}_*.part
tail -1 exam$N.txt
