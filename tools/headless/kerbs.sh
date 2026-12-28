#!/bin/bash
# ./kerbs.sh <name> <output files...>   how often a corner of the ego's body stood over the kerb or the island in those runs
# (the KERB lines of P.cs), for the autopilot and for a model at the wheel. RED: over 10 cm, by the autopilot.
name=$1; shift
cat "$@" | awk -v name="$name" '/^KERB/ {w = $2; seen[w] = 1; n[w] += $3; o[w] += $4; if ($5 + 0 > m[w]) {m[w] = $5 + 0; at[w] = $0; sub(/.*furthest \(m\) */, "", at[w])}}
  END {for (w in seen) printf "KERB %s, %s: over it %d times, by over 10 cm %d%s, %.0f cm at most %s\n", name, w, n[w], o[w], (w == "auto" && o[w] > 0 ? " RED" : ""), 100 * m[w], at[w]}'
