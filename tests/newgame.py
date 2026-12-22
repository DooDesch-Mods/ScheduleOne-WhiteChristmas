"""Loads an untouched new game, whose RV is still whole: python -I tests/newgame.py <slot>
Puts it into save 5 of the slot, which session.ps1 lays out anew at every start. The game has to be in the menu or in a save."""
import json
import pathlib
import shutil
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Workspace" / "tools" / "bridge"))
import s1

game = s1.Game(sys.argv[1])
if (game.call("get_state").get("result") or {}).get("scene") != "Menu":
    game.call("return_to_menu")
    time.sleep(12)
saves = game.call("list_saves")["result"]["saves"]
save = pathlib.Path(next(s["path"] for s in saves if s["slot"] == 5))
if save.name != "SaveGame_5": sys.exit(f"save 5 is at {save}")
info = {name: json.loads((save / name).read_text("utf8")) for name in ("Game.json", "Metadata.json")}
source = ROOT / "_MPTest" / "Schedule I" / "Schedule I_Data" / "StreamingAssets" / "DefaultSave"
shutil.rmtree(save)
shutil.copytree(source, save, ignore=shutil.ignore_patterns("*.meta"))
info["Game.json"]["OrganisationName"] = "New game"
info["Metadata.json"]["PlayTutorial"] = False
for name, data in info.items(): (save / name).write_text(json.dumps(data), "utf8")
print("load", game.call("load_save", {"slot": 5}).get("ok"))
