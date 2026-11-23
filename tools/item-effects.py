#!/usr/bin/env python3
"""Prints window.ChaosItemEffects for ui/events.js: the active items a custom mode can give for the
whole match, each with the buff modifier its active use puts on the player and that modifier's
values, as the game has them (name, game value, enhanced value, unit).
Usage: tools/item-effects.py <abilities.vdata as KV3 text> <Deadlock>/game/citadel/resource/localization
(the KV3 text: ValveResourceFormat's export of scripts/abilities.vdata_c from game/citadel/pak01_dir.vpk)."""
import json, pathlib, re, sys

# item: (modifier its active use puts on the player, values shown, what it does that isn't a value[, a
# debuff: True])
ITEMS = {
	"upgrade_colossus": ("modifier_colossus_active", ["BuffBulletResist", "BuffTechResist", "BonusMeleeDamagePercent", "ModelScaleGrowth", "SlowPercent", "GroundDashReductionPercent"], ""),
	"upgrade_shrink_ray": ("modifier_shrink_ray", ["BonusMoveSpeed", "BonusFireRate", "ModelScaleGrowth"], ""),
	"upgrade_metal_skin": ("modifier_citadel_metal_skin", ["ActiveMoveSpeedPenalty", "GroundDashReductionPercent"], "免疫子弹伤害"),
	"upgrade_unstoppable": ("modifier_unstoppable", [], "免疫控制效果"),
	"upgrade_return_fire": ("modifier_armor_return_fire", ["BulletDamageReflectedPct", "SpiritDamageReflectedPct"], "把受到的伤害反弹给攻击者"),
	"upgrade_dps_aura": ("modifier_dps_aura_active", ["BonusFireRate", "ActiveBonusMoveSpeed"], "35 米内的队友也有"),
	"upgrade_silencer": ("modifier_silencer_proc_active", ["EMPDuration"], "子弹命中会沉默敌人"),
	"upgrade_infuser": ("modifier_infuser", ["BonusSpirit", "AbilityLifestealPercentHero"], ""),
	"upgrade_blood_tribute": ("modifier_blood_tribute", ["BonusFireRate", "StatusResistancePercent", "BonusMoveSpeed"], ""),
	"upgrade_fleetfoot_boots": ("modifier_fleetfoot_boots", ["ActiveBonusMoveSpeed", "SlowResistancePercent"], ""),
	"upgrade_fury_trance": ("modifier_fury_trance", ["ActiveBonusMoveSpeed", "MoveWhileShootingSpeedPenaltyReductionPercent"], ""),
	"upgrade_celestial_guidance": ("modifier_celestial_guidance", ["StaminaCooldownReduction", "BuffMoveSpeedBonus"], ""),
	# Debuffs: the chosen team gets them.
	"upgrade_greater_withering_whip": ("upgrade_greater_withering_whip_debuff", ["BulletArmorReduction"], "被缴械，不能开枪", True),
	"upgrade_targeted_silence": ("modifier_citadel_silenced", [], "被沉默，不能放技能", True),
}

# Where the game's own label is missing or unclear: (label, unit).
LABELS = {
	"ModelScaleGrowth": ("体型", "×"),
	"MoveWhileShootingSpeedPenaltyReductionPercent": ("开火时移速惩罚减少", "%"),
	"ActiveMoveSpeedPenalty": ("移动速度", None),
	"StaminaCooldownReduction": ("耐力恢复加快", "%"),
	"AbilityLifestealPercentHero": ("元灵吸血", "%"),
	"SlowPercent": ("附近敌人减速", "%"),
	"GroundDashReductionPercent": ("冲刺距离", "%"),
	"BulletDamageReflectedPct": ("反弹子弹伤害", "%"),
	"SpiritDamageReflectedPct": ("反弹元灵伤害", "%"),
	"EMPDuration": ("沉默时间", "秒"),
	"BulletArmorReduction": ("子弹抗性", "%"),
}

vdata = pathlib.Path(sys.argv[1]).read_text()
loc = {}
for f in pathlib.Path(sys.argv[2]).glob("*/*_schinese.txt"):
	loc.update(re.findall(r'^\s*"([^"]+)"\s+"([^"]*)"', f.read_text(encoding="utf-8"), re.M))

def block(name):
	m = re.search(r'^\t' + name + r' = \n\t\{\n(.*?)(?=^\t\w+ = \n\t\{|\Z)', vdata, re.M | re.S)
	return m.group(1)

def number(s):
	s = s.strip('"')
	unit = "m" if s.endswith("m") else ""
	return float(s.rstrip("m")), unit

out = {}
for item, (modifier, keys, special, *debuff) in ITEMS.items():
	b = block(item)
	props = dict(re.findall(r'^\t\t\t(\w+) = \n\t\t\t\{\n\t\t\t\tm_strValue = ([^\n]+)', b, re.M))
	up = b[b.find("m_vecAbilityUpgrades"):]
	up = up[:up.find("m_CorruptedItemInfo")] if "m_CorruptedItemInfo" in up else up[:up.find("]\n\t\t") + 1]
	bonus = {k: number(v)[0] for k, v in re.findall(r'm_strPropertyName = "(\w+)"\s*m_strBonus = "([^"]+)"', up)}
	icon = re.search(r'm_strShopIconLarge = panorama:"file://\{images\}/([^"]+)"', b).group(1)
	values = []
	for k in keys:
		if k not in props:
			sys.exit(f"{item}: no {k}")
		v, unit = number(props[k])
		label, forced = LABELS.get(k, (loc.get(k + "_label", k), None))
		unit = forced or unit
		if not unit and (k.endswith("Percent") or "Resist" in k or k.startswith("BonusFireRate") or k == "BaseAttackDamagePercent"):
			unit = "%"
		values.append([k, label, unit, v, round(v + bonus.get(k, 0), 3)])
	out[item] = {
		"name": loc.get(item, item),
		"icon": "panorama/images/" + re.sub(r"\.(psd|png)$", r"_\1", icon) + ".vtex_c",
		"modifier": f"{item}/{modifier}",
		"values": values,
		"special": special,
		"debuff": bool(debuff),
	}
print("window.ChaosItemEffects = {")
for k, v in out.items():
	print(f"\t{k}: {json.dumps(v, ensure_ascii=False)},")
print("};")
