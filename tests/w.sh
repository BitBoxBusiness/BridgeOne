#!/bin/bash
# sauberes Wine; Zusatzvariablen via WENV="A=b C=d"
exec env -i PATH=/usr/bin:/bin HOME=/root LANG=C.UTF-8 WINEPREFIX=/tmp/claude-0/s/980978270707/scratchpad/wp DISPLAY=:7 WINEDEBUG=-all NO_PROXY=127.0.0.1,localhost $WENV wine "$@"
