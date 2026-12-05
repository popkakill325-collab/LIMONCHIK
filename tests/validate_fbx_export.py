"""Validate generated FBX binaries and NeonCity sidecar contracts."""
import json, math, sys
from pathlib import Path
MAGIC = b"Kaydara FBX Binary  \x00\x1a\x00"

def fail(path, message):
    raise SystemExit("{}: {}".format(path, message))

def validate(path):
    data = path.read_bytes()
    if not data.startswith(MAGIC) or len(data) < 128:
        fail(path, "invalid or truncated binary FBX")
    side = path.with_suffix(".neoncity.json")
    if not side.is_file(): fail(path, "matching sidecar missing")
    try: m = json.loads(side.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as exc: fail(side, "invalid JSON: {}".format(exc))
    if m.get("assetName") != path.stem or m.get("schemaVersion") != 1: fail(side, "asset name/schema mismatch")
    if m.get("units") != "meters" or m.get("unityUnitsPerMeter") != 1.0: fail(side, "asset is not meter-based")
    parts = m.get("parts")
    if not isinstance(parts,list) or not parts: fail(side,"parts must be non-empty")
    materials = m.get("materials")
    if not isinstance(materials,list) or not materials: fail(side,"materials palette must be non-empty")
    palette = set()
    for material in materials:
        name = material.get("name")
        color = material.get("baseColor")
        if not isinstance(name,str) or not name or name in palette: fail(side,"missing/duplicate material name")
        if not isinstance(color,list) or len(color)!=3 or not all(isinstance(x,(int,float)) and math.isfinite(x) for x in color): fail(side,"invalid baseColor: "+str(name))
        for key in ("roughness","metallic","emission"):
            value=material.get(key)
            if not isinstance(value,(int,float)) or not math.isfinite(value): fail(side,"invalid "+key+": "+str(name))
        if not 0<=material["roughness"]<=1 or not 0<=material["metallic"]<=1 or material["emission"]<0: fail(side,"out-of-range PBR values: "+str(name))
        palette.add(name)
    names=[p.get("nodeName") for p in parts]
    if any(not isinstance(n,str) or not n for n in names) or len(names)!=len(set(names)): fail(side,"missing/duplicate node names")
    for part in parts:
        slots=part.get("materials")
        if not isinstance(slots,list) or not slots or not set(slots).issubset(palette): fail(side,"part references missing material palette entries")
    bounds=m.get("bounds",{})
    for k in ("min","max","size"):
        v=bounds.get(k)
        if not isinstance(v,list) or len(v)!=3 or not all(isinstance(x,(int,float)) and math.isfinite(x) for x in v): fail(side,"invalid bounds."+k)
    if any(abs((bounds["max"][i]-bounds["min"][i])-bounds["size"][i])>.001 for i in range(3)): fail(side,"bounds mismatch")
    c=m.get("collider")
    if not isinstance(c,dict) or c.get("type") not in ("box","mesh"): fail(side,"missing/unsupported collider")
    if c["type"]=="box":
        for k in ("center","size"):
            v=c.get(k)
            if not isinstance(v,list) or len(v)!=3 or not all(isinstance(x,(int,float)) and math.isfinite(x) for x in v): fail(side,"invalid collider."+k)
        if any(x<=0 for x in c["size"]): fail(side,"box dimensions must be positive")
    elif not isinstance(c.get("parts"),list) or not c["parts"] or not set(c["parts"]).issubset(set(names)): fail(side,"mesh collider references unknown parts")
    return len(data),len(parts)

def main():
    root=Path(sys.argv[1]) if len(sys.argv)>1 else Path("NeonCityKit")
    files=sorted(root.glob("*.fbx"))
    if not files: raise SystemExit("No FBX assets found in {}".format(root))
    expected={p.stem+".neoncity.json" for p in files}
    actual={p.name for p in root.glob("*.neoncity.json")}
    if expected!=actual: raise SystemExit("FBX/sidecar mismatch: missing={}, orphaned={}".format(sorted(expected-actual),sorted(actual-expected)))
    total_bytes=total_parts=0
    for p in files:
        size,parts=validate(p);total_bytes+=size;total_parts+=parts
        print("PASS {} — {} bytes, {} parts".format(p.name,size,parts))
    print("Validated {} FBX assets, {} parts, {} bytes.".format(len(files),total_parts,total_bytes))

if __name__=="__main__": main()
