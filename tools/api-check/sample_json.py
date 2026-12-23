#!/usr/bin/env python3
"""Samples the GET endpoints of an OJS server and reports how it writes numbers, dates and Booleans in JSON.

Only GET requests are sent. The report has field names, counts and formats, never the values themselves, so it holds
no personal data. Needs OJS_BASE_URL, OJS_JOURNAL and OJS_TOKEN; set OJS_USE_INDEX_PHP=1 if URLs contain index.php.

Usage: python3 sample_json.py swagger-source.json [--id submissionId=1,2 --id publicationId=1,2]
                             [--start 2026-01-01 --end 2026-01-31]
"""
import argparse
import collections
import json
import os
import re
import sys
import urllib.error
import urllib.request
from datetime import date, timedelta

parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
parser.add_argument("spec")
parser.add_argument("--id", action="append", default=[], metavar="NAME=VALUES",
                    help="values for a path placeholder (default 1); the first values are used together, then the second, ...")
parser.add_argument("--start", default=str(date.today() - timedelta(days=31)), help="first day for statistics")
parser.add_argument("--end", default=str(date.today() - timedelta(days=1)), help="last day for statistics")
args = parser.parse_args()

try:
    base, journal, token = (os.environ[n] for n in ("OJS_BASE_URL", "OJS_JOURNAL", "OJS_TOKEN"))
except KeyError as missing:
    sys.exit(f"Set {missing.args[0]}.")
root = base.rstrip("/") + ("/index.php" if os.environ.get("OJS_USE_INDEX_PHP") == "1" else "")

ids = {"type": ["reviewerAccess"], "stageId": ["5"], "vocab": ["submissionKeyword"]}
for item in args.id:
    name, _, values = item.partition("=")
    ids[name] = values.split(",")

statuses = collections.Counter()
numbers = collections.Counter()       # id, stageId and status sent as numbers
quoted = collections.defaultdict(set) # field name -> endpoints that send digits in quotes
dates = collections.defaultdict(set)  # format -> endpoint and field
empty_dates, boolean_text = set(), set()


def walk(value, field, endpoint):
    if isinstance(value, dict):
        for key, child in value.items():
            walk(child, key, endpoint)
    elif isinstance(value, list):
        for child in value:
            walk(child, field, endpoint)
    elif isinstance(value, str):
        if re.fullmatch(r"-?\d+(\.\d+)?", value):
            quoted[field].add(endpoint)
        elif re.match(r"\d{4}-\d\d-\d\d", value):
            dates[re.sub(r"\d", "9", value)[:40]].add(f"{endpoint} {field}")
        elif value == "" and "date" in field.lower():
            empty_dates.add(f"{endpoint} {field}")
        elif value.lower() in ("true", "false"):
            boolean_text.add(f"{endpoint} {field}")
    elif isinstance(value, (int, float)) and not isinstance(value, bool) and field in ("id", "stageId", "status"):
        numbers[field] += 1


with open(args.spec, encoding="utf-8") as file:
    paths = [p for p, verbs in json.load(file)["paths"].items() if "get" in verbs]
parsed = 0
for path in paths:
    names = re.findall(r"\{(\w+)\}", path)
    context = "_" if path.startswith(("/site", "/contexts")) else journal
    query = f"?dateStart={args.start}&dateEnd={args.end}&timelineInterval=day" if path.startswith("/stats") else ""
    options = [ids.get(n, ["1"]) for n in names]
    for i in range(max(map(len, options), default=1)):
        values = [o[min(i, len(o) - 1)] for o in options]
        url = path
        for name, value in zip(names, values):
            url = url.replace("{" + name + "}", value)
        request = urllib.request.Request(f"{root}/{context}/api/v1{url}{query}",
                                         headers={"Authorization": f"Bearer {token}", "Accept": "application/json"})
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                statuses[response.status] += 1
                body = json.loads(response.read())
        except urllib.error.HTTPError as error:
            statuses[error.code] += 1
        except ValueError:
            pass  # a file, such as a review export
        else:
            parsed += 1
            walk(body, "", path)


def report(title, items):
    print(f"\n{title}")
    for line in items or ["none"]:
        print(f"  {line}")


print(f"GET paths in the document: {len(paths)}")
print(f"Requests sent: {sum(statuses.values())}, by status: {dict(sorted(statuses.items()))}")
print(f"JSON responses read: {parsed}")
report("Sent as numbers", [f"{k}: {n} values" for k, n in sorted(numbers.items())])
report("Digits in quotes", [f"{k}: {', '.join(sorted(v))}" for k, v in sorted(quoted.items())])
report("Date formats (9 is any digit)", [f"{k}: {len(v)} fields, e.g. {min(v)}" for k, v in sorted(dates.items())])
report("Empty strings in date fields", sorted(empty_dates))
report("true or false in quotes", sorted(boolean_text))
