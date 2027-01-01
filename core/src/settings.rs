//! What the host chose; kept in settings.json in the data folder. Same file as the Windows app's.

use serde::{Deserialize, Serialize};
use std::path::Path;

#[derive(Clone, Copy, Default, Serialize, Deserialize, PartialEq, Debug)]
#[serde(rename_all = "lowercase")]
pub enum BotLevel {
	Easy,
	#[default]
	Medium,
	Hard,
}

#[derive(Clone, Default, Serialize, Deserialize)]
#[serde(default)]
pub struct BotSetup {
	pub amber: u8,
	pub sapphire: u8,
	pub difficulty: BotLevel,
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Settings {
	#[serde(skip)]
	pub read_error: bool,
	pub name: String,
	/// The game server's password (sv_password), not the panel's.
	pub password: String,
	pub map: String,
	pub port: u16,
	pub max_players: u32,
	pub bots: BotSetup,
	pub brawl_bots: BotSetup,
	/// true: players connect through Steam's relay. false: direct IP, needs the UDP port open.
	pub sdr: bool,
	/// Empty lets Steam pick its own relay. Only allow listed POP codes into the console.
	pub relay: String,
	/// Deadlock folder (the one holding game/), e.g. where SteamCMD installed it.
	pub deadlock_dir: Option<String>,
	/// Shows the 高级 page (log console, event tests, tools, files).
	pub dev_mode: bool,
	/// The wine binary, when it isn't the one on PATH.
	pub wine: Option<String>,
	/// Every match recorded as a SourceTV demo (see replays.rs).
	pub record: bool,
	/// Days a recording is kept; 0 keeps them.
	pub replay_days: u32,
}

impl Default for Settings {
	fn default() -> Self {
		Settings {
			read_error: false,
			name: "Chaoslock".into(),
			password: String::new(),
			map: "dl_midtown".into(),
			port: 27015,
			max_players: 12,
			bots: BotSetup::default(),
			brawl_bots: BotSetup::default(),
			sdr: true,
			relay: String::new(),
			deadlock_dir: None,
			dev_mode: false,
			wine: None,
			record: true,
			replay_days: 3,
		}
	}
}

impl Settings {
	pub fn load(file: &Path) -> Settings {
		let parsed = match std::fs::read_to_string(file) {
			Ok(text) if text.trim_start().starts_with('{') => serde_json::from_str::<Settings>(&text).map_err(|e| e.to_string()),
			Ok(_) => Err("设置格式无效".into()),
			Err(e) if e.kind() == std::io::ErrorKind::NotFound && file.symlink_metadata().is_err() => return Settings::default(),
			Err(e) => Err(e.to_string()),
		};
		match parsed {
			Ok(mut s) => {
				if !crate::network::valid_region(&s.relay) { s.relay.clear(); }
				if s.name == "Deadlock 混沌服务器" { s.name = "Chaoslock".into(); }
				s
			}
			Err(e) => {
				crate::log::warn(format!("settings.json 读取失败（{e}），已暂停清理录像和写入设置"));
				Settings { read_error: true, replay_days: 0, ..Settings::default() }
			}
		}
	}

	/// Never delete on the strength of an implicit default or a stale in-memory policy.
	pub fn retention_confirmed(&self, file: &Path) -> bool {
		if self.read_error || !(1..=365).contains(&self.replay_days) { return false; }
		let Ok(text) = std::fs::read_to_string(file) else { return false };
		let Ok(value) = serde_json::from_str::<serde_json::Value>(&text) else { return false };
		value["replayDays"] == self.replay_days && serde_json::from_str::<Settings>(&text).is_ok()
	}

	pub fn save(&self, file: &Path) -> std::io::Result<()> {
		if self.read_error { return Err(std::io::Error::other("请修复 settings.json 后重启，当前设置只读")); }
		crate::fsx::write_atomic(file, serde_json::to_string_pretty(self).unwrap().as_bytes())
	}
}

/// Safe inside a quoted cfg value.
pub fn cfg_safe(s: &str) -> bool {
	!s.contains(['"', '\n', '\r'])
}

#[cfg(test)]
mod tests {
	use super::*;
	#[test]
	fn invalid_settings_protect_recordings_and_original_file() {
		let dir = std::env::temp_dir().join(crate::fsx::random_hex(10));
		std::fs::create_dir(&dir).unwrap();
		let file = dir.join("settings.json");
		let demo = dir.join("five-days.dem");
		std::fs::File::create(&demo).unwrap().set_modified(std::time::SystemTime::now()
			- std::time::Duration::from_secs(5 * 86400)).unwrap();
		assert_eq!(Settings::load(&file).replay_days, 3);
		let default = Settings::default();
		assert!(!default.retention_confirmed(&file));
		default.save(&file).unwrap();
		assert!(default.retention_confirmed(&file));
		for broken in [r#"{"replayDays":0,"port":"27015"}"#, "{", "[]"] {
			std::fs::write(&file, broken).unwrap();
			let s = Settings::load(&file);
			assert!(s.read_error);
			assert!(!default.retention_confirmed(&file));
			crate::replays::tidy(&dir, s.replay_days);
			assert!(demo.exists() && s.save(&file).is_err());
			assert_eq!(std::fs::read_to_string(&file).unwrap(), broken);
		}
		std::fs::remove_dir_all(dir).unwrap();
	}
}
