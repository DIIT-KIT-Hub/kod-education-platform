# S11 scripts

Read-only. They print no secret: names, modes, owners, counts and versions only. The shell scripts run as root in the WSL
machine of the stack, except `history-secrets.sh`, which runs in the repository's folder.

| Script | What it does |
|---|---|
| `inspect.sh` | digests, versions, mounts, modes of the state folder, names of environment variables, firewall rules |
| `host-reach.sh` | S11-01: does the host answer a container at the gateway of each network? One connection to a closed port, no listener |
| `backups-writable.sh` | S11-02: `test -w` on the backup folder in `auth`, `web`, `worker` |
| `layer-dates.sh` | S11-03: when the system packages of the built images were installed |
| `live-extra.sh` | S11-04: counts of demo accounts; ends of certificates, versions of parser packages (takes more than two minutes) |
| `demo-admin.sh` | S11-04: three flags of the demo system administrator |
| `history-secrets.sh` | secret shapes in the whole git history: paths and kinds only |
| `iit-pins.mjs` | the files of the signing library against the SHA-256 of their manifest |
