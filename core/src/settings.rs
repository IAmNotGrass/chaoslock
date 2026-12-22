//! What the host chose; kept in settings.json in the data folder. Same file as the Windows app's.

use serde::{Deserialize, Serialize};
use std::path::Path;

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Settings {
	pub name: String,
	/// The game server's password (sv_password), not the panel's.
	pub password: String,
	pub map: String,
	pub port: u16,
	pub max_players: u32,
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
			name: "Chaoslock".into(),
			password: String::new(),
			map: "dl_midtown".into(),
			port: 27015,
			max_players: 12,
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
		let Ok(text) = std::fs::read_to_string(file) else { return Settings::default() };
		match serde_json::from_str::<Settings>(&text) {
			Ok(mut s) => {
				if !crate::network::valid_region(&s.relay) { s.relay.clear(); }
				if s.name == "Deadlock 混沌服务器" { s.name = "Chaoslock".into(); }
				s
			}
			Err(e) => {
				crate::log::warn(format!("settings.json 读取失败（{e}），使用默认设置"));
				Settings::default()
			}
		}
	}

	pub fn save(&self, file: &Path) -> std::io::Result<()> {
		crate::fsx::write_atomic(file, serde_json::to_string_pretty(self).unwrap().as_bytes())
	}
}

/// Safe inside a quoted cfg value.
pub fn cfg_safe(s: &str) -> bool {
	!s.contains(['"', '\n', '\r'])
}
