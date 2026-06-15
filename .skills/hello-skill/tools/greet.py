import json
import sys

arguments = json.load(sys.stdin)
name = arguments.get("name", "").strip()

if not name:
    print("Error: name is required.", file=sys.stderr)
    sys.exit(1)

print(f"Hello, {name}! Welcome to Agent Harness.")
