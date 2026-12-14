#!/usr/bin/env bash
# Install as a trusted, root-owned file, independently from the repository being tested.
set -euo pipefail
umask 077
export PATH=/usr/bin:/bin HOME=/nonexistent
export GIT_CONFIG_NOSYSTEM=1 GIT_CONFIG_GLOBAL=/dev/null GIT_TERMINAL_PROMPT=0
readonly state=/var/lib/droidlink-ci tmp=/run/droidlink-ci
readonly project=ramj1211e-cyber/DROIDLINK
exec 8>"$tmp/check.lock"
flock -n 8 || exit 0
sha=$(timeout 45s git -c credential.helper= ls-remote --exit-code "https://github.com/$project.git" refs/heads/main | cut -f1)
[[ "$sha" =~ ^[0-9a-f]{40}$ ]] || exit 1
if [[ -f "$state/last.json" ]] && [[ "$(jq -r '.sha' "$state/last.json")" == "$sha" ]]; then
    echo "No new commit at $sha"
    exit 0
fi
readonly image=$(cat /opt/droidlink-ci/image-id)
[[ "$image" =~ ^sha256:[0-9a-f]{64}$ ]] || exit 1
readonly source="$tmp/main.tar.gz"
trap 'rm -f -- "$source"' EXIT
curl -q --proto '=https' -fsS --max-filesize 33554432 --max-time 75 --retry 1 \
    "https://codeload.github.com/$project/tar.gz/$sha" -o "$source"
echo "Checking $sha"
status=passed
if timeout -k 15s 330s docker run --pull=never --rm -i --network=none --read-only \
    --name "droidlink-ci-$sha" --security-opt=no-new-privileges:true --cap-drop=ALL \
    --memory=1200m --memory-swap=1200m --cpus=1 --pids-limit=160 --user=10001:10001 \
    --tmpfs /tmp:rw,noexec,nosuid,nodev,size=256m,mode=1777 \
    --tmpfs /work:rw,exec,nosuid,nodev,size=384m,uid=10001,gid=10001,mode=0700 \
    --log-driver=none "$image" <"$source" 2>&1 | head -c 262144 >"$state/output.tmp"
then
    :
else
    status=failed
fi
mv -f -- "$state/output.tmp" "$state/last.log"
printf '{"sha":"%s","status":"%s","checked":"%s"}\n' "$sha" "$status" "$(date -u +%FT%TZ)" >"$state/status.tmp"
mv -f -- "$state/status.tmp" "$state/last.json"
echo "$sha $status"
[[ "$status" == passed ]]
