#!/usr/bin/env python3
"""Build Tyranid models, paint masks, cards and voices from your own Retribution install.

    python better_models.py --check
    python better_models.py --build-only
    python better_models.py --force     archive old art before replacing it
    python better_models.py --remove    archive all art and disable the pack

Set DOW4_FACTIONS if the matching converter checkout is not beside this one.
"""
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
places = [os.path.expanduser(os.environ.get("DOW4_FACTIONS", "")), os.path.join(HERE, "..", "dow4-factions")]
for place in filter(None, places):
    tool = os.path.join(place, "tools", "better_models.py")
    if os.path.isfile(tool) and os.path.isfile(os.path.join(place, "tools", "retribution.py")):
        try:
            sys.exit(subprocess.run([sys.executable, tool, HERE] + sys.argv[1:]).returncode)
        except KeyboardInterrupt:
            sys.exit(1)
sys.exit("A Retribution-ready dow4-factions was not found next to this folder. Get it with\n"
         "    git clone https://github.com/narfman0/dow4-factions\n"
         "in the folder that holds this one, or set DOW4_FACTIONS to where it is.")