"""Shared loaders for the FFI -> FFV monster port (recon + generator).

Reads the master CSVs, English system text and monster AI scripts of both games from
<ROOT>/{ffi,ffv}-master/<table>, -text/system_en, -ai/<script>.json. ROOT defaults to extracted/ (recon
dumps); the extractor writes the same layout to ff1-cache/monsters/src and calls set_root.
"""
import csv, glob, json, os

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "extracted")


def set_root(path):
    """Read from another folder with the same layout (the extractor writes one: ff1-cache/monsters/src)."""
    global ROOT
    ROOT = path


def table(game, name):
    with open(os.path.join(ROOT, f"{game}-master", name), encoding="utf-8") as f:
        return list(csv.DictReader(f))


def by_id(rows):
    return {int(r["id"]): r for r in rows}


def text(game):
    out = {}
    path = os.path.join(ROOT, f"{game}-text", "system_en")
    with open(path, encoding="utf-8") as f:
        for line in f:
            if "\t" in line:
                k, v = line.rstrip("\r\n").split("\t", 1)
                out[k] = v
    return out


def ability_names(game):
    """ability id -> English name (content rows of type 4)."""
    t = text(game)
    names = {}
    for r in table(game, "content"):
        if r["type_id"] == "4":
            names.setdefault(int(r["type_value"]), t.get(r["mes_id_name"], r["mes_id_name"]))
    return names


def monster_names(game):
    t = text(game)
    return {int(r["id"]): t.get(r["mes_id_name"], r["mes_id_name"]) for r in table(game, "monster")}


def ai_scripts(game):
    """script name -> parsed JSON."""
    out = {}
    for f in glob.glob(os.path.join(ROOT, f"{game}-ai", "*.json")):
        with open(f, encoding="utf-8") as fh:
            out[os.path.splitext(os.path.basename(f))[0]] = json.load(fh)
    return out


def acts(script):
    """[(ability id, weight)] of every Act in a script."""
    res = []
    for m in script.get("Mnemonics", []):
        if m["mnemonic"] == "Act":
            o = m.get("operands", {})
            iv, rv = o.get("iValues", []), o.get("rValues", [])
            res += [(a, rv[i] if i < len(rv) else 0) for i, a in enumerate(iv) if a]
    return res
