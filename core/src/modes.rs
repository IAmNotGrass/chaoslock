//! Player-created modes and the last launch selection, stored next to settings.json.

use serde_json::{Map, Value, json};
use std::path::{Path, PathBuf};

#[derive(Clone)]
pub struct ModeStore {
	file: PathBuf,
	original: Option<String>,
	pub read_error: bool,
	pub selected: Option<String>,
	pub custom: Vec<Value>,
	// Round-trip unknown fields (including old preset tweaks) without publishing
	// them as playable modes or changing an older installation's data.
	extra: Map<String, Value>,
}

impl ModeStore {
	pub fn load(file: PathBuf) -> ModeStore {
		let mut s = ModeStore { file, original: None, read_error: true, selected: None, custom: vec![], extra: Map::new() };
		let text = match std::fs::read_to_string(&s.file) {
			Ok(text) => text,
			Err(e) => {
				if e.kind() == std::io::ErrorKind::NotFound && s.file.symlink_metadata().is_err() { s.read_error = false; }
				else { crate::log::warn(format!("modes.json 无法读取：{e}")); }
				return s;
			}
		};
		match serde_json::from_str::<Value>(&text) {
			Ok(Value::Object(mut root)) => {
				let Some(Value::Array(custom)) = root.remove("custom") else {
					crate::log::warn("modes.json 缺少有效的玩法列表，原文件已保留".to_string());
					return s;
				};
				s.original = Some(text);
				s.read_error = false;
				s.custom = custom;
				if let Some(Value::String(id)) = root.remove("selected")
					&& s.custom.iter().any(|m| m["id"].as_str() == Some(&id))
				{
					s.selected = Some(id);
				}
				s.extra = root;
			}
			Ok(_) => crate::log::warn("modes.json 格式不正确".to_string()),
			Err(e) => crate::log::warn(format!("modes.json 读取失败（{e}），自定义玩法没有载入")),
		}
		s
	}

	fn save(&mut self) -> bool {
		if self.read_error { return false; }
		// A stale editor must not overwrite a newly created or externally changed file.
		let unchanged = match &self.original {
			Some(text) => std::fs::read_to_string(&self.file).is_ok_and(|disk| &disk == text),
			None => self.file.symlink_metadata().is_err_and(|e| e.kind() == std::io::ErrorKind::NotFound),
		};
		if !unchanged {
			crate::log::warn("玩法文件已变化，已停止写入。请重启后重新编辑。".to_string());
			return false;
		}
		let mut root = self.extra.clone();
		root.insert("selected".into(), json!(self.selected));
		root.insert("custom".into(), json!(self.custom));
		let text = serde_json::to_string_pretty(&root).unwrap();
		if self.original.as_ref() == Some(&text) { return true; }
		if let Some(previous) = &self.original {
			if let Err(e) = crate::fsx::write_atomic(&self.file.with_extension("json.bak"), previous.as_bytes()) {
				crate::log::error(format!("玩法备份失败：{e}"));
				return false;
			}
		}
		if let Err(e) = crate::fsx::write_atomic(&self.file, text.as_bytes()) {
			crate::log::error(format!("modes.json 保存失败：{e}"));
			return false;
		}
		self.original = Some(text);
		true
	}

	/// Apply library edits only after the file has been replaced successfully.
	pub fn update(&mut self, change: impl FnOnce(&mut Self)) -> bool {
		let mut next = self.clone();
		change(&mut next);
		if !next.save() {
			return false;
		}
		*self = next;
		true
	}

	pub fn upsert(&mut self, mode: &Value) {
		let Some(id) = mode["id"].as_str() else { return };
		match self.custom.iter_mut().find(|m| m["id"].as_str() == Some(id)) {
			Some(slot) => *slot = mode.clone(),
			None => self.custom.push(mode.clone()),
		}
	}

	pub fn delete(&mut self, id: &str) {
		self.custom.retain(|m| m["id"].as_str() != Some(id));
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

fn cooldown(seconds: f64) -> f64 {
	if seconds > 0.0 { seconds.clamp(0.1, 600.0) } else { 0.0 }
}

#[derive(serde::Deserialize, serde::Serialize)]
#[serde(rename_all(deserialize = "camelCase", serialize = "PascalCase"))]
struct TeamKit {
	slots: [String; 4],
	cooldowns: [f64; 4],
}

fn team_kits(value: &Value) -> Option<[TeamKit; 2]> {
	// Read both teams together. An incomplete setup must not replace half of
	// a legacy plants_zombies match. The plugin checks its live hero catalogue.
	let mut teams: [TeamKit; 2] = serde_json::from_value(value.clone()).ok()?;
	for team in &mut teams {
		for slot in team.slots.iter().filter(|slot| !slot.is_empty()) {
			let hero = slot.strip_prefix("hero_")?;
			if hero.is_empty() || !hero.bytes().all(|c| c.is_ascii_alphanumeric() || c == b'_') {
				return None;
			}
		}
		team.cooldowns = team.cooldowns.map(cooldown);
	}
	Some(teams)
}

// The editor keeps settings for unselected rules too. Always clear inactive
// overrides so switching modes restores normal random events and legacy kits.
fn write_whole_match_settings(r: &mut Map<String, Value>, rules: &[Value], params: &Value) {
	let active = |id: &str| rules.iter().any(|rule| rule.as_str() == Some(id));
	let legend = &params["legendary_item"];
	let count = if active("legendary_item") { legend["count"].as_i64().unwrap_or(1).clamp(1, 17) } else { 1 };
	r.insert("WholeMatchLegendaryCount".into(), json!(count));
	let enhanced = active("legendary_item").then(|| legend["enhanced"].as_bool()).flatten();
	r.insert("WholeMatchLegendaryEnhanced".into(), json!(enhanced));

	let copy = &params["hero_copy"];
	// An older preset may omit the entire kit. Never reuse the previous
	// mode's hero or overridden slots when that happens.
	r.insert("HeroCopyHero".into(), json!(copy["hero"].as_str().unwrap_or("")));
	let slots: Vec<&str> = (0..4).map(|i| copy["slots"][i].as_str().unwrap_or("")).collect();
	r.insert("HeroCopySlots".into(), json!(slots));
	let caps = if !active("hero_copy") {
		[0.0; 4]
	} else if let Some(values) = copy["cooldowns"].as_array() {
		std::array::from_fn(|i| cooldown(values.get(i).and_then(Value::as_f64).unwrap_or_default()))
	} else {
		// Previously a single value applied only to replaced basic skills.
		let seconds = cooldown(copy["cooldown"].as_f64().unwrap_or_default());
		let assigned = |i: usize| !copy["slots"][i].as_str().unwrap_or_default().is_empty();
		let partial = copy["hero"].as_str().unwrap_or_default().is_empty() && (0..4).any(assigned);
		std::array::from_fn(|i| if i < 3 && (!partial || assigned(i)) { seconds } else { 0.0 })
	};
	r.insert("HeroCopyCooldowns".into(), json!(caps));
	r.insert("HeroCopyMaxLevel".into(), json!(false));
	r.insert("HeroCopyCooldownSeconds".into(), json!(0.0));

	let pvz = &params["plants_zombies"];
	let kits = if active("plants_zombies") { team_kits(&pvz["teams"]) } else { None };
	r.insert("SwapTeamKits".into(), json!(false));
	r.insert("TeamKits".into(), json!(kits));

	let scale = if active("shrink") { params["shrink"]["scale"].as_f64().unwrap_or(0.5).clamp(0.1, 3.0) } else { 0.0 };
	r.insert("WholeMatchShrinkScale".into(), json!(scale));
}

pub fn brawl(mode: &Value) -> Option<&Value> {
	(mode["base"] == "streetBrawl").then_some(&mode["brawl"])
}

fn christmas(mode: &Value) -> bool {
	let options = brawl(mode).unwrap_or(&mode["match"]);
	options["ChristmasMode"].as_bool().unwrap_or_else(|| {
		// Migrate modes from preview 1 without silently losing their overrides.
		options["BrokerWeights"].as_object().is_some_and(|weights| !weights.is_empty())
	})
}

/// A standard game can mount a Broker override without enabling Street Brawl.
pub fn pack_options(mode: &Value) -> Option<Value> {
	if let Some(brawl) = brawl(mode) {
		let mut options = brawl.clone();
		let data = options.as_object_mut()?;
		data.remove("Standard");
		// Retired preview fields must never change hero income or override the item budget.
		data.remove("RoundSouls");
		data.remove("NormalTiers");
		data.remove("ChristmasMode");
		if !christmas(mode) { data.remove("BrokerWeights"); }
		return Some(options);
	}
	if !christmas(mode) { return None; }
	let weights = mode["match"]["BrokerWeights"].as_object()?;
	(!weights.is_empty()).then(|| json!({"Standard": true, "BrokerWeights": weights}))
}

/// Writes a mode into the plugin's config file, keeping every setting a mode doesn't cover.
pub fn apply(file: &Path, mode: &Value, room: &crate::settings::Settings) -> Result<(), String> {
	let text = std::fs::read_to_string(file).map_err(|e| format!("读取插件配置失败：{e}"))?;
	let mut root = crate::jsonc::parse(&text).map_err(|e| format!("插件配置格式有误：{e}"))?;
	let r = root.as_object_mut().ok_or("插件配置格式有误")?;
	// Retire server options superseded by the new schedule and Shadow Strike.
	for key in ["WarningSeconds", "WarningText", "SinnersRemoveOnEnd", "StealthAmbush", "StealthItemPassives"] {
		r.remove(key);
	}
	let (random, bonus, m) = (&mode["random"], &mode["bonus"], &mode["match"]);

	if let Some(options) = brawl(mode) {
		if !matches!(options["Hands"].as_u64(), Some(3..=5)) || !matches!(options["Picks"].as_u64(), Some(1..=2))
			|| !matches!(options["Rerolls"].as_u64(), Some(0..=99)) || !options["UnlimitedRerolls"].is_boolean()
		{
			return Err("街头乱斗的轮数、选择数或重掷设置无效".into());
		}
		r.insert("StreetBrawl".into(), pack_options(mode).ok_or("乱斗设置无效")?);
	} else {
		r.remove("StreetBrawl");
	}
	r.insert("ModeName".into(), json!(mode["title"].as_str().unwrap_or("")));
	let (bots, cap) = if brawl(mode).is_some() { (&room.brawl_bots, 4) } else { (&room.bots, 6) };
	r.insert("MatchBots".into(), json!({
		"Amber": bots.amber.min(cap), "Sapphire": bots.sapphire.min(cap),
		"Difficulty": bots.difficulty, "MaxPlayers": room.max_players.clamp(1, 32)
	}));
	let rules: Vec<Value> = mode["rules"].as_array().map(|a| a.iter().filter(|x| x.is_string()).cloned().collect()).unwrap_or_default();
	write_whole_match_settings(r, &rules, &mode["params"]);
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
	r.insert("WarmupSeconds".into(), json!(if brawl(mode).is_some() { 0 } else { int(&m["warmup"])? }));
	r.insert("LockHeroes".into(), json!(boolean(&m["lockHeroes"])?));
	r.insert("ChristmasMode".into(), json!(christmas(mode)));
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
	fn corrupt_or_outdated_library_never_overwrites_the_source() {
		let dir = std::env::temp_dir().join(crate::fsx::random_hex(10));
		std::fs::create_dir(&dir).unwrap();
		let file = dir.join("modes.json");
		for broken in [r#"{"custom":[{"id":"a"},{"id":"b"}],}"#, r#"{"custom":{}}"#, "[]", "{}"] {
			std::fs::write(&file, broken).unwrap();
			let mut store = super::ModeStore::load(file.clone());
			assert!(store.read_error);
			assert!(!store.update(|s| s.upsert(&json!({"id":"c"}))));
			assert!(!store.update(|s| s.delete("a")));
			assert!(!store.update(|s| s.selected = Some("c".into())));
			assert_eq!(std::fs::read_to_string(&file).unwrap(), broken);
		}
		let source = r#"{"custom":[{"id":"a"}]}"#;
		std::fs::write(&file, source).unwrap();
		let mut first = super::ModeStore::load(file.clone());
		let mut stale = first.clone();
		assert!(first.update(|s| s.upsert(&json!({"id":"b"}))));
		assert!(!stale.update(|s| s.upsert(&json!({"id":"c"}))));
		assert_eq!(std::fs::read_to_string(dir.join("modes.json.bak")).unwrap(), source);
		assert_eq!(super::ModeStore::load(file).custom, first.custom);
		std::fs::remove_dir_all(dir).unwrap();
	}

	#[test]
	fn mode_edits_survive_reload() {
		let file = std::env::temp_dir().join(format!("chaoslock-library-{}.json", crate::fsx::random_hex(8)));
		let mut store = super::ModeStore::load(file.clone());
		let mode = json!({ "id": "custom-1", "title": "新玩法", "rules": ["stealth"] });
		assert!(store.update(|s| s.upsert(&mode)));
		let loaded = super::ModeStore::load(file.clone());
		std::fs::remove_file(file).unwrap();
		assert_eq!(store.custom, vec![mode]);
		assert_eq!(loaded.custom, store.custom);
	}

	#[test]
	fn old_selection_does_not_create_a_mode_and_the_last_custom_mode_can_be_deleted() {
		let file = std::env::temp_dir().join(format!("chaoslock-library-{}.json", crate::fsx::random_hex(8)));
		let custom = json!({ "id": "my-mode", "rules": ["lash_kit"], "builtIn": false });
		let old = json!({ "selected": "chaos", "adjusted": { "chaos": { "match": { "warmup": 15 } } },
			"deleted": ["lash"], "custom": [custom] });
		std::fs::write(&file, old.to_string()).unwrap();
		let mut store = super::ModeStore::load(file.clone());
		assert!(store.selected.is_none());
		assert_eq!(store.custom, vec![custom]);
		assert!(store.update(|s| s.selected = Some("my-mode".into())));
		let mut store = super::ModeStore::load(file.clone());
		assert_eq!(store.selected.as_deref(), Some("my-mode"));
		assert!(store.update(|s| s.delete("my-mode")));
		let empty = super::ModeStore::load(file.clone());
		std::fs::remove_file(file.with_extension("json.bak")).unwrap();
		std::fs::remove_file(file).unwrap();
		assert!(empty.custom.is_empty() && empty.selected.is_none());
		assert_eq!(empty.extra["adjusted"], old["adjusted"]);
	}

	#[test]
	fn failed_mode_edits_leave_library_unchanged() {
		// A file in place of the parent directory fails even under a privileged test account.
		let blocker = std::env::temp_dir().join(format!("chaoslock-library-{}", crate::fsx::random_hex(8)));
		std::fs::write(&blocker, b"").unwrap();
		let mut store = super::ModeStore::load(blocker.join("modes.json"));
		let mode = json!({ "id": "custom-1", "title": "已有玩法" });
		store.upsert(&mode);
		store.selected = Some("custom-1".into());
		let saved = store.update(|s| s.delete("custom-1"));
		std::fs::remove_file(blocker).unwrap();
		assert!(!saved);
		assert_eq!(store.selected.as_deref(), Some("custom-1"));
		assert_eq!(store.custom, vec![mode]);
	}

	#[test]
	fn brawl_is_opt_in_and_does_not_leak_into_standard_modes() {
		let path = std::env::temp_dir().join(format!("brawl-{}.json", crate::fsx::random_hex(8)));
		std::fs::write(&path, "{}").unwrap();
		let mut mode = json!({
			"base":"streetBrawl", "brawl":{"Hands":4,"Picks":1,"Rerolls":1,"UnlimitedRerolls":false,
				"ItemBudgets":{"0":7200,"custom.1":9600},"Weights":{"Rare.0.1":3},
				"Chances":{"Rare.1":60,"Legendary.1":40,"Enhanced.1":0,"BonusOne.1":35,"BonusTwo.1":25}},
			"random":{"on":false,"interval":30,"first":30,"boost":3}, "bonus":{"on":false,"duration":180},
			"match":{"warmup":10,"lockHeroes":true,"intro":false}, "rules":["shrink"]
		});
		let read = || crate::jsonc::parse(&std::fs::read_to_string(&path).unwrap()).unwrap();
		let room = serde_json::from_value(json!({"maxPlayers":8, "bots":{"amber":5},
			"brawlBots":{"amber":2,"sapphire":4,"difficulty":"hard"}})).unwrap();
		super::apply(&path, &mode, &room).unwrap();
		assert_eq!(read()["MatchBots"], json!({"Amber":2,"Sapphire":4,"Difficulty":"hard","MaxPlayers":8}));
		assert_eq!(read()["StreetBrawl"], mode["brawl"]);
		let mut preview = mode.clone();
		preview["brawl"]["RoundSouls"] = json!({"0":0});
		preview["brawl"]["NormalTiers"] = json!({"0.0":4});
		assert_eq!(super::pack_options(&preview).unwrap(), mode["brawl"]);
		assert_eq!(read()["WarmupSeconds"], 0);
		assert_eq!(read()["Rules"], mode["rules"]);
		assert_eq!(read()["ChristmasMode"], false);
		mode["brawl"]["CorruptionMode"] = json!(true);
		super::apply(&path, &mode, &Default::default()).unwrap();
		assert_eq!(read()["StreetBrawl"]["CorruptionMode"], true);
		assert_eq!(read()["ChristmasMode"], false);
		mode["brawl"]["ChristmasMode"] = json!(true);
		super::apply(&path, &mode, &Default::default()).unwrap();
		assert_eq!(read()["ChristmasMode"], true);
		mode["brawl"]["Picks"] = json!(3);
		assert!(super::apply(&path, &mode, &Default::default()).is_err());
		mode["base"] = json!("standard");
		super::apply(&path, &mode, &Default::default()).unwrap();
		assert!(read().get("StreetBrawl").is_none());
		assert_eq!(read()["WarmupSeconds"], 10);
		assert_eq!(read()["MatchBots"]["Sapphire"], 0);
		super::apply(&path, &mode, &room).unwrap();
		assert_eq!(read()["MatchBots"], json!({"Amber":5,"Sapphire":0,"Difficulty":"medium","MaxPlayers":8}));
		assert_eq!(read()["ChristmasMode"], false);
		mode["match"]["ChristmasMode"] = json!(true);
		super::apply(&path, &mode, &Default::default()).unwrap();
		assert_eq!(read()["ChristmasMode"], true);
		assert!(read().get("StreetBrawl").is_none());
		std::fs::remove_file(path).unwrap();
	}

	#[test]
	fn random_legendaries_do_not_change_the_timed_event() {
		let params = json!({"legendary_item":{"count":3,"enhanced":true}});
		let mut r = serde_json::Map::new();
		r.insert("LegendaryEnhanced".into(), json!(false));
		let rules = [json!("legendary_item")];
		super::write_whole_match_settings(&mut r, &rules, &params);
		assert_eq!(r["WholeMatchLegendaryCount"], 3);
		assert_eq!(r["WholeMatchLegendaryEnhanced"], true);
		assert_eq!(r["LegendaryEnhanced"], false);
		super::write_whole_match_settings(&mut r, &[], &params);
		assert_eq!(r["WholeMatchLegendaryCount"], 1);
		assert!(r["WholeMatchLegendaryEnhanced"].is_null());
		super::write_whole_match_settings(&mut r, &rules, &json!({}));
		assert_eq!(r["WholeMatchLegendaryCount"], 1);
		for (count, expected) in [(-1, 1), (100, 17)] {
			super::write_whole_match_settings(&mut r, &rules, &json!({"legendary_item":{"count":count}}));
			assert_eq!(r["WholeMatchLegendaryCount"], expected);
		}
	}

	#[test]
	fn switching_rules_clears_only_whole_match_overrides() {
		let file = std::env::temp_dir().join(format!("chaoslock-rules-{}.jsonc", crate::fsx::random_hex(8)));
		std::fs::write(&file, r#"{ "ShrinkScale": 0.65 }"#).unwrap();
		let mut mode = json!({
			"rules": ["hero_copy", "shrink"],
			"random": { "on": false, "interval": 90, "first": 120, "boost": 3 },
			"bonus": { "on": false, "duration": 180 },
			"match": { "warmup": 45, "lockHeroes": true, "intro": true },
			"params": {
				"hero_copy": { "hero": "hero_lash", "maxLevel": true, "cooldown": 0.5 },
				"shrink": { "scale": 0.32 },
				"plants_zombies": { "swap": true, "teams": [
					{ "slots": ["hero_haze", "", "hero_lash", ""], "cooldowns": [0.02, 0, 3, 0], "maxLevel": false },
					{ "slots": ["", "hero_necro", "", "hero_forge"], "cooldowns": [0, 10, 0, 700], "maxLevel": true }
				] }
			}
		});
		let write = |m: &serde_json::Value| {
			super::apply(&file, m, &Default::default()).unwrap();
			crate::jsonc::parse(&std::fs::read_to_string(&file).unwrap()).unwrap()
		};
		let copy = write(&mode);
		assert_eq!(copy["Rules"], mode["rules"]);
		assert_eq!(copy["HeroCopyHero"], "hero_lash");
		assert_eq!(copy["HeroCopyMaxLevel"], false);
		assert_eq!(copy["HeroCopyCooldowns"], json!([0.5, 0.5, 0.5, 0.0]));
		mode["params"]["hero_copy"] = json!({ "hero": "", "slots": ["", "", "hero_bebop", ""], "cooldown": 2 });
		assert_eq!(write(&mode)["HeroCopyCooldowns"], json!([0.0, 0.0, 2.0, 0.0]));
		mode["params"]["hero_copy"]["cooldowns"] = json!([0.01, 0, 3.5, 720]);
		assert_eq!(write(&mode)["HeroCopyCooldowns"], json!([0.1, 0.0, 3.5, 600.0]));
		assert_eq!(copy["WholeMatchShrinkScale"], 0.32);
		mode["params"]["shrink"]["scale"] = json!(1.5);
		let grown = write(&mode);
		assert_eq!(grown["WholeMatchShrinkScale"], 1.5);
		assert_eq!(grown["ShrinkScale"], 0.65);
		mode["params"]["shrink"]["scale"] = json!(8.0);
		assert_eq!(write(&mode)["WholeMatchShrinkScale"], 3.0);
		assert_eq!(copy["SwapTeamKits"], false);
		assert!(copy["TeamKits"].is_null());

		mode["rules"] = json!(["plants_zombies"]);
		let split = write(&mode);
		assert_eq!(split["HeroCopyMaxLevel"], false);
		assert_eq!(split["HeroCopyCooldownSeconds"], 0.0);
		assert_eq!(split["WholeMatchShrinkScale"], 0.0);
		assert_eq!(split["ShrinkScale"], 0.65);
		assert_eq!(split["SwapTeamKits"], false);
		assert_eq!(split["HeroCopyCooldowns"], json!([0.0, 0.0, 0.0, 0.0]));
		assert_eq!(split["TeamKits"], json!([
			{ "Slots": ["hero_haze", "", "hero_lash", ""], "Cooldowns": [0.1, 0.0, 3.0, 0.0] },
			{ "Slots": ["", "hero_necro", "", "hero_forge"], "Cooldowns": [0.0, 10.0, 0.0, 600.0] }
		]));

		mode["params"] = json!({ "plants_zombies": { "zombie": 7, "turret": 0.25, "wall": 3 } });
		let legacy = write(&mode);
		assert_eq!(legacy["PvzZombieCooldownSeconds"], 7);
		assert_eq!(legacy["PvzTurretCooldownSeconds"], 0.25);
		assert_eq!(legacy["PvzPlantCooldownSeconds"], 3);
		assert!(legacy["TeamKits"].is_null());
		assert_eq!(legacy["SwapTeamKits"], false);
		mode["rules"] = json!(["hero_copy", "shrink"]);
		let defaults = write(&mode);
		std::fs::remove_file(&file).unwrap();
		assert_eq!(defaults["HeroCopyHero"], "");
		assert_eq!(defaults["HeroCopySlots"], json!(["", "", "", ""]));
		assert_eq!(defaults["HeroCopyMaxLevel"], false);
		assert_eq!(defaults["HeroCopyCooldownSeconds"], 0.0);
		assert_eq!(defaults["WholeMatchShrinkScale"], 0.5);
	}

	#[test]
	fn incomplete_team_kits_fall_back_as_a_pair() {
		let kit = json!({ "slots": ["", "", "", "hero_lash"], "cooldowns": [0, 0, 0, 2], "maxLevel": true });
		assert!(super::team_kits(&json!([kit])).is_none());
		let mut bad = kit.clone();
		bad["slots"][0] = json!("unknown");
		assert!(super::team_kits(&json!([kit, bad])).is_none());
		bad = kit.clone();
		bad["cooldowns"] = json!([1, 2, 3]);
		assert!(super::team_kits(&json!([bad, kit])).is_none());
	}

	#[test]
	fn giants_tiny_values_go_over_the_config() {
		let file = std::env::temp_dir().join(format!("chaoslock-modes-{}.jsonc", crate::fsx::random_hex(8)));
		std::fs::write(&file, r#"{ "GiantValues": { "BuffBulletResist": 45, "Other": 2 }, "HeroCopySlots": [], "StealthAmbush": false, "StealthItemPassives": false, "SinnersRemoveOnEnd": true, "WarningSeconds": 10 }"#).unwrap();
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
		super::apply(&file, &mode, &Default::default()).unwrap();
		let written = crate::jsonc::parse(&std::fs::read_to_string(&file).unwrap()).unwrap();
		std::fs::remove_file(&file).unwrap();
		assert_eq!(written["GiantValues"], json!({ "BuffBulletResist": 60, "Other": 2 }));
		assert_eq!(written["HeroCopySlots"], json!(["", "hero_lash", "", ""]));
		assert_eq!(written["StealthRevealSeconds"], json!(2));
		for key in ["StealthAmbush", "StealthItemPassives", "SinnersRemoveOnEnd", "WarningSeconds"] {
			assert!(written.get(key).is_none());
		}
		assert_eq!(written["ItemEffects"], json!([
			{ "Item": "upgrade_colossus", "Give": false, "Enhanced": false, "Corrupted": false, "Passive": "", "Stats": {}, "Modifier": "upgrade_colossus/modifier_colossus_active", "Team": 3, "Values": { "BuffBulletResist": 50, "SlowPercent": 0.0 } },
			{ "Item": "upgrade_fleetfoot_boots", "Give": false, "Enhanced": false, "Corrupted": false, "Passive": "", "Stats": {}, "Modifier": "upgrade_fleetfoot_boots/modifier_fleetfoot_boots", "Team": 0, "Values": { "ActiveBonusMoveSpeed": 118.11 } },
			{ "Item": "upgrade_glass_cannon", "Give": true, "Enhanced": false, "Corrupted": true, "Passive": "", "Stats": {}, "Modifier": "", "Team": 2, "Values": {} },
			{ "Item": "upgrade_sprint_booster", "Give": true, "Enhanced": false, "Corrupted": false, "Passive": "upgrade_sprint_booster/modifier_intrinsic_base", "Stats": { "BonusSprintSpeed": 118.11, "StaminaRecoveryPercent": 0.0 }, "Modifier": "", "Team": 0, "Values": {} },
		]));
		assert_eq!(written["TinyValues"], json!({ "BonusMoveSpeed": 354.33 }));
		assert_eq!(written["QuickStates"], json!(true));
	}
	#[test]
	fn broker_weights_follow_the_selected_mode() {
		let mut mode = json!({"match":{}, "brawl":{"Hands":4,"BrokerWeights":{"upgrade_snow_day":50}}});
		assert_eq!(super::pack_options(&mode), None);
		mode["match"]["BrokerWeights"] = json!({"upgrade_secret_santa":200});
		assert!(super::brawl(&mode).is_none());
		assert_eq!(super::pack_options(&mode), Some(json!({"Standard":true,"BrokerWeights":{"upgrade_secret_santa":200}})));
		mode["base"] = json!("streetBrawl");
		assert_eq!(super::pack_options(&mode), Some(mode["brawl"].clone()));
		mode["brawl"]["ChristmasMode"] = json!(false);
		assert_eq!(super::pack_options(&mode), Some(json!({"Hands":4})));
		assert!(!super::christmas(&mode));
		mode["base"] = json!("standard");
		assert!(super::christmas(&mode));
		mode["match"]["ChristmasMode"] = json!(false);
		assert_eq!(super::pack_options(&mode), None);
		assert_eq!(mode["match"]["BrokerWeights"]["upgrade_secret_santa"], 200);
		mode["match"] = json!({"ChristmasMode":true});
		assert!(super::christmas(&mode));
		assert_eq!(super::pack_options(&mode), None);
	}

}
