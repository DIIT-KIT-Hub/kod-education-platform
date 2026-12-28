#!/bin/bash
ls -la /root/pen-state/s3/out/ 2>/dev/null
echo "---TAIL lists.log---"
tail -45 /root/pen-state/s3/out/lists.log 2>/dev/null
echo "---running?---"; pgrep -af "lists.mjs" | head
