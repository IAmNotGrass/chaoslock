#!/usr/bin/env python3
"""Prints window.ChaosHeroKits and window.ChaosAbilities for ui/events.js: each hero's four abilities
(Chaoslock/Events/HeroKits.cs), and each ability's Chinese name, icon and base cooldown from the game.
Usage: tools/ability-table.py <abilities.vdata as KV3 text> <Deadlock>/game/citadel/resource/localization/citadel_heroes/citadel_heroes_schinese.txt
(the KV3 text: ValveResourceFormat's export of scripts/abilities.vdata_c from game/citadel/pak01_dir.vpk)."""
import json, pathlib, re, sys

root = pathlib.Path(__file__).resolve().parent.parent
kits = re.findall(r'\["(hero_\w+)"\] = \("[^"]*", \[([^\]]*)\]\)', (root / "Chaoslock/Events/HeroKits.cs").read_text(encoding="utf-8"))
vdata = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8")
names = dict(re.findall(r'^\s*"([^"]+)"\s+"([^"]*)"', pathlib.Path(sys.argv[2]).read_text(encoding="utf-8"), re.M))

# Top-level entries: "\tname = \n\t{" … up to the next one; the icon is the entry's own (two tabs in).
images, cooldowns = {}, {}
def base_cooldown(entry):
	# Only read the base property, not a level bonus or the delay between charges.
	value = re.search(r'^\t{3}AbilityCooldown = \n\t{3}\{\n\t{4}m_strValue = "?([\d.]+)"?$', entry, re.M)
	if value:
		seconds = float(value[1])
		return int(seconds) if seconds.is_integer() else seconds

for m in re.finditer(r'^\t(\w+) = \n\t\{\n(.*?)(?=^\t\w+ = \n\t\{|\Z)', vdata, re.M | re.S):
	icon = re.search(r'^\t\tm_strAbilityImage = panorama:"file://\{images\}/([^"]+)"', m.group(2), re.M)
	if icon:
		cooldowns[m.group(1)] = base_cooldown(m.group(2))
		images[m.group(1)] = "panorama/images/" + re.sub(r"\.(psd|png|tga)$", r"_\1", icon.group(1)) + ".vtex_c"

out, heroes = {}, {}
for hero, abilities in kits:
	heroes[hero] = re.findall(r'"(\w+)"', abilities)
	for a in heroes[hero]:
		if a not in images:
			sys.exit(f"no icon for {a}")
		out[a] = [names.get(a, a), images[a], cooldowns.get(a)]
print("window.ChaosHeroKits = {")
for h, a in heroes.items():
	print(f"\t{h}: {json.dumps(a)},")
print("};")
print("window.ChaosAbilities = {")
for a, v in out.items():
	print(f"\t{a}: {json.dumps(v, ensure_ascii=False)},")
print("};")
