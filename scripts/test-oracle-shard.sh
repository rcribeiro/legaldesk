#!/usr/bin/env bash
# Oracle test shards (ADR-0026), shared by `make test-oracle-shard` and CI so both run the same commands.
#
# Every Host.Api.Tests class is packed into SHARDS shards by its measured time (scripts/oracle-shard-timings.tsv,
# longest first, each into the lightest shard); the last shard also runs every other test project (Pre-load into
# Oracle included; LEGALDESK_TEST_LEGACY=1), counted as "@other-projects". A class missing from the file (a new one)
# counts as the median class, so new classes spread over the shards instead of piling up in one.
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

SHARDS=5          # keep in sync with the backend-oracle matrix in .github/workflows/ci.yml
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
  local list
  list=$(classes)
  [[ -n "$list" ]] || { echo "No test classes listed from $DLL" >&2; exit 1; }
  awk -F'\t' -v timings="$TIMINGS" '
    BEGIN {
      while ((getline line < timings) > 0) {
        if (line ~ /^#/ || line == "") continue
        split(line, f, "\t"); w[f[1]] = f[2] + 0
        if (f[1] != "@other-projects") known[++k] = f[2] + 0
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
    }'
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
  if ((${#mine[@]})); then
    local f=()
    for c in "${mine[@]}"; do f+=(--filter-class "$NS.$c"); done
    dotnet test --project tests/Host.Api.Tests "${f[@]}" \
      --results-directory "$results" --report-xunit-xml --report-xunit-xml-filename Host.Api.Tests.xml "$@" || status=1
  fi
  if ((shard == SHARDS)); then
    echo "Shard $shard also runs every other test project."
    export LEGALDESK_TEST_LEGACY=1
    local p d
    for p in tests/*/*.csproj; do
      d=$(dirname "$p")
      [[ "$d" == tests/Host.Api.Tests || "$d" == tests/TestSupport ]] && continue
      dotnet test --project "$d" --results-directory "$results" \
        --report-xunit-xml --report-xunit-xml-filename "$(basename "$d").xml" "$@" || status=1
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
    for s in $(seq 1 "$SHARDS"); do
      awk -F'\t' -v s="$s" '$1 == s { t += $3; n++; names = names " " $2 }
        END { printf "shard %d  ~%d min  %d entries:%s\n", s, t / 60, n, names }' <<< "$out"
    done
    grep -v '^#' "$TIMINGS" | cut -f1 | grep -v '^@' | grep -vxF -f <(cut -f2 <<< "$out") |
      sed 's/^/stale row in the timings file (no such class): /' || true ;;
  timings)
    shift
    (($#)) || { echo "usage: $0 timings report.xml..." >&2; exit 2; }
    echo "# Seconds per Host.Api.Tests class on Oracle (the sum of its tests), from CI's xUnit reports; see"
    echo "# scripts/test-oracle-shard.sh. @other-projects is every other test project together (the last shard)."
    class_times "$@" | awk -F'\t' -v ns="$NS." '
      index($1, ns) == 1 { print substr($1, length(ns) + 1) "\t" $2; next }
      { other += $2 }
      END { print "@other-projects\t" other + 0 }' | sort ;;
  *)
    run_shard "$@" ;;
esac
