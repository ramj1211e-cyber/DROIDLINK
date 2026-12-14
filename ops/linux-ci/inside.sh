#!/usr/bin/env bash
# This script is baked into the runner image. All repository content stays inside /work.
set -euo pipefail
umask 077
test "$(id -u)" = 10001
test ! -S /var/run/docker.sock
test ! -e /sys/class/net/eth0
grep -Eq '^[^ ]+ / [^ ]+ ro(,| )' /proc/mounts || { echo "Root filesystem must be read only"; exit 1; }
cd /work
mkdir -p /tmp/home /tmp/empty-feed
tar --extract --gzip --file=- --strip-components=1 --no-same-owner --no-same-permissions
test -f src/Cli/Cli.csproj
test -f src/Tests/Tests.csproj
dotnet --version
node --version
for project in Cli Tests; do
    dotnet build "src/$project" -c Release --source /tmp/empty-feed -p:NuGetAudit=false -m:1 --disable-build-servers
done
dotnet src/Tests/bin/Release/net10.0/DroidLink.Tests.dll
node scripts/stdio-check.mjs /work/src/Cli/bin/Release/net10.0/droidlink
dotnet publish src/Cli -c Release --no-restore --no-self-contained -p:UseAppHost=false -o /tmp/cli
for plan in community/*.json; do
    dotnet /tmp/cli/droidlink.dll validate "$plan" >/dev/null
done
echo 'PASS portable CLI and all example files'
