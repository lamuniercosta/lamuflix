#!/usr/bin/env bash
# CI helper that splits LamuFlix.IntegrationTests across parallel jobs by test class using
# longest-processing-time assignment on test count so every shard carries balanced work.
#
#   ci-integration-shard.sh <project> <shard> <shard-count>
set -euo pipefail

if [ "$#" -ne 3 ]; then
  echo "Usage: ci-integration-shard.sh <project> <shard> <shard-count>" >&2
  exit 2
fi

project="$1"
shard="$2"
count="$3"

list_file="$(mktemp)"
trap 'rm -f "$list_file"' EXIT

dotnet test "$project" --configuration Release --no-build --list-tests --filter "Category!=OllamaIntegration" > "$list_file"

filter="$(python3 - "$list_file" "$shard" "$count" <<'PY'
import sys
from collections import Counter

list_path, shard, count = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
if shard < 1 or shard > count:
    sys.exit(f"Invalid shard {shard}/{count}")

classes = Counter()
with open(list_path, encoding="utf-8", errors="replace") as handle:
    for raw in handle:
        if not raw.startswith("    "):
            continue
        name = raw.strip()
        if not name.startswith("LamuFlix."):
            continue
        paren = name.find("(")
        base = name[:paren] if paren != -1 else name
        dot = base.rfind(".")
        if dot <= 0:
            continue
        classes[base[:dot]] += 1

if not classes:
    sys.exit("No integration test classes discovered.")

buckets = [[] for _ in range(count)]
loads = [0] * count
for cls, weight in sorted(classes.items(), key=lambda item: (-item[1], item[0])):
    idx = min(range(count), key=lambda i: (loads[i], i))
    buckets[idx].append(cls)
    loads[idx] += weight

selected = sorted(buckets[shard - 1])
if not selected:
    sys.exit(f"Shard {shard}/{count} has no classes.")

print(
    f"Shard {shard}/{count}: {len(selected)} classes, {loads[shard - 1]} tests "
    f"(total {sum(loads)} across {len(classes)} classes)",
    file=sys.stderr,
)
terms = "|".join(f"FullyQualifiedName~{cls}." for cls in selected)
print(f"(Category!=OllamaIntegration)&({terms})")
PY
)"

exec dotnet test "$project" --configuration Release --no-build --verbosity normal --filter "$filter"
