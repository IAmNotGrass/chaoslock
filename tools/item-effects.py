#!/usr/bin/env python3
"""Prints window.ChaosItems and window.ChaosItemEffects for ui/events.js.
ChaosItems: every item the shop sells, in the shop's order (weapon, vitality, spirit; tiers 1-4, then
the Street Brawl legendaries as tier 5; alphabetical by English name within a tier, as the shop).
Each: name, cat, tier, icon, corrupt (has a corrupted version); passive: its intrinsic modifier,
whose values (stats: [setting, label, unit, game, enhanced, corrupted]) a mode can change; fixed:
what the item's own code works out from its data, which can't be ([label, value]). Disabled items
are left out.
ChaosItemEffects: the active items whose effect a custom mode can keep on for the whole match,
each with the buff modifier its active use puts on the player and that modifier's values, as the
game has them (name, game value, enhanced value, unit).
Usage: tools/item-effects.py <abilities.vdata as KV3 text> <Deadlock>/game/citadel/resource/localization
(the KV3 text: ValveResourceFormat's export of scripts/abilities.vdata_c from game/citadel/pak01_dir.vpk)."""
import json, pathlib, re, sys

# item: (modifier its active use puts on the player, values shown, what it does that isn't a value[, a
# debuff: True])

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
	"MoveWhileZoomedSpeedPenaltyReductionPercent": ("开镜时移速惩罚减少", "%"),
	"TechArmorDamageReduction": ("元灵伤害减免", "%"),
	"HealAmpRegenPercent": ("生命回复增强", "%"),
	"SlideTurnScale": ("滑铲转向", "%"),
}
# Values that are switches, not amounts: not offered.
NOT_STATS = {"EnableAbilityCharges"}

vdata = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8-sig")
loc, english = {}, {}
for f in pathlib.Path(sys.argv[2]).glob("*/*_schinese.txt"):
	loc.update(re.findall(r'^\s*"([^"]+)"\s+"([^"]*)"', f.read_text(encoding="utf-8"), re.M))
for f in pathlib.Path(sys.argv[2]).glob("*/*_english.txt"):
	english.update(re.findall(r'^\s*"(upgrade_\w+)"\s+"([^"]*)"', f.read_text(encoding="utf-8"), re.M))


def block(name):
	m = re.search(r'^\t' + name + r' = \n\t\{\n(.*?)(?=^\t\w+ = \n\t\{|\Z)', vdata, re.M | re.S)
	return m.group(1)

def number(s):
	s = s.strip('"')
	unit = "m" if s.endswith("m") else ""
	return float(s.rstrip("m")), unit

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

CATEGORY = {"EItemSlotType_WeaponMod": "weapon", "EItemSlotType_Armor": "vitality", "EItemSlotType_Tech": "spirit"}
# Ability properties every item has; only shown (as fixed) for items you use.
GENERIC = {"AbilityCastRange", "AbilityUnitTargetLimit", "AbilityCastDelay", "AbilityChannelTime", "AbilityPostCastDuration",
	"AbilityCharges", "AbilityCooldownBetweenCharge", "ChannelMoveSpeed", "AbilityResourceCost", "TechPower", "WeaponPower"}

def upgrades(b, start):
	"""Property bonuses of the first m_vecPropertyUpgrades after `start` (enhanced or corrupted)."""
	i = b.find(start)
	if i < 0:
		return {}
	seg = b[i:]
	seg = seg[:seg.find("]")]
	return {k: number(v)[0] for k, v in re.findall(r'm_strPropertyName = "(\w+)"\s*m_strBonus = "([^"]+)"', seg)}

def unit_of(k, raw_unit):
	if raw_unit == "m":
		return "米"
	return loc.get(k + "_postfix", "").replace("{s:sign}", "")

shop = []
for m in re.finditer(r'^\t(upgrade_\w+) = \n\t\{\n(.*?)(?=^\t\w+ = \n\t\{|\Z)', vdata, re.M | re.S):
	item, b = m.group(1), m.group(2)
	field = lambda k: (re.search(r'^\t\t' + k + r' = ([^\n]*)', b, re.M) or [None, ""])[1].strip('"')
	icon = re.search(r'm_strShopIconLarge = panorama:"file://\{images\}/([^"]+)"', b)
	if field("m_bDisabled") == "true" or field("m_bInDevelopment") == "true" or not icon or field("m_eItemSlotType") not in CATEGORY:
		continue
	tier = int(field("m_iItemTier")[-1])
	props = dict(re.findall(r'^\t\t\t(\w+) = \n\t\t\t\{\n\t\t\t\tm_strValue = ([^\n]+)', b, re.M))
	enh, cor = upgrades(b, "m_vecAbilityUpgrades"), upgrades(b, "m_CorruptedItemInfo")
	# The intrinsic modifier and the values it takes from the item.
	passive, keys = "", []
	intrinsics = re.search(r'^\t\tm_AutoIntrinsicModifiers =\s*\[(.*?)^\t\t\]', b, re.M | re.S)
	if intrinsics:
		# Nested subclasses include on-hit debuffs and proc rewards. Only read properties
		# on the modifier the game actually attaches to the holder.
		for s in re.findall(r'^\t\t\tsubclass:\s*\{(.*?)^\t\t\t\}', intrinsics[1], re.M | re.S):
			name = re.search(r'^\t{4}_my_subclass_name = "(\w+)"', s, re.M)
			reg = re.search(r'^\t{4}m_vecAutoRegisterModifierValueFromAbilityPropertyName =\s*\[(.*?)\]', s, re.M | re.S)
			keys = [k for k in re.findall(r'"(\w+)"', reg.group(1)) if k in props and k not in NOT_STATS] if name and reg else []
			if keys:
				passive = f"{item}/{name.group(1)}"
				break
	stats = []
	for k in keys:
		v, raw = number(props[k])
		label, forced = LABELS.get(k, (loc.get(k + "_label", k), None))
		stats.append([k, label, forced or unit_of(k, raw), v, round(v + enh.get(k, 0), 3), round(v + cor.get(k, 0), 3)])
	active = "PASSIVE" not in field("m_eAbilityActivation")
	fixed = []
	for k, raw in props.items():
		# The active effect's values (ITEMS) can be changed there, so they're not listed as fixed.
		if k in keys or k in GENERIC or k in (ITEMS.get(item, (None, []))[1]) or k + "_label" not in loc or (not active and k in ("AbilityCooldown", "AbilityDuration")):
			continue
		v, u = number(raw)
		if v == 0:
			continue
		fixed.append([loc[k + "_label"], f"{v:g}{unit_of(k, u) or ('秒' if k in ('AbilityCooldown', 'AbilityDuration') else '')}"])
	shop.append((list(CATEGORY.values()).index(CATEGORY[field("m_eItemSlotType")]), tier, english.get(item, item).lower(), item, {
		"name": loc.get(item, english.get(item, item)), "cat": CATEGORY[field("m_eItemSlotType")], "tier": tier,
		"icon": "panorama/images/" + re.sub(r"\.(psd|png)$", r"_\1", icon.group(1)) + ".vtex_c", "corrupt": "m_CorruptedItemInfo" in b,
		"passive": passive, "stats": stats, "fixed": fixed}))
print("window.ChaosItems = {")
for *_, item, row in sorted(shop):
	print(f"\t{item}: {json.dumps(row, ensure_ascii=False)},")
print("};")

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
