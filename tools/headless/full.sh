#!/bin/bash
# usage: full.sh outNN  -> everything, into finalNN.txt
B=$1; O=final${B#out}.txt
{
./suite.sh $B
for f in t40_DAY.txt t40_NIGHTRAIN.txt; do
  echo "$f right pass $(grep -o 'right pass [0-9]*' $f | awk '{s+=$3} END {print s+0}')"
  grep -o "roundabout: ego in [0-9]* run [0-9]*, traffic in [0-9]*, overlaps [0-9]*" $f | awk -v f=$f '{e+=$4; r+=$6; t+=$9; o+=$11} END {print f, "round ego in", e, "runs", r, "traffic in", t, "overlaps", o}'
done
for E in "" "RAIN=1" "TRUTH=1"; do env DURTEST=1 $E ./$B/h.exe 1 1 2>&1 | grep "DUR test" | sed "s/^/$E /"; done
for E in "" "EVJ=1"; do env EVTEST=1 $E ./$B/h.exe 1 1 2>&1 | grep "EV test" | sed "s/^/$E /"; done
COURTESYTEST=1 ./$B/h.exe 1 1 2>&1 | grep "courtesy test"
for E in "" "NIGHT=1"; do env ROUNDTEST=1 $E ./$B/h.exe 1 1 2>&1 | grep "ROUND test\|round test" | sed "s/^/$E /"; done
} > $O 2>&1
