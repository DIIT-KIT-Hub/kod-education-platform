#!/bin/bash
# The stack with the rules on: site, sign-in, an upload with its scan, an image, e-mail into the folder, the definitions, names.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/egress-lib.sh
chk; n anon.mjs | grep anonymous; n session.mjs login a s.tkachuk@odc.local; n session.mjs login b t.petrenko@odc.local; n upload.mjs a chat 1 fw; n upload.mjs a image 1 fw; n negotiate.mjs a
docker compose restart freshclam >/dev/null 2>&1; sleep 20; docker compose logs freshclam --since 25s 2>&1 | cut -d'|' -f2 | cut -c1-120 | tail -6; healthy freshclam
echo "mail files: $(docker compose exec -T worker sh -c 'ls /var/lib/odc/mail | wc -l; find /var/lib/odc/mail -mmin -60 | wc -l' | tr '\n' ' ')(all, the last hour)"; ready web auth worker; chk
