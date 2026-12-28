#!/bin/bash
# Copies the extracted specification into the stream's state folder.
cp /mnt/c/Users/USER/AppData/Local/Temp/claude/s/952842406238/scratchpad/s3/spec.json /root/pen-state/s3/spec.json && ls -la /root/pen-state/s3 | awk '{print $5,$9}'
