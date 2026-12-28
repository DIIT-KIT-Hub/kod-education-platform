#!/bin/bash
grep -nE "^export|function hugePng|function zipBomb|=> *\{|hugePng|zipBomb" /root/pen-state/s3/pen-input.mjs | head -30
