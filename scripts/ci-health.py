#!/usr/bin/env python3
"""Weekly CI health report (ci/budgets.json, .github/workflows/ci-health.yml).

Reads the last DAYS days of the CI workflow's runs through `gh api`, prints a Markdown report (also to $GITHUB_STEP_SUMMARY),
creates or updates the single open issue labelled `ci-health` and sets the label `ci-regression` when a median is more than
10% over its budget or a test flaked twice. Environment: REPO (owner/name), GH_TOKEN. `--dry-run` prints without touching issues.
"""
import datetime as dt
import json
import os
import re
import subprocess
import sys
import tempfile
import time
import zipfile
from concurrent.futures import ThreadPoolExecutor
from collections import defaultdict
from statistics import median

REPO = os.environ.get("REPO", "")
DAYS = 7
SLOW = 20
DRY = "--dry-run" in sys.argv
OVER = 1.10
MAX_RUNS = 400


def gh(*args, check=True):
    p = subprocess.run(["gh", *args], capture_output=True, text=True)
    if p.returncode and check:
        raise SystemExit(f"gh {' '.join(args)} failed: {p.stderr.strip()}")
    return p.stdout


def api_lines(path, jq, **params):
    """One JSON object per line from a paginated `gh api` call; retried a few times, since the API sometimes fails or limits."""
    args = ["api", "-X", "GET", path, "--paginate", "--jq", jq]
    for k, v in params.items():
        args += ["-f", f"{k}={v}"]
    for attempt in range(4):
        p = subprocess.run(["gh", *args], capture_output=True, text=True)
        if p.returncode == 0:
            return [json.loads(line) for line in p.stdout.splitlines() if line.strip().startswith("{")]
        time.sleep(2 * (attempt + 1))
    print(f"warning: {path} failed: {p.stderr.strip()[:200]}", file=sys.stderr)
    return []


def ts(s):
    return dt.datetime.fromisoformat(s.replace("Z", "+00:00")) if s else None


def secs(a, b):
    return (ts(b) - ts(a)).total_seconds() if a and b else None


def pct(values, q):
    v = sorted(values)
    if not v:
        return None
    i = min(len(v) - 1, max(0, int(round(q * (len(v) - 1)))))
    return v[i]


def mins(x):
    return "-" if x is None else f"{x / 60:.1f}"


def stats(values):
    return (median(values), pct(values, 0.9)) if values else (None, None)


def family(name):
    return re.sub(r"\s*\(shard \d+\)\s*$", "", name)


def load():
    since = (dt.datetime.now(dt.timezone.utc) - dt.timedelta(days=DAYS)).strftime("%Y-%m-%dT%H:%M:%SZ")
    runs = api_lines(
        f"repos/{REPO}/actions/workflows/ci.yml/runs",
        ".workflow_runs[] | {id, event, conclusion, status, run_attempt, run_started_at, updated_at, head_sha, head_branch} | tojson",
        per_page=100, created=f">={since}", status="completed",
    )
    runs = runs[:MAX_RUNS]
    def jobs_of(r):
        r["jobs"] = api_lines(
            f"repos/{REPO}/actions/runs/{r['id']}/jobs",
            ".jobs[] | {id, name, conclusion, created_at, started_at, completed_at, run_attempt} | tojson",
            per_page=100, filter="all",
        )

    with ThreadPoolExecutor(8) as ex:  # one request per run, independent
        list(ex.map(jobs_of, runs))
    return runs


def failed_tests(run_id, job):
    """Names of the tests a failed job attempt reported: the xUnit report artifact of the shard if it has one, else the log."""
    names = set()
    m = re.search(r"\(shard (\d+)\)", job["name"])
    if m and "Oracle" in job["name"]:
        names |= from_artifact(run_id, f"oracle-timings-{m.group(1)}")
    if not names:
        log = gh("api", f"repos/{REPO}/actions/jobs/{job['id']}/logs", check=False)
        for line in log.splitlines():
            line = re.sub(r"^\S+Z\s+", "", line)  # timestamp prefix
            mm = re.match(r"\s*failed (\S+)", line) or re.match(r"\s*\d+\) \[[^\]]*\] › (.+)", line)
            if mm:
                names.add(mm.group(1).strip())
    return names


def from_artifact(run_id, artifact):
    names = set()
    arts = api_lines(f"repos/{REPO}/actions/runs/{run_id}/artifacts", ".artifacts[] | {id, name, expired} | tojson", per_page=100)
    for a in arts:
        if a["name"] != artifact or a["expired"]:
            continue
        with tempfile.TemporaryDirectory() as d:
            z = os.path.join(d, "a.zip")
            with open(z, "wb") as f:
                f.write(subprocess.run(["gh", "api", f"repos/{REPO}/actions/artifacts/{a['id']}/zip"], capture_output=True).stdout)
            try:
                with zipfile.ZipFile(z) as zf:
                    for n in zf.namelist():
                        if n.endswith(".xml"):
                            xml = zf.read(n).decode("utf-8", "replace")
                            for t in re.findall(r"<test [^>]*>", xml):
                                if 'result="Fail"' in t:
                                    mm = re.search(r' name="([^"]*)"', t)
                                    if mm:
                                        names.add(mm.group(1))
            except zipfile.BadZipFile:
                pass
    return names


def class_seconds(runs):
    """Median seconds per test class over the successful main runs' oracle-timings artifacts."""
    per = defaultdict(list)

    def one(r):
        arts = api_lines(f"repos/{REPO}/actions/runs/{r['id']}/artifacts", ".artifacts[] | {id, name, expired} | tojson", per_page=100)
        total = defaultdict(float)
        for a in arts:
            if not a["name"].startswith("oracle-timings-") or a["expired"]:
                continue
            with tempfile.TemporaryDirectory() as d:
                z = os.path.join(d, "a.zip")
                with open(z, "wb") as f:
                    f.write(subprocess.run(["gh", "api", f"repos/{REPO}/actions/artifacts/{a['id']}/zip"], capture_output=True).stdout)
                try:
                    with zipfile.ZipFile(z) as zf:
                        for n in zf.namelist():
                            if not n.endswith(".xml"):
                                continue
                            xml = zf.read(n).decode("utf-8", "replace")
                            proj = (re.search(r"LegalDesk\.([A-Za-z.]+)\.dll", xml) or [None, ""])[1]
                            for t in re.findall(r"<test [^>]*>", xml):
                                c = re.search(r' type="([^"]*)"', t)
                                tm = re.search(r' time="([^"]*)"', t)
                                if c and tm:
                                    cls = c.group(1).replace(f"LegalDesk.{proj}.", "")
                                    key = cls if proj == "Host.Api.Tests" else f"{proj}/{cls}"
                                    total[key] += float(tm.group(1))
                except zipfile.BadZipFile:
                    pass
        return total

    mains = [r for r in runs if r["event"] == "push" and r["conclusion"] == "success"][:8]
    with ThreadPoolExecutor(4) as ex:
        for total in ex.map(one, mains):
            for k, v in total.items():
                per[k].append(v)
    return {k: median(v) for k, v in per.items()}


def committed_timings():
    out = {}
    try:
        for line in open("scripts/oracle-shard-timings.tsv"):
            if line.startswith("#") or not line.strip():
                continue
            k, _, v = line.rstrip("\n").partition("\t")
            if not k.startswith("@"):
                out[k] = float(v)
    except OSError:
        pass
    return out


def main():
    if not REPO:
        raise SystemExit("REPO is not set")
    budgets = json.load(open("ci/budgets.json"))
    runs = load()
    lines, regress = [], []

    # Rounds (first attempt, whole run) -------------------------------------------------------------------------------
    def run_span(r):
        """First job start to last job end: the round without the wait for a first runner (jobs wait on each other, not counted)."""
        js = [j for j in r["jobs"] if j["conclusion"] not in ("skipped", None) and j["started_at"] and j["completed_at"]]
        return secs(min(j["started_at"] for j in js), max(j["completed_at"] for j in js)) if js else None

    def round_secs(rs):
        return [v for v in (run_span(r) for r in rs if r["conclusion"] == "success" and r["run_attempt"] == 1) if v is not None]

    def has_oracle(r):
        return any(j["name"].startswith("Backend tests on Oracle") and j["conclusion"] not in ("skipped", None) for j in r["jobs"])

    groups = {
        "Pull request rounds with backend tests": round_secs([r for r in runs if r["event"] == "pull_request" and has_oracle(r)]),
        "Pull request rounds, all": round_secs([r for r in runs if r["event"] == "pull_request"]),
        "Main runs": round_secs([r for r in runs if r["event"] == "push"]),
    }
    lines += [f"# CI health, last {DAYS} days", "", f"{len(runs)} completed runs of ci.yml.", "", "## Wall time per round (successful runs, first job start to last job end, minutes)", "",
              "| Round | Runs | Median | p90 | Budget |", "|---|---|---|---|---|"]
    backend_median = None
    for name, vals in groups.items():
        m, p = stats(vals)
        budget = ""
        if name.startswith("Pull request rounds with"):
            backend_median = m
            budget = str(budgets["backendPrRoundMinutes"])
        lines.append(f"| {name} | {len(vals)} | {mins(m)} | {mins(p)} | {budget} |")

    # Jobs ------------------------------------------------------------------------------------------------------------
    fam = defaultdict(list)       # family -> durations of every job attempt
    fam_run_max = defaultdict(list)  # family -> per run the slowest shard (completed successful jobs, first attempt)
    queue = defaultdict(list)
    billed = defaultdict(float)
    for r in runs:
        per_run = defaultdict(list)
        for j in r["jobs"]:
            if j["conclusion"] in ("skipped", None):
                continue
            d = secs(j["started_at"], j["completed_at"])
            q = secs(j["created_at"], j["started_at"])
            f = family(j["name"])
            if d is not None:
                billed[f] += -(-d // 60)  # GitHub bills each job rounded up to whole minutes
                if j["conclusion"] == "success":
                    fam[f].append(d)
                    if j["run_attempt"] == 1:
                        per_run[f].append(d)
            if q is not None:
                queue[f].append(q)
        if r["conclusion"] == "success":
            for f, v in per_run.items():
                fam_run_max[f].append(max(v))
    lines += ["", "## Wall time per job (successful jobs, minutes)", "",
              "| Job | Jobs | Median | p90 | Slowest shard per run, median | Queue wait median (s) | Queue p90 (s) | Billed min |", "|---|---|---|---|---|---|---|---|"]
    for f in sorted(fam, key=lambda k: -sum(fam[k])):
        m, p = stats(fam[f])
        mx = median(fam_run_max[f]) if fam_run_max[f] else None
        qm, qp = stats(queue[f])
        lines.append(f"| {f} | {len(fam[f])} | {mins(m)} | {mins(p)} | {mins(mx)} | {qm:.0f} | {qp:.0f} | {billed[f]:.0f} |" if qm is not None else
                     f"| {f} | {len(fam[f])} | {mins(m)} | {mins(p)} | {mins(mx)} | - | - | {billed[f]:.0f} |")
    lines += ["", f"Billed minutes in total: {sum(billed.values()):.0f}."]

    # Budgets ---------------------------------------------------------------------------------------------------------
    def slowest(prefix):
        for f, v in fam_run_max.items():
            if f.startswith(prefix) and v:
                return median(v) / 60
        return None

    checks = [
        ("Backend PR round", backend_median / 60 if backend_median else None, budgets["backendPrRoundMinutes"]),
        ("Slowest PostgreSQL shard", slowest("Backend tests on PostgreSQL"), budgets["postgresShardMaxMinutes"]),
        ("Slowest Oracle shard", slowest("Backend tests on Oracle"), budgets["oracleShardMaxMinutes"]),
        ("e2e job", slowest("make lint test e2e"), budgets["e2eJobMaxMinutes"]),
    ]
    lines += ["", "## Budgets (ci/budgets.json)", "", "| Measure | Median now (min) | Budget (min) | State |", "|---|---|---|---|"]
    for name, now, b in checks:
        if now is None:
            state = "no data"
        elif now > b * OVER:
            state = "OVER BUDGET (more than 10%)"
            regress.append(f"{name}: median {now:.1f} min against a budget of {b}")
        else:
            state = "within budget" if now <= b else "over, within the 10% margin"
        lines.append(f"| {name} | {'-' if now is None else f'{now:.1f}'} | {b} | {state} |")

    # Flaky tests -----------------------------------------------------------------------------------------------------
    flaky = defaultdict(set)  # test -> runs it flaked in
    flaky_jobs = defaultdict(int)
    for r in runs:
        by = defaultdict(list)
        for j in r["jobs"]:
            by[j["name"]].append(j)
        for name, js in by.items():
            js.sort(key=lambda j: j["run_attempt"])
            if len(js) < 2 or js[-1]["conclusion"] != "success":
                continue
            bad = [j for j in js[:-1] if j["conclusion"] == "failure"]
            if not bad:
                continue
            flaky_jobs[family(name)] += 1
            tests = set()
            for j in bad:
                tests |= failed_tests(r["id"], j)
            for t in tests or {f"(no test name found in the reports or log of {name})"}:
                flaky[t].add(r["id"])
    lines += ["", "## Flaky tests (a job failed, then passed on re-run)", ""]
    if not flaky:
        lines.append("None this week.")
    else:
        lines += ["| Test | Flaked in runs |", "|---|---|"]
        for t, rs in sorted(flaky.items(), key=lambda kv: -len(kv[1])):
            lines.append(f"| `{t}` | {len(rs)} |")
            if len(rs) >= 2 and not t.startswith("("):
                regress.append(f"test flaked {len(rs)} times: {t}")
        lines += ["", "Jobs that flaked: " + ", ".join(f"{k} x{v}" for k, v in sorted(flaky_jobs.items()))]

    # Slowest classes -------------------------------------------------------------------------------------------------
    now = class_seconds(runs)
    old = committed_timings()
    lines += ["", f"## Slowest {SLOW} test classes on Oracle (seconds, sum of the class's tests)", ""]
    if not now:
        lines.append("No timing reports in the successful main runs of the week (docs-only runs, or the reports expired).")
    else:
        lines += ["| Class | This week (median) | scripts/oracle-shard-timings.tsv | Change |", "|---|---|---|---|"]
        for k, v in sorted(now.items(), key=lambda kv: -kv[1])[:SLOW]:
            o = old.get(k)
            ch = "-" if o in (None, 0) else f"{(v - o) / o * 100:+.0f}%"
            lines.append(f"| {k} | {v:.0f} | {'-' if o is None else f'{o:.0f}'} | {ch} |")

    lines += ["", "Regressions: " + ("; ".join(regress) if regress else "none") + ".", "",
              "_Budgets only go down; raising one needs the owner's OK (CLAUDE.md, ci/budgets.json)._"]
    report = "\n".join(lines) + "\n"
    print(report)
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with open(summary, "a") as f:
            f.write(report)
    if DRY:
        return

    # One issue labelled ci-health ------------------------------------------------------------------------------------
    for label, color in (("ci-health", "0E8A16"), ("ci-regression", "B60205")):
        gh("label", "create", label, "--repo", REPO, "--color", color, "--force", check=False)
    title = "CI health report"
    existing = json.loads(gh("issue", "list", "--repo", REPO, "--label", "ci-health", "--state", "open", "--json", "number", "--limit", "1") or "[]")
    with tempfile.NamedTemporaryFile("w", suffix=".md", delete=False) as f:
        f.write(report)
        body = f.name
    if existing:
        n = str(existing[0]["number"])
        gh("issue", "edit", n, "--repo", REPO, "--body-file", body, "--title", title)
    else:
        url = gh("issue", "create", "--repo", REPO, "--title", title, "--body-file", body, "--label", "ci-health").strip()
        n = url.rsplit("/", 1)[-1]
    if regress:
        gh("issue", "edit", n, "--repo", REPO, "--add-label", "ci-regression")
        gh("issue", "comment", n, "--repo", REPO, "--body", "CI regression this week:\n\n" + "\n".join(f"- {x}" for x in regress))
    else:
        gh("issue", "edit", n, "--repo", REPO, "--remove-label", "ci-regression", check=False)


if __name__ == "__main__":
    main()
