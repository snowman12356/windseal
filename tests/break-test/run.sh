#!/bin/bash
# run.sh <bin> <outdir> tests...   (quoted names with spaces allowed)
cd "$(dirname "$0")"; mkdir -p "$2"; export WWMTOOL_TEST_CLOSED=1; [ -n "$MEM" ] && export WWMTOOL_TEST_MEMORY="$MEM"
b=$1; o=$(cygpath -w "$PWD/$2"); shift 2; "./$b/drive.exe" --desk "$o" "$@"
