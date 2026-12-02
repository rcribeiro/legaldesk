#!/usr/bin/env bash
# Oracle test shards (ADR-0026), shared by `make test-oracle-shard` and CI so both run the same commands.
#
# Every Host.Api.Tests class is packed into SHARDS shards by its measured time (scripts/oracle-shard-timings.tsv,
# longest first, each into the lightest shard); the last shard also runs every other test project (Pre-load into
# Oracle included; LEGALDESK_TEST_LEGACY=1), counted as "@other-projects". Every class must have its row: a missing one
# fails every shard (a new class gets an estimate until the next refresh), so the packing can't go stale silently. Every shard checks
# that the packing assigns each listed class exactly once, and fails otherwise.
#
#   1..SHARDS        run that shard; writes xUnit XML reports to TestResults/oracle-shard-N, prints each class's
#                    time and the shard's, and warns past WARN_MINUTES (time to refresh the timings file)
#   plan             print the packing: estimated minutes and classes per shard, stale rows of the timings file
#   timings XML...   print a fresh timings file from the xUnit XML reports CI uploads (oracle-timings-N artifacts):
#                      gh run download <run-id> -p 'oracle-timings-*' -D /tmp/t
#                      scripts/test-oracle-shard.sh timings $(find /tmp/t -name '*.xml') > scripts/oracle-shard-timings.tsv
# Extra arguments after the shard number go to `dotnet test`.
set -euo pipefail
cd "$(dirname "$0")/.."

SHARDS=6          # keep in sync with the backend-oracle matrix in .github/workflows/ci.yml
WARN_MINUTES=25   # a shard's tests past this: refresh the timings file (or add a shard)
TIMINGS=scripts/oracle-shard-timings.tsv
NS=LegalDesk.Host.Api.Tests
DLL=tests/Host.Api.Tests/bin/Debug/net10.0/$NS.dll

# Host.Api.Tests' test classes, from the built assembly (xUnit lists them without starting any fixture).
classes() {
  [[ -f "$DLL" ]] || dotnet build tests/Host.Api.Tests -v quiet -nologo >&2
  dotnet "$DLL" -list classes | tr -d '\r' | sed -n "s/^$NS\.//p"
}

# "shard<TAB>class<TAB>seconds" for every class, and "<last shard><TAB>@other-projects<TAB>seconds".
plan() {
  local list out
  list=$(classes)
  [[ -n "$list" ]] || { echo "No test classes listed from $DLL" >&2; exit 1; }
  # Every class needs its row in the timings file: a missing one would be packed as the median and the shards drift until one
  # passes the job's timeout. A new class gets an estimate here (its tests' seconds on Oracle), replaced by the next refresh.
  local missing
  missing=$(comm -23 <(sort -u <<< "$list") <(grep -v '^#' "$TIMINGS" | cut -f1 | sort -u))
  if [[ -n "$missing" ]]; then
    echo "::error title=Oracle shard timings::Host.Api.Tests classes missing from $TIMINGS (add each with an estimate in seconds, or refresh it with $0 timings):" >&2
    sed 's/^/  /' <<< "$missing" >&2
    exit 1
  fi
  out=$(awk -F'\t' -v timings="$TIMINGS" '
    BEGIN {
      while ((getline line < timings) > 0) {
        if (line ~ /^#/ || line == "") continue
        split(line, f, "\t"); w[f[1]] = f[2] + 0
        if (f[1] !~ /^@/) known[++k] = f[2] + 0
      }
      for (i = 2; i <= k; i++) { v = known[i]; for (j = i - 1; j >= 1 && known[j] > v; j--) known[j + 1] = known[j]; known[j + 1] = v }
      median = k ? known[int((k + 1) / 2)] : 60
    }
    { print (($1 in w) ? w[$1] : median) "\t" $1 }
  ' <<< "$list" | sort -t$'\t' -k1,1nr -k2,2 | awk -F'\t' -v shards="$SHARDS" -v timings="$TIMINGS" '
    BEGIN {
      other = 600
      while ((getline line < timings) > 0) { split(line, f, "\t"); if (f[1] == "@other-projects") other = f[2] + 0 }
      for (s = 1; s <= shards; s++) load[s] = 0
      load[shards] = other
      print shards "\t@other-projects\t" other
    }
    {
      best = 1
      for (s = 2; s <= shards; s++) if (load[s] < load[best]) best = s
      load[best] += $1
      print best "\t" $2 "\t" $1
    }')
  # Completeness: every listed class in exactly one shard, and nothing else.
  local assigned
  assigned=$(awk -F'\t' '$2 !~ /^@/ { print $2 }' <<< "$out" | sort)
  if [[ "$assigned" != "$(sort -u <<< "$list")" ]]; then
    echo "The packing doesn't assign every Host.Api.Tests class exactly once:" >&2
    diff <(sort -u <<< "$list") <(echo "$assigned") >&2 || true
    exit 1
  fi
  echo "$out"
}

# Seconds per test class (the sum of its tests) from xUnit XML reports: "Namespace.Class<TAB>seconds".
class_times() {
  cat "$@" | grep -o '<test [^>]*>' | awk '
    { c = ""; t = 0
      if (match($0, / type="[^"]*"/)) c = substr($0, RSTART + 7, RLENGTH - 8)
      if (match($0, / time="[^"]*"/)) t = substr($0, RSTART + 7, RLENGTH - 8) + 0
      if (c != "") sum[c] += t }
    END { for (c in sum) printf "%s\t%.0f\n", c, sum[c] }'
}

run_shard() {
  local shard=$1; shift
  [[ "$shard" =~ ^[0-9]+$ ]] && ((shard >= 1 && shard <= SHARDS)) || { echo "unknown shard $shard (1..$SHARDS)" >&2; exit 2; }
  export LEGALDESK_TEST_DATABASE=oracle
  local results="$PWD/TestResults/oracle-shard-$shard" status=0 start=$SECONDS
  rm -rf "$results"; mkdir -p "$results"

  local packing mine=()
  packing=$(plan) # outside a process substitution, so a failed listing stops the shard instead of running nothing
  mapfile -t mine < <(awk -F'\t' -v s="$shard" '$1 == s && $2 !~ /^@/ { print $2 }' <<< "$packing")
  echo "Shard $shard of $SHARDS: ${#mine[@]} Host.Api.Tests classes: ${mine[*]}"
  echo "::group::The packing of every shard (estimated seconds per class)"
  echo "$packing"
  echo "::endgroup::"
  # Each test's result as it finishes (--output Detailed), and a test that hangs for 10 minutes is named, dumped (mini) into the
  # results directory and failed, instead of the job being cancelled at its timeout with no log.
  local diagnose=(--output Detailed --hangdump --hangdump-timeout 10m --hangdump-type Mini)
  if ((${#mine[@]})); then
    local f=()
    for c in "${mine[@]}"; do f+=(--filter-class "$NS.$c"); done
    dotnet test --project tests/Host.Api.Tests "${f[@]}" \
      --results-directory "$results" --report-xunit-xml --report-xunit-xml-filename Host.Api.Tests.xml "${diagnose[@]}" "$@" || status=1
  fi
  if ((shard == SHARDS)); then
    echo "Shard $shard also runs every other test project."
    export LEGALDESK_TEST_LEGACY=1
    local p d
    for p in tests/*/*.csproj; do
      d=$(dirname "$p")
      [[ "$d" == tests/Host.Api.Tests || "$d" == tests/TestSupport ]] && continue
      echo "$(date -u +%H:%M:%S) $d starts"
      dotnet test --project "$d" --results-directory "$results" \
        --report-xunit-xml --report-xunit-xml-filename "$(basename "$d").xml" "${diagnose[@]}" "$@" || status=1
      echo "$(date -u +%H:%M:%S) $d ends"
    done
  fi

  local minutes=$(((SECONDS - start + 59) / 60)) reports=()
  mapfile -t reports < <(find "$results" -name '*.xml')
  if ((${#reports[@]})); then
    echo "::group::Seconds per class in shard $shard (the sum of its tests)"
    class_times "${reports[@]}" | sort -t$'\t' -k2,2nr || true
    echo "::endgroup::"
  fi
  echo "Shard $shard took $minutes min (warning past $WARN_MINUTES)."
  if ((minutes > WARN_MINUTES)); then
    echo "::warning title=Oracle shard $shard took $minutes min::Refresh $TIMINGS from this run's oracle-timings-* artifacts (scripts/test-oracle-shard.sh timings), or raise SHARDS."
  fi
  return $status
}

case "${1:?usage: $0 1..$SHARDS|plan|timings XML... [dotnet test args]}" in
  plan)
    out=$(plan)
    p=$(awk -F'\t' '$1 == "@parallelism" { print $2 }' "$TIMINGS"); p=${p:-3}
    echo "Estimated test minutes per shard: summed class time / parallelism ($p), or its longest class if longer"
    echo "(a class's tests run one after another). Add about 3 minutes per job for the build and Oracle's start."
    for s in $(seq 1 "$SHARDS"); do
      awk -F'\t' -v s="$s" -v p="$p" '$1 == s { t += $3; n++; if ($2 !~ /^@/ && $3 > m) { m = $3; long = $2 }; names = names " " $2 }
        END { w = t / p; if (m > w) w = m; printf "shard %d  ~%d min (longest %s, %d min)  %d entries:%s\n", s, w / 60, long, m / 60, n, names }' <<< "$out"
    done
    grep -v '^#' "$TIMINGS" | cut -f1 | grep -v '^@' | grep -vxF -f <(cut -f2 <<< "$out") |
      sed 's/^/stale row in the timings file (no such class): /' || true ;;
  timings)
    shift
    (($#)) || { echo "usage: $0 timings report.xml..." >&2; exit 2; }
    # Host.Api.Tests classes run in parallel, so their weight is the sum of their tests' times. The other projects
    # count by their wall time scaled by Host.Api.Tests' parallelism (its summed test time over its wall time), so
    # both weigh in the same unit.
    host=() others=()
    for f in "$@"; do if grep -q "<assembly [^>]*$NS.dll" "$f"; then host+=("$f"); else others+=("$f"); fi; done
    wall() { (($#)) && cat "$@" | grep -o '<assembly [^>]*>' | grep -o ' time="[^"]*"' | cut -d'"' -f2 | awk '{ s += $1 } END { print s + 0 }' || echo 0; }
    hosttimes=$(class_times "${host[@]}" | sed -n "s/^$NS\.//p")
    parallel=$(awk -F'\t' -v w="$(wall "${host[@]}")" '{ s += $2 } END { print (w > 0 ? s / w : 1) }' <<< "$hosttimes")
    echo "# Seconds per Host.Api.Tests class on Oracle (the sum of its tests), from CI's xUnit reports: refresh with"
    echo "# scripts/test-oracle-shard.sh timings. @other-projects is every other test project together (the last shard)."
    awk -v w="$(wall "${others[@]}")" -v p="$parallel" 'BEGIN { printf "@other-projects\t%.0f\n@parallelism\t%.1f\n", w * p, p }'
    sort <<< "$hosttimes" ;;
  *)
    run_shard "$@" ;;
esac
