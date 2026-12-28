#!/bin/bash
# The crash around the moment of storing and committing: chat, then documents.
ATS=" " DELAYS="0.6 0.9 1.2 1.5 1.8" KINDS="chat doc" bash "$(dirname "$0")/cut.sh"
