"""FU-7: summarize probe logs. Usage: python summarize.py <log>... Prints per-log means for the held frames, for free
frames 3-8 (the expensive early drag frames) and free frames 9+, from PROBEFRAME lines and PROBE medians/means."""
import re
import statistics
import sys

KEYS = ["frame.update", "frame.move", "frame.run_jobs", "flush.total", "flush.session", "flush.estimates", "flush.crossing",
        "notify.gesture.total", "surface.complete_notify", "avalonia.avalonia.ui.arrange.time",
        "avalonia.avalonia.ui.measure.time", "avalonia.avalonia.ui.render.time", "frame.render", "count.pane_refresh"]

for path in sys.argv[1:]:
    text = open(path, encoding="utf-8", errors="replace").read()
    skip = re.search(r"^PROBE skip=(.*)$", text, re.M)
    print(f"== {path.split('/')[-1]} skip={skip.group(1) if skip else '?'}")
    m = re.search(r"^MEASURE.*?held n=(\d+) median ([\d.]+).*?update median ([\d.]+)", text, re.M)
    f = re.search(r"^MEASURE.*?free n=(\d+) median ([\d.]+)", text, re.M)
    if m:
        print(f"   MEASURE held n={m.group(1)} median {m.group(2)} (update {m.group(3)}); free n={f.group(1)} median {f.group(2)}")
    frames = [(int(a), b, float(c)) for a, b, c in re.findall(r"^PROBEFRAME (\d+) (\w+) update ([\d.]+)", text, re.M)]
    early = [u for i, k, u in frames if k == "free" and 3 <= i <= 8]
    late = [u for i, k, u in frames if k == "free" and i >= 9]
    held = [u for i, k, u in frames if k == "held"]
    for name, xs in (("free 3-8", early), ("free 9+", late), ("held", held)):
        if xs:
            print(f"   {name:9} n={len(xs):2} update median {statistics.median(xs):7.1f} mean {statistics.mean(xs):7.1f}")
    for key in KEYS:
        r = re.search(rf"^PROBE held n=\d+ {re.escape(key)} median ([\d.]+) mean ([\d.]+)", text, re.M)
        if r:
            print(f"   held {key:40} median {float(r.group(1)):7.2f} mean {float(r.group(2)):7.2f}")
    print("   " + " | ".join(re.findall(r"^(PASS|FAIL) \S+", text, re.M)))
