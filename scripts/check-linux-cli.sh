#!/usr/bin/env bash
# Smoke-test a standalone Linux CLI without ADB or an Android device.
set -euo pipefail

if [[ $# != 1 || ! -f "$1" || ! -x "$1" ]]; then
    echo 'Usage: bash scripts/check-linux-cli.sh /absolute/path/to/droidlink' >&2
    exit 2
fi
cli=$(realpath -- "$1")
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
scratch=$(mktemp -d)
trap 'rm -f -- "$scratch/invalid.json"; rmdir -- "$scratch"' EXIT

# Keep the ambient account, ADB settings and dotnet host out of the smoke run.
run() {
    env -i HOME="$scratch" TMPDIR="$scratch" PATH=/nonexistent "$cli" "$@"
}
run --help | grep -q '^DROIDLINK'
for workflow in "$root"/community/*.json; do
    run validate "$workflow" >/dev/null
done
printf '%s\n' '{"version":2,"name":"Unsupported workflow","app":"org.droidlink.demo","steps":[{"op":"open"}]}' >"$scratch/invalid.json"
if run validate "$scratch/invalid.json" >/dev/null 2>&1; then
    echo 'FAIL Unsupported workflow version was accepted.' >&2
    exit 1
fi
echo 'PASS Standalone Linux CLI starts, validates examples and rejects an unsupported workflow.'
