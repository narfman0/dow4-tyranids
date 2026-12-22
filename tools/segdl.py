#!/usr/bin/env python3
"""Segmented, resumable HTTP range downloader (archive.org throttles per connection).

usage: segdl.py URL OUT SIZE [SEGMENTS]
Parts go to OUT.partNN; when all are complete they are concatenated into OUT.
"""
import os
import subprocess
import sys
import threading
import time

url, out, size = sys.argv[1], sys.argv[2], int(sys.argv[3])
n = int(sys.argv[4]) if len(sys.argv) > 4 else 16
seg = (size + n - 1) // n


def worker(i):
    start = i * seg
    end = min(size, start + seg) - 1
    part = f"{out}.part{i:02d}"
    want = end - start + 1
    for attempt in range(50):
        have = os.path.getsize(part) if os.path.exists(part) else 0
        if have >= want:
            return
        subprocess.run(["curl", "-sL", "--max-time", "3600", "-r", f"{start + have}-{end}",
                        "-o", "-", url], stdout=open(part, "ab"))
        time.sleep(2)
    print(f"part {i} failed", flush=True)


threads = [threading.Thread(target=worker, args=(i,)) for i in range(n)]
for t in threads:
    t.start()
while any(t.is_alive() for t in threads):
    got = sum(os.path.getsize(f"{out}.part{i:02d}") for i in range(n) if os.path.exists(f"{out}.part{i:02d}"))
    print(f"{time.strftime('%H:%M:%S')} {got/1e9:.2f}/{size/1e9:.2f} GB", flush=True)
    time.sleep(30)
sizes = [os.path.getsize(f"{out}.part{i:02d}") for i in range(n)]
if sum(sizes) != size:
    sys.exit(f"incomplete: {sum(sizes)} != {size}")
with open(out, "wb") as fo:
    for i in range(n):
        with open(f"{out}.part{i:02d}", "rb") as fi:
            while chunk := fi.read(1 << 24):
                fo.write(chunk)
        os.remove(f"{out}.part{i:02d}")
print("done", flush=True)
