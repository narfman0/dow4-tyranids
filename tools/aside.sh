#!/usr/bin/env bash
# Run a command with the plugin that is installed for play set aside, and put it back afterwards.
# tools/testrun.sh and showcase.sh replace the plugin folder on the game host and remove it when done; wrap
# them in this when a copy installed with tools/install.sh must survive the test:
#   tools/aside.sh tools/showcase.sh <run name> ...
set -uo pipefail
H=${DOW4_HOST:-9900x}; B=.local/share/Steam/steamapps/common/DawnOfWar4/DawnOfWar4/BepInEx
restore() { ssh "$H" "cd ~/$B && if [ -d DoW4Tyranids.aside ]; then rm -rf plugins/DoW4Tyranids && mv DoW4Tyranids.aside plugins/DoW4Tyranids; fi; if [ -f tyranids.cfg.aside ]; then mv tyranids.cfg.aside config/narfman0.dow4.tyranids.cfg; fi"; }
if ssh "$H" "ps -eo args | grep -qE '[D]awnOfWar4\\.exe'"; then echo "the game is running; close it first" >&2; exit 2; fi
if ! ssh "$H" "test -d ~/$B/plugins/DoW4Tyranids"; then exec "$@"; fi   # nothing installed: nothing to keep
ssh "$H" "cd ~/$B && [ ! -e DoW4Tyranids.aside ] && mv plugins/DoW4Tyranids DoW4Tyranids.aside && { cp config/narfman0.dow4.tyranids.cfg tyranids.cfg.aside 2>/dev/null || true; }" \
  || { echo "could not set the installed plugin aside (is BepInEx/DoW4Tyranids.aside left from an earlier run?)" >&2; exit 3; }
trap restore EXIT
cd "$(dirname "$0")/.." && "$@"
