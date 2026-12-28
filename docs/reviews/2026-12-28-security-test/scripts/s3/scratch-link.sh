#!/bin/bash
# The reusable input builders of the earlier smoke probes, read-only.
cp /mnt/c/Users/USER/AppData/Local/Temp/claude/s/952842406238/scratchpad/docker/smoke/pen-input.mjs /root/pen-state/s3/pen-input.mjs 2>/dev/null && echo copied || echo "no pen-input.mjs (will inline)"
head -40 /root/pen-state/s3/pen-input.mjs 2>/dev/null | grep -nE "export|hugePng|zipBomb" | head
