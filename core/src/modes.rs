//! The host's own modes, their adjustments to built-in ones, the built-in ones they deleted and
//! the last mode picked, in modes.json next to settings.json. Built-in modes live in the UI
//! (ui/events.js); the page lays the adjustments over them, and a mode reaches this side as the
//! JSON the page edits.

use serde_json::{Map, Value, json};
use std::path::{Path, PathBuf};

pub struct ModeStore {
	file: PathBuf,
	pub selected: Option<String>,
	pub custom: Vec<Value>,
	/// Built-in mode id → the settings changed from its defaults (random, bonus, match, rule params).
	pub adjusted: Map<String, Value>,
	/// Built-in modes the host deleted.
	pub deleted: Vec<String>,
}

impl ModeStore {
	pub fn load(file: PathBuf) -> ModeStore {
		let mut s = ModeStore { file, selected: None, custom: vec![], adjusted: Map::new(), deleted: vec![] };
		let Ok(text) = std::fs::read_to_string(&s.file) else { return s };
		match serde_json::from_str::<Value>(&text) {
			Ok(root) => {
				s.selected = root["selected"].as_str().map(str::to_string);
				s.custom = root["custom"].as_array().cloned().unwrap_or_default();
				s.adjusted = root["adjusted"].as_object().cloned().unwrap_or_default();
				s.deleted = root["deleted"].as_array().map(|a| a.iter().filter_map(|x| x.as_str().map(str::to_string)).collect()).unwrap_or_default();
			}
			Err(e) => crate::log::warn(format!("modes.json 读取失败（{e}），自定义玩法没有载入")),
		}
		s
	}

	pub fn save(&self) {
		let root = json!({ "selected": self.selected, "custom": self.custom, "adjusted": self.adjusted, "deleted": self.deleted });
		if let Err(e) = crate::fsx::write_atomic(&self.file, serde_json::to_string_pretty(&root).unwrap().as_bytes()) {
			crate::log::error(format!("modes.json 保存失败：{e}"));
		}
	}

	/// Adds or replaces a custom mode by its id; for a built-in one, keeps its adjustable settings.
	pub fn upsert(&mut self, mode: &Value) {
		let id = mode["id"].as_str().map(str::to_string);
		if mode["builtIn"].as_bool() == Some(true) {
			let Some(id) = id else { return };
			self.adjusted.insert(
				id,
				json!({ "random": mode["random"], "bonus": mode["bonus"], "match": mode["match"], "params": mode["params"] }),
			);
			return;
		}
		match self.custom.iter_mut().find(|m| m["id"].as_str() == id.as_deref()) {
			Some(slot) => *slot = mode.clone(),
			None => self.custom.push(mode.clone()),
		}
	}

	/// Back to a built-in mode's defaults.
	pub fn reset(&mut self, id: &str) {
		self.adjusted.remove(id);
	}

	/// A custom mode goes; a built-in one is hidden (and its adjustments dropped) until restored.
	pub fn delete(&mut self, id: &str) {
		let before = self.custom.len();
		self.custom.retain(|m| m["id"].as_str() != Some(id));
		if self.custom.len() == before && !id.is_empty() && !self.deleted.iter().any(|d| d == id) {
			self.deleted.push(id.to_string());
			self.adjusted.remove(id);
		}
		if self.selected.as_deref() == Some(id) {
			self.selected = None;
		}
	}
}

/// The game's units in a meter: item values written "5m" in its data are kept as 5 × this, and an
/// override has to be given the same way (the page shows meters).
const METER: f64 = 39.370_08;

fn meters(v: &Value) -> Value {
	v.as_f64().map(|x| json!((x * METER * 100.0).round() / 100.0)).unwrap_or_else(|| v.clone())
}

fn int(v: &Value) -> Result<i64, String> {
	v.as_f64().map(|f| f as i64).ok_or_else(|| format!("玩法数据缺少数值：{v}"))
}

fn boolean(v: &Value) -> Result<bool, String> {
	v.as_bool().ok_or_else(|| format!("玩法数据缺少开关：{v}"))
}

/// Writes a mode into the plugin's config file, keeping every setting a mode doesn't cover.
pub fn apply(file: &Path, mode: &Value) -> Result<(), String> {
	let text = std::fs::read_to_string(file).map_err(|e| format!("读取插件配置失败：{e}"))?;
	let mut root = crate::jsonc::parse(&text).map_err(|e| format!("插件配置格式有误：{e}"))?;
	let r = root.as_object_mut().ok_or("插件配置格式有误")?;
	let (random, bonus, m) = (&mode["random"], &mode["bonus"], &mode["match"]);

	r.insert("ModeName".into(), json!(mode["title"].as_str().unwrap_or("")));
	let rules: Vec<Value> = mode["rules"].as_array().map(|a| a.iter().filter(|x| x.is_string()).cloned().collect()).unwrap_or_default();
	r.insert("Rules".into(), Value::Array(rules));
	r.insert("AutoStart".into(), json!(boolean(&random["on"])?));
	r.insert("IntervalSeconds".into(), json!(int(&random["interval"])?));
	r.insert("FirstEventDelaySeconds".into(), json!(int(&random["first"])?));
	r.insert("UnseenEventBoost".into(), json!(random["boost"].as_f64().ok_or("玩法数据缺少 boost")?));
	if !r.get("Events").is_some_and(Value::is_object) {
		r.insert("Events".into(), json!({}));
	}
	let events = r["Events"].as_object_mut().unwrap();
	if let Some(pool) = random["pool"].as_object() {
		for (id, p) in pool {
			let e = events.entry(id.clone()).or_insert_with(|| json!({}));
			if !e.is_object() {
				*e = json!({});
			}
			e["Enabled"] = json!(boolean(&p["enabled"])?);
			e["Weight"] = json!(int(&p["weight"])?);
		}
	}
	r.insert("BonusOnBossKill".into(), json!(boolean(&bonus["on"])?));
	r.insert("BonusDurationSeconds".into(), json!(int(&bonus["duration"])?));
	r.insert("WarmupSeconds".into(), json!(int(&m["warmup"])?));
	r.insert("LockHeroes".into(), json!(boolean(&m["lockHeroes"])?));
	r.insert("CinematicIntro".into(), json!(boolean(&m["intro"])?));
	// This app joins the plugin's quick states into the last full one (app.rs, take_state).
	r.insert("QuickStates".into(), json!(true));
	// A custom mode's items (ui: mode.items); none for the others, so a switch clears them. Each:
	// "give" the item ("version": enhanced / corrupted) and/or keep its active effect on ("active",
	// with "modifier" and "values"). Entries from 1.0.4 have no "give": active effect only.
	let items: Vec<Value> = mode["items"].as_array().map(|a| a.iter().filter_map(|e| {
		let item = e["item"].as_str()?;
		let give = e["give"].as_bool().unwrap_or(false);
		let active = e["active"].as_bool().unwrap_or(e.get("give").is_none());
		let modifier = if active { e["modifier"].as_str().unwrap_or("") } else { "" };
		if !give && modifier.is_empty() {
			return None;
		}
		let team = match e["team"].as_str() { Some("amber") => 2, Some("sapphire") => 3, _ => 0 };
		// A value switched off (in "off") goes as nothing: 0, or 1 for a size multiplier. Ones in
		// "meters" are in meters on the page.
		let has = |list: &str, k: &str| e[list].as_array().is_some_and(|o| o.iter().any(|x| x.as_str() == Some(k)));
		let values: Map<String, Value> = e["values"].as_object().map(|v| v.iter().filter(|(_, x)| x.is_number()).map(|(k, x)| {
			let v = if has("off", k) { json!(if k == "ModelScaleGrowth" { 1.0 } else { 0.0 }) } else if has("meters", k) { meters(x) } else { x.clone() };
			(k.clone(), v)
		}).collect()).unwrap_or_default();
		let version = e["version"].as_str().unwrap_or("");
		// A handed-out item's passive with the mode's stats ("passiveValues", all of them; the page
		// sends them only when something differs from the game): off ones as 0, "statMeters" in meters.
		let passive = if give { e["passive"].as_str().unwrap_or("") } else { "" };
		let stats: Map<String, Value> = if passive.is_empty() { Map::new() } else {
			e["passiveValues"].as_object().map(|v| v.iter().filter(|(_, x)| x.is_number()).map(|(k, x)| {
				let v = if has("statsOff", k) { json!(0.0) } else if has("statMeters", k) { meters(x) } else { x.clone() };
				(k.clone(), v)
			}).collect()).unwrap_or_default()
		};
		Some(json!({ "Item": item, "Give": give, "Enhanced": version == "enhanced", "Corrupted": version == "corrupted", "Passive": passive, "Stats": stats, "Modifier": modifier, "Team": team, "Values": values }))
	}).collect()).unwrap_or_default();
	r.insert("ItemEffects".into(), Value::Array(items));

	// Rule settings (ui/events.js ChaosRuleParams); the page always sends all of them.
	let num = |v: &Value, default: f64| if v.is_number() { v.clone() } else { json!(default) };
	if let Some(ps) = mode["params"].as_object() {
		if let Some(melee) = ps.get("melee_fists").and_then(Value::as_object) {
			if let Some(items) = melee.get("items") {
				r.insert("MeleeItems".into(), items.clone());
			}
			r.insert("MeleeItemsEnhanced".into(), json!(melee.get("enhanced").and_then(Value::as_bool).unwrap_or(true)));
			r.insert("MeleeSilence".into(), json!(melee.get("silence").and_then(Value::as_bool).unwrap_or(true)));
			r.insert("MeleeDisarm".into(), json!(melee.get("disarm").and_then(Value::as_bool).unwrap_or(true)));
		}
		if let Some(pvz) = ps.get("plants_zombies").and_then(Value::as_object) {
			r.insert("PvzZombieCooldownSeconds".into(), num(&pvz.get("zombie").cloned().unwrap_or_default(), 10.0));
			r.insert("PvzTurretCooldownSeconds".into(), num(&pvz.get("turret").cloned().unwrap_or_default(), 0.5));
			r.insert("PvzPlantCooldownSeconds".into(), num(&pvz.get("wall").cloned().unwrap_or_default(), 2.0));
		}
		if let Some(lash) = ps.get("lash_kit").and_then(Value::as_object) {
			r.insert("LashCooldownSeconds".into(), num(&lash.get("cooldown").cloned().unwrap_or_default(), 0.5));
		}
		if let Some(copy) = ps.get("hero_copy").and_then(Value::as_object) {
			r.insert("HeroCopyHero".into(), json!(copy.get("hero").and_then(Value::as_str).unwrap_or("")));
			let slots: Vec<&str> = (0..4).map(|i| copy.get("slots").and_then(|s| s.get(i)).and_then(Value::as_str).unwrap_or("")).collect();
			r.insert("HeroCopySlots".into(), json!(slots));
		}
		// The two sides' item values, over whatever else the config has for them.
		if let Some(gt) = ps.get("giants_tiny").and_then(Value::as_object) {
			for (side, key) in [("giant", "GiantValues"), ("tiny", "TinyValues")] {
				let Some(values) = gt.get(side).and_then(Value::as_object) else { continue };
				if !r.get(key).is_some_and(Value::is_object) {
					r.insert(key.into(), json!({}));
				}
				let target = r[key].as_object_mut().unwrap();
				for (k, v) in values.iter().filter(|(_, v)| v.is_number()) {
					// Shrink Ray's speed is in meters on the page.
					target.insert(k.clone(), if side == "tiny" && k == "BonusMoveSpeed" { meters(v) } else { v.clone() });
				}
			}
		}
		if let Some(stealth) = ps.get("stealth").and_then(Value::as_object) {
			r.insert("StealthRevealSeconds".into(), num(&stealth.get("reveal").cloned().unwrap_or_default(), 1.5));
			r.insert("StealthAmbush".into(), json!(stealth.get("ambush").and_then(Value::as_bool).unwrap_or(true)));
			r.insert("StealthItemPassives".into(), json!(stealth.get("passives").and_then(Value::as_bool).unwrap_or(true)));
		}
	}
	// What's written here is the host's choice, so the plugin's old-version migrations mustn't redo it.
	if matches!(r.get("ConfigVersion").and_then(Value::as_i64), Some(2 | 3)) {
		r.insert("ConfigVersion".into(), json!(4));
	}
	r.shift_remove("DebugPurchases"); // the purchase probe is gone
	let out = format!("// Configuration for Chaoslock\n{}\n", serde_json::to_string_pretty(&root).unwrap());
	crate::fsx::write_atomic(file, out.as_bytes()).map_err(|e| format!("写入插件配置失败：{e}"))
}

pub fn duplicate_heroes(mode: &Value) -> bool {
	mode["match"]["duplicateHeroes"].as_bool().unwrap_or(false)
}

#[cfg(test)]
mod tests {
	use serde_json::json;

	#[test]
	fn giants_tiny_values_go_over_the_config() {
		let file = std::env::temp_dir().join(format!("chaoslock-modes-{}.jsonc", crate::fsx::random_hex(8)));
		std::fs::write(&file, r#"{ "GiantValues": { "BuffBulletResist": 45, "Other": 2 }, "HeroCopySlots": [] }"#).unwrap();
		let mode = json!({
			"title": "t", "rules": [],
			"random": { "on": true, "interval": 90, "first": 120, "boost": 3, "pool": {} },
			"bonus": { "on": false, "duration": 180 },
			"match": { "warmup": 45, "lockHeroes": true, "intro": true },
			"params": {
				"giants_tiny": { "giant": { "BuffBulletResist": 60 }, "tiny": { "BonusMoveSpeed": 9 } },
				"hero_copy": { "hero": "hero_haze", "slots": ["", "hero_lash"] },
				"stealth": { "reveal": 2, "ambush": false },
			},
			"items": [
				{ "item": "upgrade_colossus", "modifier": "upgrade_colossus/modifier_colossus_active", "team": "sapphire", "values": { "BuffBulletResist": 50, "SlowPercent": 24 }, "off": ["SlowPercent"] },
				{ "item": "upgrade_fleetfoot_boots", "modifier": "upgrade_fleetfoot_boots/modifier_fleetfoot_boots", "team": "both", "values": { "ActiveBonusMoveSpeed": 3 }, "meters": ["ActiveBonusMoveSpeed"] },
				{ "item": "upgrade_glass_cannon", "team": "amber", "give": true, "version": "corrupted", "active": false },
				{ "item": "upgrade_sprint_booster", "team": "both", "give": true, "version": "normal", "passive": "upgrade_sprint_booster/modifier_intrinsic_base", "passiveValues": { "BonusSprintSpeed": 3, "StaminaRecoveryPercent": 50 }, "statsOff": ["StaminaRecoveryPercent"], "statMeters": ["BonusSprintSpeed"] },
				{ "item": "upgrade_clip_size", "team": "both", "give": false, "active": false },
			],
		});
		super::apply(&file, &mode).unwrap();
		let written = crate::jsonc::parse(&std::fs::read_to_string(&file).unwrap()).unwrap();
		std::fs::remove_file(&file).unwrap();
		assert_eq!(written["GiantValues"], json!({ "BuffBulletResist": 60, "Other": 2 }));
		assert_eq!(written["HeroCopySlots"], json!(["", "hero_lash", "", ""]));
		assert_eq!((written["StealthAmbush"].clone(), written["StealthItemPassives"].clone()), (json!(false), json!(true)));
		assert_eq!(written["ItemEffects"], json!([
			{ "Item": "upgrade_colossus", "Give": false, "Enhanced": false, "Corrupted": false, "Passive": "", "Stats": {}, "Modifier": "upgrade_colossus/modifier_colossus_active", "Team": 3, "Values": { "BuffBulletResist": 50, "SlowPercent": 0.0 } },
			{ "Item": "upgrade_fleetfoot_boots", "Give": false, "Enhanced": false, "Corrupted": false, "Passive": "", "Stats": {}, "Modifier": "upgrade_fleetfoot_boots/modifier_fleetfoot_boots", "Team": 0, "Values": { "ActiveBonusMoveSpeed": 118.11 } },
			{ "Item": "upgrade_glass_cannon", "Give": true, "Enhanced": false, "Corrupted": true, "Passive": "", "Stats": {}, "Modifier": "", "Team": 2, "Values": {} },
			{ "Item": "upgrade_sprint_booster", "Give": true, "Enhanced": false, "Corrupted": false, "Passive": "upgrade_sprint_booster/modifier_intrinsic_base", "Stats": { "BonusSprintSpeed": 118.11, "StaminaRecoveryPercent": 0.0 }, "Modifier": "", "Team": 0, "Values": {} },
		]));
		assert_eq!(written["TinyValues"], json!({ "BonusMoveSpeed": 354.33 }));
		assert_eq!(written["QuickStates"], json!(true));
	}
}
