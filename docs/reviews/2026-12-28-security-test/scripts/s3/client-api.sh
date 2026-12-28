#!/bin/bash
pgrep -af lists.mjs || echo "fuzzer not running"
echo ==CLIENT-API
grep -nE "refresh|class Browser|once\(|async send|^\s*in\(|\.root|token|csrf|CSRF|X-CSRF|401" /root/odc/tools/DemoData/lib/client.mjs | cut -c1-130 | head -60
