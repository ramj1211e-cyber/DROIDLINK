# Optional Linux checks without hosted runners

The project maintainer uses this independent check for public main commits. It is never required to run DROIDLINK. The timer checks the latest public head every 15 minutes. A previously checked SHA is skipped, including failures. Intermediate commits between polls can be skipped.

A fixed, reviewed host script requests the head and downloads a bounded tar archive by SHA. Source extraction and tests happen only in a disposable, unprivileged container with no network, no host mounts, a read-only root, two temporary filesystems, CPU, PID, memory and time limits. It builds Core, CLI and Tests, checks stdio and validates the example workflows. Windows UI, APKs and live devices are tested separately.

## Operator setup

Use an existing Linux host with systemd, Docker, Git, curl, jq, bash, flock and coreutils. Docker administration is privileged. Review all five files, image digests, repository identifier, resource limits and local policy first. Run from this directory as the administrator on a dedicated or appropriately isolated host. Keep the host files independent of future checkout changes.

```sh
install -d -m 0700 /opt/droidlink-ci
install -m 0600 check.sh inside.sh Dockerfile /opt/droidlink-ci/
install -m 0644 droidlink-ci.service droidlink-ci.timer /etc/systemd/system/
docker build --iidfile /opt/droidlink-ci/image-id /opt/droidlink-ci
systemctl daemon-reload
systemctl start droidlink-ci.service
systemctl enable --now droidlink-ci.timer
```

Check `systemctl list-timers droidlink-ci.timer`, `journalctl -u droidlink-ci.service` and the private files `/var/lib/droidlink-ci/last.json` and `last.log`. Treat console output from tests as untrusted. To retry the same SHA, move the status file aside when idle and start the service. Disable with `systemctl disable --now droidlink-ci.timer`. Review and rebuild the pinned image manually for updates. No GitHub key, callback endpoint, public port or website is needed.
