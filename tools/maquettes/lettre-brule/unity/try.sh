#!/usr/bin/env bash
# try.sh <name> <style> <from> <to> <every> <crop> <width> <columns> <sheet width> ["settings"] : films, one sheet in %TEMP%/lettre/<name>.jpg
U="$(dirname "$0")"; O=C:/Users/azert/AppData/Local/Temp/lettre; rm -rf "$O/$1"
"$U/run.sh" Film.Roll "[\"$O/$1/#.jpg\",\"$2\",$3,$4,$5,\"$6\",$7,\"${10}\"]" && python "$U/sheet.py" "$O/$1.jpg" $8 $9 $O/$1/*.jpg
