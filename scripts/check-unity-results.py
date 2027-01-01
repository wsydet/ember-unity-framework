"""Validate Unity MCP EditMode results and paired discovery measurements offline."""
import argparse
import csv
import json
import math
from pathlib import Path
from statistics import median

TESTS = json.loads(Path(__file__).with_name("ef1-tests.json").read_text("utf-8-sig"))


def check_jobs(paths):
    passed = set()
    for path in paths:
        payload = json.loads(path.read_text("utf-8-sig"))
        job = payload.get("data", payload)
        if job["mode"] != "EditMode" or job["status"] != "succeeded":
            raise ValueError(f"{path}: expected successful EditMode job")
        for test in job["result"]["results"]:
            if test["state"] != "Passed":
                raise ValueError(f"{path}: {test['fullName']} {test['state']}")
            passed.add(test["fullName"])
    missing = sorted(set(TESTS) - passed)
    if missing:
        raise ValueError(f"Missing EF1 results: {missing}")
    print(f"PASS EF1: {len(TESTS)} tests")


def measure(path):
    samples = {}
    orders = set()
    builds = set()
    with path.open(encoding="utf-8-sig") as stream:
        for row in csv.reader(stream, delimiter="\t"):
            if not row or row[0] != "DISCOVERY":
                continue
            _, build, explicit, run, scans, ms, alloc, control, order = row
            builds.add(build)
            if not build.strip() or len(builds) != 1:
                raise ValueError(f"{path}: missing or mixed Core MVID")
            if explicit not in ("True", "False"):
                raise ValueError(f"{path}: unknown factory mode {explicit}")
            if run == "0":
                continue
            group = samples.setdefault((build, explicit), {})
            values = int(scans), float(ms), int(alloc)
            if run in group or int(control) < 1 or not order or not all(
                    math.isfinite(x) and x >= 0 for x in values) or min(values[:2]) <= 0:
                raise ValueError(f"{path}: invalid sample {row}")
            orders.add(order)
            group[run] = values
    result = {}
    for explicit in ("True", "False"):
        groups = [(key, runs) for key, runs in samples.items() if key[1] == explicit]
        if len(groups) != 1 or set(groups[0][1]) != {"1", "2", "3"}:
            raise ValueError(f"{path}: expected 3 samples for explicit={explicit} in one build")
        result[explicit] = tuple(map(median, zip(*groups[0][1].values())))
    if len(orders) != 1:
        raise ValueError(f"{path}: inconsistent Manager order")
    return result, orders.pop()


def compare(before, after):
    for mode, old in before.items():
        current = after[mode]
        for metric, value, limit in zip(("scans", "ms", "GC.Alloc"), current, old):
            print(f"explicit={mode} {metric}: {limit} -> {value}")
            if value > limit * (1.20 if metric == "ms" else 1):
                raise ValueError(f"Regression explicit={mode} {metric}: {limit} -> {value}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--jobs", type=Path, nargs="+", required=True)
    parser.add_argument("--before", type=Path, required=True)
    parser.add_argument("--after", type=Path, required=True)
    args = parser.parse_args()
    check_jobs(args.jobs)
    before, original_order = measure(args.before)
    after, new_order = measure(args.after)
    if original_order != new_order:
        raise ValueError(f"Manager order changed: {original_order} -> {new_order}")
    compare(before, after)
