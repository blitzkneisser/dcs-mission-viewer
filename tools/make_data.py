"""Makes the tables in data\\ that are built into the exe (only needed when DCS or pydcs has new units, weapons or airfields).

  <python with pydcs> tools\\make_data.py [--dcs <DCS World folder>] [--mapstudio <folder of dcs_map_studio.py>]

  data\\types.tsv       type id, name, class, air defence range m, detection range m    (pydcs)
  data\\weapons.tsv     CLSID, name                                                     (pydcs)
  data\\predicates.tsv  condition / action id, name in the Mission Editor               (DCS Mission Editor)
  data\\airfields.tsv   T theatre meridian false_easting false_northing
                       A theatre id name x z radio tacan runways                       (pydcs, DCS terrain folders)
Without --dcs the airfields of maps that are not in pydcs and the exact runways are missing.
"""
import argparse, inspect, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, "..", "data")
ap = argparse.ArgumentParser(); ap.add_argument("--dcs", default=""); ap.add_argument("--mapstudio", default="")
arg = ap.parse_args()

import dcs, dcs.vehicles, dcs.planes, dcs.helicopters, dcs.ships, dcs.statics, dcs.weapons_data, dcs.terrain
from dcs.unittype import UnitType, StaticType
try:
    from dcs_mcp_local import compat          # adds Iraq and MarianaIslandsWWII to pydcs, if installed
except ImportError:
    compat = None

clean = lambda s: re.sub(r"\s+", " ", str(s)).strip()


def write(name, rows):
    with open(os.path.join(OUT, name), "w", encoding="utf-8", newline="\n") as f:
        for r in rows: f.write("\t".join(clean(v) for v in r) + "\n")
    print(name, len(rows))


# ---- unit types
types = {}
def add(cls, group):
    if getattr(cls, "id", None) and cls.id not in types:
        air = getattr(cls, "air_weapon_dist", 0) or 0
        types[cls.id] = (cls.id, getattr(cls, "name", cls.id), group, int(air), int(getattr(cls, "detection_range", 0) or 0))

for mod, group in ((dcs.planes, "Plane"), (dcs.helicopters, "Helicopter"), (dcs.ships, "Ship")):
    for _, c in inspect.getmembers(mod, inspect.isclass):
        if c.__module__ == mod.__name__ and issubclass(c, UnitType): add(c, group)
for mod in (dcs.vehicles, dcs.statics):
    for g, holder in inspect.getmembers(mod, inspect.isclass):
        if holder.__module__ != mod.__name__ or issubclass(holder, UnitType): continue
        for _, c in inspect.getmembers(holder, inspect.isclass):
            if issubclass(c, UnitType) and getattr(c, "id", None): add(c, "Static" if mod is dcs.statics else g)
write("types.tsv", sorted(types.values(), key=lambda r: r[0].lower()))

# ---- weapons
w = {}
for k, v in vars(dcs.weapons_data.Weapons).items():
    if isinstance(v, dict) and "clsid" in v: w.setdefault(v["clsid"], v["name"])
write("weapons.tsv", sorted(w.items()))

# ---- names of conditions and actions, and the fields the Mission Editor shows for each (a mission file keeps leftovers of others)
if arg.dcs:
    pred, fields = {}, {}
    for f in ("me_trigrules.lua", "me_predicates.lua"):
        text = open(os.path.join(arg.dcs, "MissionEditor", "modules", f), encoding="utf-8", errors="replace").read()
        text = re.sub(r"--\[\[.*?\]\]", "", text, flags=re.S); text = re.sub(r"--[^\n]*", "", text)
        for k, v in re.findall(r'^\s*(?:\[")?((?:[ac]_|trigger|or\b)\w*)(?:"\])?\s*=\s*_\([\'"](.+?)[\'"]\)', text, re.M):
            pred.setdefault(k, v)
        const = dict(re.findall(r'\b([A-Z][A-Z0-9_]+)\s*=\s*\{\s*id\s*=\s*"(\w+)"', text))
        const.update(re.findall(r'\b([A-Z][A-Z0-9_]+)\s*=\s*flag_with_id\("(\w+)"\)', text))
        for m in re.finditer(r'\bname\s*=\s*"([ac]_\w+)"\s*[;,]\s*fields\s*=\s*([^\s{]*)\s*(\{)?', text):
            if m[2] or not m[3]: fields.setdefault(m[1], "*"); continue
            i = m.end(3); depth, j = 1, i
            while depth and j < len(text): depth += {"{": 1, "}": -1}.get(text[j], 0); j += 1
            block = text[i:j - 1]; ids = []; known = True; d = 0
            for t in re.finditer(r'[{}]|\bid\s*=\s*"(\w+)"|flag_with_id\("(\w+)"\)|\b([A-Z][A-Z0-9_]+)\b|\b(\w+)\s*\(', block):
                if t[0] == "{": d += 1
                elif t[0] == "}": d -= 1
                elif t[1]: ids += [t[1]] if d == 1 else []
                elif t[2]: ids.append(t[2])
                elif d == 0 and t[3] in const: ids.append(const[t[3]])
                elif d == 0: known = False
            fields.setdefault(m[1], ",".join(ids) if known else "*")
    write("predicates.tsv", [(k, v, fields.get(k, "*")) for k, v in sorted(pred.items())])

# ---- airfields
studio = None
if arg.mapstudio:
    import types as _t
    try: import matplotlib
    except ImportError: sys.modules["matplotlib"] = _t.SimpleNamespace(use=lambda *a: None)     # only its file readers are used here
    sys.path.insert(0, arg.mapstudio); import dcs_map_studio as studio
folders = {}
if arg.dcs:
    root = os.path.join(arg.dcs, "Mods", "terrains")
    for d in os.listdir(root):
        e = os.path.join(root, d, "entry.lua")
        if os.path.exists(e):
            m = re.search(r"\['id'\]\s*=\s*\"(\w+)\"", open(e, encoding="utf-8", errors="replace").read())
            if m: folders[m[1]] = os.path.join(root, d)

terrains = {}
for n in dir(dcs.terrain):
    c = getattr(dcs.terrain, n)
    if inspect.isclass(c) and issubclass(c, dcs.terrain.Terrain) and c is not dcs.terrain.Terrain:
        t = c(); terrains[t.name] = t
if compat:
    for n in ("Iraq", "MarianaIslandsWWII"):
        if hasattr(compat, n) and n not in terrains: terrains[n] = getattr(compat, n)()

mhz = lambda hz: ("%.3f" % (hz / 1e6)).rstrip("0").rstrip(".")
rows = []
for name, t in sorted(terrains.items()):
    p = t.projection_parameters
    rows.append(("T", name, p.central_meridian, repr(p.false_easting), repr(p.false_northing)))
    fields = {}
    for a in t.airports.values():
        r = a.atc_radio
        f = [mhz(v) for v in (r.uhf_hz, r.vhf_high_hz, r.vhf_low_hz, r.hf_hz) if v] if r else []
        fields[a.id] = dict(name=a.name, x=a.position.x, z=a.position.y, radio=" / ".join(f), tacan=a.tacan or "",
                            rwy=[(rw.main.name + "-" + rw.opposite.name, rw.main.heading) for rw in a.runways])
    if studio and name in folders:                       # exact runways, and the airfields pydcs does not know
        radio = studio.find(folders[name], "Radio.lua"); ids = {}
        if radio:
            text = open(radio, encoding="utf-8", errors="replace").read()
            for m in re.finditer(r"--\s*([^\n]+?)\s*\n\s*radioId = 'airfield(\d+)_.*?\n\t\};", text, re.S):
                fr = [mhz(float(v)) for b in ("UHF", "VHF_HI", "VHF_LOW", "HF") for v in re.findall(r"\[%s\] = \{\w+, ([\d.]+)\}" % b, m[0])]
                ids.setdefault(m[1].replace("_", " ").strip().lower(), (int(m[2]), " / ".join(fr)))
        free = 0
        for a in studio.airfields(folders[name]):
            if not a["pos"]: continue
            x, z = a["pos"]; near = min(fields.items(), key=lambda kv: (kv[1]["x"] - x) ** 2 + (kv[1]["z"] - z) ** 2, default=None)
            ends = [(r["name"], r["a"], r["b"]) for r in a["runways"]]
            if near and (near[1]["x"] - x) ** 2 + (near[1]["z"] - z) ** 2 < 3000 ** 2:
                if ends and "ends" not in near[1]: near[1]["ends"] = ends
            else:
                i, fr = ids.get(a["name"].lower(), (0, ""))
                if not i or i in fields: free -= 1; i = free
                fields[i] = dict(name=a["name"], x=x, z=z, radio=fr, tacan="", rwy=[], ends=ends)
    for i, a in sorted(fields.items()):
        if "ends" in a: rw = ";".join("%s,%.0f,%.0f,%.0f,%.0f" % (n, *p1, *p2) for n, p1, p2 in a["ends"])
        else: rw = ";".join("%s,%d" % r for r in a["rwy"])
        rows.append(("A", name, i, a["name"], "%.0f" % a["x"], "%.0f" % a["z"], a["radio"], a["tacan"], rw))
write("airfields.tsv", rows)
