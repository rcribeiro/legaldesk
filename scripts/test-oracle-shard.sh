#!/usr/bin/env bash
# Oracle test shards (ADR-0026), shared by `make test-oracle-shard` and CI so both run the same commands.
#
# The test classes of Host.Api.Tests and Migration.Tests (the slow ones: their tests run against Oracle) are packed into
# SHARDS shards by their predicted wall time, longest first, each into the shard that ends earliest. The last shard also
# runs every other test project and, in CI, the Pre-load into PostgreSQL (@other-projects). Every class must have its row in
# the timings file: a missing one fails every shard (a new class gets an estimate until the next refresh), so the packing
# can't go stale silently. Every shard checks that the packing assigns each listed class exactly once, and fails otherwise.
#
# The prediction, in seconds of wall time per shard, fits CI's measurements within about a minute:
#     @setup + Σ parallel classes / @parallelism + Σ serial classes                        (its Host.Api.Tests classes)
#   + @migration-setup + Σ parallel classes / @migration-parallelism + Σ serial classes    (its Migration.Tests classes, if any)
#   + @other-projects                                                                      (the last shard)
# where a class's seconds are the sum of its tests' times. A class is serial when its collection is defined with
# DisableParallelization = true (read from the source): xUnit runs those alone, after the parallel ones, so their whole
# time adds to the shard; such classes may still go to different shards.
#
# Headroom: the classes share one Oracle Free (2 CPUs), so a class's seconds depend on its neighbours. A DB-heavy mix ran
# 1.3-2x its recorded times (shard 3 in December 2026: predicted 19.5 min, took 27-34 and hit the step's 34-minute timeout
# with no test hanging). Keep the prediction near 19 minutes (10 shards) and add a shard when the plan passes it.
#
#   1..SHARDS        run that shard; writes xUnit XML reports to TestResults/oracle-shard-N, prints each class's
#                    time and the shard's, and warns past WARN_MINUTES (time to refresh the timings file or add a shard)
#   plan             print the packing: predicted minutes and classes per shard, stale rows of the timings file
#   timings DIR...   refresh the timings file from CI's xUnit reports, one directory per run (each class's median):
#                      for r in <run-id>...; do gh run download $r -p 'oracle-timings-*' -D /tmp/t/$r; done
#                      scripts/test-oracle-shard.sh timings /tmp/t/*
# Extra arguments after the shard number go to `dotnet test`.
# CONFIG=Release NO_BUILD=1 runs an already built output (CI's "Build" job) instead of building.
set -euo pipefail
cd "$(dirname "$0")/.."

# TEST_DB=postgres runs the same packing against PostgreSQL (`make test-shard`): the Oracle timings are only weights there,
# since PostgreSQL's per-class times keep roughly the same proportions, so a PostgreSQL shard runs about a third of the work.
TEST_DB=${TEST_DB:-oracle}
if [[ "$TEST_DB" == postgres ]]; then
  SHARDS=3        # keep in sync with the backend-postgres matrix in .github/workflows/ci.yml
  LABEL=pg
else
  SHARDS=10       # keep in sync with the backend-oracle matrix (and the Pre-load step's shard) in .github/workflows/ci.yml
  LABEL=oracle
fi
WARN_MINUTES=22   # a shard's tests past this: refresh the timings file (or add a shard); the CI step's timeout is 34
TIMINGS=scripts/oracle-shard-timings.tsv
HOST=Host.Api.Tests  # its rows are the bare class name
MIG=Migration.Tests  # its rows are Migration.Tests/<class>

# CI builds once (Release, every project) and the shards run that output: CONFIG=Release NO_BUILD=1 (local runs build Debug as before).
CONFIG=${CONFIG:-Debug}
BUILT=()
[[ "${NO_BUILD:-}" == 1 ]] && BUILT=(-c "$CONFIG" --no-build)

dll() { echo "tests/$1/bin/$CONFIG/net10.0/LegalDesk.$1.dll"; }

# The classes of project $1 whose collection is defined with DisableParallelization = true, one per line.
serial_classes() {
  local names
  names=$(cat tests/"$1"/*.cs | tr -d '\r' |
    sed -nE 's/.*\[CollectionDefinition\((nameof\()?"?([A-Za-z0-9_]+)"?\)?, *DisableParallelization *= *true.*/\2/p')
  [[ -n "$names" ]] || return 0
  awk -v names="$names" '
    BEGIN { n = split(names, a, "\n"); for (i = 1; i <= n; i++) want[a[i]] = 1 }
    FNR == 1 { pending = 0 }
    /^[ \t]*\/\// { next }
    /\[Collection\(/ { s = $0; sub(/.*\[Collection\((nameof\()?"?/, "", s); sub(/[")].*/, "", s); pending = (s in want) }
    pending && match($0, /(^|[ \t])class [A-Za-z0-9_]+/) { s = substr($0, RSTART, RLENGTH); sub(/.*class /, "", s); print s; pending = 0 }
  ' tests/"$1"/*.cs | tr -d '\r' | sort -u
}

# "key<TAB>project<TAB>serial (0|1)" for every test class of the packed projects, from the built assemblies (xUnit lists
# them without starting any fixture).
classes() {
  local p d serial
  for p in "$HOST" "$MIG"; do
    d=$(dll "$p")
    [[ -f "$d" ]] || dotnet build "tests/$p" -c "$CONFIG" -v quiet -nologo >&2
    serial=$(serial_classes "$p")
    dotnet "$d" -list classes | tr -d '\r' | sed -n "s/^LegalDesk\.${p//./\\.}\.//p" |
      awk -v p="$p" -v host="$HOST" -v serial="$serial" '
        BEGIN { n = split(serial, a, "\n"); for (i = 1; i <= n; i++) s[a[i]] = 1 }
        { print (p == host ? $0 : p "/" $0) "\t" p "\t" (($0 in s) ? 1 : 0) }'
  done
}

# "shard<TAB>key<TAB>predicted seconds<TAB>project" for every class, and each shard's fixed seconds as "@" rows.
plan() {
  local list out missing
  list=$(classes)
  [[ -n "$list" ]] || { echo "No test classes listed from $(dll "$HOST") and $(dll "$MIG")" >&2; exit 1; }
  # Every class needs its row: without it the packing would guess, and the shards drift until one passes the job's timeout.
  # A new class gets an estimate here (the sum of its tests' seconds on Oracle), replaced by the next refresh.
  missing=$(comm -23 <(cut -f1 <<< "$list" | sort -u) <(grep -v '^#' "$TIMINGS" | cut -f1 | sort -u))
  if [[ -n "$missing" ]]; then
    echo "::error title=Oracle shard timings::Test classes missing from $TIMINGS (add each with an estimate in seconds, or refresh it with $0 timings):" >&2
    sed 's/^/  /' <<< "$missing" >&2
    exit 1
  fi
  out=$(awk -F'\t' -v timings="$TIMINGS" -v host="$HOST" '
    BEGIN {
      while ((getline line < timings) > 0) { if (line ~ /^#/ || line == "") continue; split(line, f, "\t"); w[f[1]] = f[2] + 0 }
      ph = w["@parallelism"] > 0 ? w["@parallelism"] : 3.5; pm = w["@migration-parallelism"] > 0 ? w["@migration-parallelism"] : 3.5
    }
    { secs = w[$1]; printf "%.1f\t%s\t%s\n", ($3 == 1 ? secs : secs / ($2 == host ? ph : pm)), $1, $2 }
  ' <<< "$list" | sort -t$'\t' -k1,1nr -k2,2 | awk -F'\t' -v shards="$SHARDS" -v timings="$TIMINGS" -v host="$HOST" '
    BEGIN {
      while ((getline line < timings) > 0) { split(line, f, "\t"); if (f[1] ~ /^@/) c[f[1]] = f[2] + 0 }
      hs = c["@setup"]; ms = c["@migration-setup"]
      for (s = 1; s <= shards; s++) { load[s] = hs; fixed[s] = hs }
      load[shards] += c["@other-projects"]
      print shards "\t@other-projects\t" c["@other-projects"] "\t-"
    }
    {
      best = 0
      for (s = 1; s <= shards; s++) {
        cost = load[s] + $1 + (($3 != host && !mig[s]) ? ms : 0)
        if (!best || cost < bestcost) { best = s; bestcost = cost }
      }
      if ($3 != host && !mig[best]) { mig[best] = 1; fixed[best] += ms }
      load[best] = bestcost
      print best "\t" $2 "\t" $1 "\t" $3
    }
    END { for (s = 1; s <= shards; s++) print s "\t@setup\t" fixed[s] "\t-" }')
  # Completeness: every listed class in exactly one shard, and nothing else.
  local assigned
  assigned=$(awk -F'\t' '$2 !~ /^@/ { print $2 }' <<< "$out" | sort)
  if [[ "$assigned" != "$(cut -f1 <<< "$list" | sort -u)" ]]; then
    echo "The packing doesn't assign every test class exactly once:" >&2
    diff <(cut -f1 <<< "$list" | sort -u) <(echo "$assigned") >&2 || true
    exit 1
  fi
  echo "$out"
}

# For each xUnit XML report: "W<TAB>project<TAB>wall seconds", and "C<TAB>project<TAB>class<TAB>seconds" (the sum of its tests).
report_times() {
  local f p
  for f in "$@"; do
    p=$(grep -o '<assembly [^>]*>' "$f" | head -1 | grep -o ' name="[^"]*"' | sed -E 's/.*LegalDesk\.(.+)\.dll"$/\1/')
    grep -o '<assembly [^>]*>' "$f" | grep -o ' time="[^"]*"' | cut -d'"' -f2 | awk -v p="$p" '{ s += $1 } END { printf "W\t%s\t%.1f\n", p, s }'
    grep -o '<test [^>]*>' "$f" | awk -v p="$p" '
      { c = ""; t = 0
        if (match($0, / type="[^"]*"/)) c = substr($0, RSTART + 7, RLENGTH - 8)
        if (match($0, / time="[^"]*"/)) t = substr($0, RSTART + 7, RLENGTH - 8) + 0
        if (c != "") sum[c] += t }
      END { pre = "LegalDesk." p "."; for (c in sum) printf "C\t%s\t%s\t%.1f\n", p, (index(c, pre) == 1 ? substr(c, length(pre) + 1) : c), sum[c] }'
  done
}

run_shard() {
  local shard=$1; shift
  [[ "$shard" =~ ^[0-9]+$ ]] && ((shard >= 1 && shard <= SHARDS)) || { echo "unknown shard $shard (1..$SHARDS)" >&2; exit 2; }
  [[ "$TEST_DB" == oracle ]] && export LEGALDESK_TEST_DATABASE=oracle
  local results="$PWD/TestResults/$LABEL-shard-$shard" status=0 start=$SECONDS
  rm -rf "$results"; mkdir -p "$results"

  local packing host=() mig=()
  packing=$(plan) # outside a process substitution, so a failed listing stops the shard instead of running nothing
  mapfile -t host < <(awk -F'\t' -v s="$shard" -v p="$HOST" '$1 == s && $4 == p { print $2 }' <<< "$packing")
  mapfile -t mig < <(awk -F'\t' -v s="$shard" -v p="$MIG" '$1 == s && $4 == p { sub(/^[^\/]*\//, "", $2); print $2 }' <<< "$packing")
  echo "Shard $shard of $SHARDS: ${#host[@]} $HOST classes: ${host[*]}"
  echo "Shard $shard of $SHARDS: ${#mig[@]} $MIG classes: ${mig[*]}"
  echo "::group::The packing of every shard (predicted seconds per class)"
  echo "$packing"
  echo "::endgroup::"
  # Each test's result as it finishes (--output Detailed), and a test that hangs for 10 minutes is named, dumped (mini) into the
  # results directory and failed, instead of the job being cancelled at its timeout with no log.
  local diagnose=(--output Detailed --hangdump --hangdump-timeout 10m --hangdump-type Mini)
  # One test project at a time: each starts its own Oracle (Migration.Tests two), and several at once exhaust a CI runner.
  local p c d f envs
  for p in "$HOST" "$MIG"; do
    f=()
    if [[ "$p" == "$HOST" ]]; then for c in "${host[@]}"; do f+=(--filter-class "LegalDesk.$p.$c"); done
    else for c in "${mig[@]}"; do f+=(--filter-class "LegalDesk.$p.$c"); done; fi
    ((${#f[@]})) || continue
    echo "$(date -u +%H:%M:%S) tests/$p starts ($((${#f[@]} / 2)) classes)"
    # The Pre-load tests read the synthetic legacy Oracle (LEGALDESK_TEST_LEGACY=1); Host.Api.Tests runs without it.
    envs=()
    [[ "$p" == "$MIG" && "$TEST_DB" == oracle ]] && envs=(LEGALDESK_TEST_LEGACY=1)
    env ${envs[@]+"${envs[@]}"} dotnet test --project "tests/$p" ${BUILT[@]+"${BUILT[@]}"} "${f[@]}" \
      --results-directory "$results" --report-xunit-xml --report-xunit-xml-filename "$p.xml" "${diagnose[@]}" "$@" || status=1
    echo "$(date -u +%H:%M:%S) tests/$p ends"
  done
  if ((shard == SHARDS)); then
    echo "Shard $shard also runs every other test project."
    local legacy=(); [[ "$TEST_DB" == oracle ]] && legacy=(LEGALDESK_TEST_LEGACY=1)
    for p in tests/*/*.csproj; do
      d=$(dirname "$p")
      [[ "$d" == "tests/$HOST" || "$d" == "tests/$MIG" || "$d" == tests/TestSupport ]] && continue
      echo "$(date -u +%H:%M:%S) $d starts"
      env ${legacy[@]+"${legacy[@]}"} dotnet test --project "$d" ${BUILT[@]+"${BUILT[@]}"} --results-directory "$results" \
        --report-xunit-xml --report-xunit-xml-filename "$(basename "$d").xml" "${diagnose[@]}" "$@" || status=1
      echo "$(date -u +%H:%M:%S) $d ends"
    done
  fi

  # The provisioning meter summary each test assembly appends to the step summary (tests/TestSupport/ProvisioningTimings.cs),
  # also in the log: a passing test run does not show what its test host prints outside a test.
  if [[ -n "${GITHUB_STEP_SUMMARY:-}" && -f "$GITHUB_STEP_SUMMARY" ]] && grep -q '^Tenant provisioning on ' "$GITHUB_STEP_SUMMARY"; then
    echo "::group::Tenant provisioning in shard $shard (meter LegalDesk.Tenancy)"
    grep -E '^(Tenant provisioning on |Modules by total migration time: )' "$GITHUB_STEP_SUMMARY" || true
    echo "::endgroup::"
  fi

  local minutes=$(((SECONDS - start + 59) / 60)) reports=()
  mapfile -t reports < <(find "$results" -name '*.xml')
  if ((${#reports[@]})); then
    echo "::group::Seconds per class in shard $shard (the sum of its tests)"
    report_times "${reports[@]}" | awk -F'\t' '$1 == "C" { print $2 "." $3 "\t" $4 }' | sort -t$'\t' -k2,2nr || true
    echo "::endgroup::"
  fi
  echo "Shard $shard took $minutes min (warning past $WARN_MINUTES)."
  if ((minutes > WARN_MINUTES)); then
    echo "::warning title=$TEST_DB shard $shard took $minutes min::Refresh $TIMINGS from recent runs' oracle-timings-* artifacts (scripts/test-oracle-shard.sh timings), or raise SHARDS."
  fi
  return $status
}

case "${1:?usage: $0 1..$SHARDS|plan|timings DIR... [dotnet test args]}" in
  plan)
    out=$(plan)
    echo "Predicted minutes per shard: the test step's wall time (the last shard's includes the Pre-load into PostgreSQL)."
    echo "Each job adds about 3.5 minutes for the checkout, build and Oracle image pull."
    for s in $(seq 1 "$SHARDS"); do
      awk -F'\t' -v s="$s" '$1 == s { t += $3; if ($2 !~ /^@/) { n++; names = names " " $2 } }
        END { printf "shard %d  ~%.1f min  %d classes:%s\n", s, t / 60, n, names }' <<< "$out"
    done
    awk -F'\t' '{ t += $3 } END { printf "all shards ~%.0f min of test steps\n", t / 60 }' <<< "$out"
    grep -v '^#' "$TIMINGS" | cut -f1 | grep -v '^@' | grep -vxF -f <(cut -f2 <<< "$out") |
      sed 's/^/stale row in the timings file (no such class): /' || true ;;
  timings)
    shift
    (($#)) || { echo "usage: $0 timings DIR... (one directory of xUnit reports per CI run)" >&2; exit 2; }
    # Each class's median over the runs that have it. Each project's parallelism from the same reports:
    # Σ parallel classes / Σ (report wall - its serial classes - setup). @setup, @migration-setup, @other-projects and the rows
    # of classes no run measured are kept as they are.
    hs=$(serial_classes "$HOST"); ms=$(serial_classes "$MIG")
    times=$(for d in "$@"; do
      mapfile -t x < <(find "$d" -name '*.xml')
      ((${#x[@]})) || continue
      report_times "${x[@]}" | sed "s|^|$d\t|"
    done)
    new=$(awk -F'\t' -v timings="$TIMINGS" -v host="$HOST" -v mig="$MIG" -v hs="$hs" -v ms="$ms" '
      BEGIN {
        n = split(hs, a, "\n"); for (i = 1; i <= n; i++) serial[host "\t" a[i]] = 1
        n = split(ms, a, "\n"); for (i = 1; i <= n; i++) serial[mig "\t" a[i]] = 1
        while ((getline line < timings) > 0) { if (line ~ /^#/ || line == "") continue; split(line, f, "\t"); row[f[1]] = f[2] }
        setup[host] = row["@setup"]; setup[mig] = row["@migration-setup"]
      }
      $2 == "W" { wall[$3] += $4; reports[$3]++ }
      $2 == "C" && ($3 == host || $3 == mig) {
        key = ($3 == host) ? $4 : $3 "/" $4
        v[key] = v[key] " " $5
        if (($3 "\t" $4) in serial) ser[$3] += $5; else par[$3] += $5
      }
      END {
        for (p in wall) if (p == host || p == mig) {
          d = wall[p] - ser[p] - setup[p] * reports[p]
          if (d > 0) row[p == host ? "@parallelism" : "@migration-parallelism"] = sprintf("%.1f", par[p] / d)
        }
        for (key in v) {
          m = split(substr(v[key], 2), x, " ")
          for (i = 2; i <= m; i++) { t = x[i] + 0; for (j = i - 1; j >= 1 && x[j] + 0 > t; j--) x[j + 1] = x[j]; x[j + 1] = t }
          row[key] = sprintf("%.0f", (m % 2) ? x[(m + 1) / 2] : (x[m / 2] + x[m / 2 + 1]) / 2)
        }
        for (key in row) print key "\t" row[key]
      }' <<< "$times")
    {
      grep '^#' "$TIMINGS"
      grep '^@' <<< "$new" | LC_ALL=C sort
      grep -v '^@' <<< "$new" | LC_ALL=C sort
    } > "$TIMINGS.new"
    mv "$TIMINGS.new" "$TIMINGS"
    echo "Refreshed $TIMINGS from $# runs." >&2 ;;
  *)
    run_shard "$@" ;;
esac
