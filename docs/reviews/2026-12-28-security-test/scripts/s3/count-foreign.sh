#!/bin/bash
# Counts addresses outside the demo domain in the stream's state (never prints one).
grep -rhoE '[A-Za-z0-9._-]+@[A-Za-z0-9.-]+' /root/pen-state/s3 --include=*.json --include=*.log --include=*.txt 2>/dev/null | grep -vc '@odc.local$'
