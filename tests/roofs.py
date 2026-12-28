"""No snow under glass roofs and on built extensions. Needs Debug builds of WhiteChristmas, MapExpansions and Based and a
loaded save: python -I tests/roofs.py <slot>
Builds the Bungalow sunroom and carport and the Barn greenhouse at once, prints PASS or FAIL per room and saves
a picture from inside and from above each one as tests/shots/roof_<name>_<in|top>.png."""
import pathlib
import re
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else "mptest6"

# name, x0, z0, x1, z1, floor, expectation: "dry" = closed room, "open" = snow stays, "report" = open sides
ROOMS = [
    ("sunroom", -182.7, 109.7, -176.4, 121.0, -3.7, "dry"),
    ("greenhouse", 183.0, -26.2, 197.4, -20.8, 0.3, "dry"),
    ("carport", -168.1, 104.9, -162.6, 110.4, -4.0, "report"),
    # The upper walkway of the storage unit, inside the hall. Its floor is raised, so only the pictures tell.
    ("storage-walkway", -1.9, 104.2, 0.1, 113.3, 3.25, "report"),
    ("open-yard", -200.0, 108.0, -195.0, 118.0, -4.0, "open"),
]


def s1(*args):
    p = subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *map(str, args)], capture_output=True, text=True,
                       encoding="utf8", errors="replace")
    return p.stdout + p.stderr


def run(command, wait=2.0):
    out = s1("run", command)
    time.sleep(wait)
    return out


def shot(name, eye, target):
    out = s1("cam", "shot", "--eye", *eye, "--target", *target, "--hud", "hide", "--sight", "off", "--settle", 20)
    found = re.findall(r"[A-Z]:[^\"\n]+?\.png", out.replace("\\\\", "\\"))
    if not found:
        print("no picture", name, out[-300:])
        return
    (ROOT / "shots" / f"{name}.png").write_bytes(pathlib.Path(found[-1]).read_bytes())


(ROOT / "shots").mkdir(exist_ok=True)
for command in ("setowned bungalow", "setowned barn", "setowned storageunit", "changecash 60000"):
    run(command)
for site, build in (("bungalow", "ray.bungalow-sunroom"), ("bungalow", "ray.bungalow-carport"),
                    ("barn", "ray.barn-greenhouse"),
                    ("storageunit", "ray.storageunit-loft"), ("storageunit", "ray.storageunit-east")):
    print(run(f"baseddiag site={site} phase complete {build}", 4)[-200:])
run("settime 1200", 30)

failed = 0
for name, x0, z0, x1, z1, floor, want in ROOMS:
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    s1("tp", cx, floor + 0.5, cz)
    time.sleep(12)
    text = run(f"wc indoors {x0} {z0} {x1} {z1}")
    found = re.search(r"covered ([\d.]+) m2, snow reaches ([\d.]+) m2.*", text)
    if not found:
        print("FAIL", name, "no answer:", text[-300:])
        failed += 1
        continue
    area, covered, snowed = (x1 - x0) * (z1 - z0), float(found[1]), float(found[2])
    if want == "dry":
        # Snow that the map finds below a raised floor lies under it and is not seen.
        level = float(re.search(r"snow at \([-\d.]+, (-?[\d.]+)", found[0])[1])
        ok = covered >= 0.8 * area and (snowed <= 0.1 * area or level < floor - 0.15)
    elif want == "open":
        ok = covered <= 0.2 * area
    else:
        ok = None
    failed += ok is False
    verdict = {True: "PASS", False: "FAIL", None: "INFO"}[ok]
    print(verdict, f"{name}: {area:.0f} m2, {found[0]}", flush=True)
    if name == "storage-walkway":
        # Heights of the ground, of what is highest and of the covered ground across the walkway.
        print(run(f"wc probe {x0 - 1} {cz} {x1 - x0 + 2}")[-3000:])
        print(run(f"wc near {cx} 6.8 {cz} 2")[-3000:])
    shot(f"roof_{name}_in",(x0 + 0.4, floor + 1.7, z0 + 0.4), (cx, floor, cz))
    shot(f"roof_{name}_top", (x0 - 6, floor + 9, z0 - 6), (cx, floor, cz))
s1("cam", "release")
print("failed:", failed)
