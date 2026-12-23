#!/bin/bash
# usage: suite.sh outNN
B=$1; S=101,102,103,104,105,106,107,108,109,110,111,112,113,114,115,116,117,118,119,120,121,122,123,124,125,126,127,128,129,130,131,132,133,134,135,136,137,138,139,140
for M in DAY NIGHTRAIN; do
  if [ $M = DAY ]; then E=""; else E="NIGHT=1 RAIN=1"; fi
  f=t40_$M.txt
  env $E ./$B/h.exe 5 $S 2>&1 | grep -E "^seed|CRASH|STUCK|RED t|TOUCH|zebra still|animals|limits" > $f
  echo "== $M runs $(grep -c '^seed' $f) bad $(grep '^seed' $f | grep -vc 'crashes 0 touches 0 red 0')"
  grep -E "CRASH|TOUCH|RED t|STUCK" $f | head -5
  awk '/STUCK|CRASH|TOUCH/ {g=1} g && /^seed/ {print; g=0}' $f
  grep -o "longest stop [0-9]* s" $f | sort -t' ' -k3 -n | tail -1
  awk '/zebra still/ {z+=$3; split($0,a,"to look "); c+=a[2]+0; split($0,b,"held by it "); h+=b[2]+0; split($0,q,"within 3 m "); ps+=q[2]+0; split($0,g,"closest "); gv=g[2]+0; if (mg==""||gv<mg) mg=gv} END {print "zebra", z, "creeping to look", c, "people held by it", h, "people passing within 3 m", ps, "closest", mg}' $f
  grep -o "animals crossing [0-9]*" $f | awk '{s+=$3} END {print "animal crossings", s}'
  grep -o "closest to one [0-9.-]* m (ego v [0-9.]*" $f | grep -v " 99" | sort -t' ' -k4 -n | head -1
done
for E in "" "NIGHT=1 RAIN=1"; do env ANIMALTEST=1 $E ./$B/h.exe 1 1 2>&1 | awk -v e="$E" '/animal test/ {n++; if ($0 !~ /crashes 0/) bad++; match($0,/closest [0-9.]+/); c=substr($0,RSTART+8,RLENGTH-8)+0; s+=c; if (min==""||c<min) min=c} END {printf "animal test %s: %d triggered, %d crashes, closest %.1f, mean %.1f\n", (e==""?"day":e), n, bad, min, s/n}'; done
echo "bus test clean $(BUSTEST=1 ./$B/h.exe 1 1 2>&1 | grep 'bus test' | grep -c 'crashes 0 ,.*touches 0 ')/33"
for M in DAY NIGHTRAIN; do f=t40_$M.txt; awk -v m=$M '/limits/ {o+=$6; n++; split($0,a,"mean moving "); mv+=a[2]+0; split($0,b,"DUR stops "); ds+=b[2]+0; split($0,c,"DUR run "); dr+=c[2]+0; split($0,d,"priority run "); pr+=d[2]+0} END {printf "%s: over-limit %.1f s, mean moving %.0f km/h, DUR stops %d, DUR runs %d, priority runs %d\n", m, o, mv/n, ds, dr, pr}' $f; done
