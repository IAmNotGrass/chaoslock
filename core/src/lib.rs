//! Chaoslock's program: hosts a Deadworks server with the Chaoslock plugin and serves the UI
//! (ChaoslockServer/ui) over HTTP + WebSocket. Shown in a browser (main.rs, headless) or in a
//! window of its own (desktop.rs, the Windows app).

pub mod app;
pub mod auth;
mod downloads;
mod fsx;
mod gameinfo;
pub mod host;
mod images;
mod jsonc;
pub mod log;
mod modes;
mod network;
#[cfg(unix)]
mod rcon;
mod replays;
mod settings;
mod steam;
mod vdf;
pub mod web;
#[cfg(windows)]
pub mod win;

use std::path::PathBuf;

/// This build's version. New versions are released on GitHub only.
pub const VERSION: &str = env!("CARGO_PKG_VERSION");

/// Settings, modes and replays: %LOCALAPPDATA%\Chaoslock on Windows (where the C# app kept them
/// too), ~/.local/share/chaoslock elsewhere. CHAOSLOCK_DATA overrides.
pub fn default_data_dir() -> PathBuf {
	if let Some(d) = std::env::var_os("CHAOSLOCK_DATA") {
		return d.into();
	}
	#[cfg(windows)]
	if let Some(d) = std::env::var_os("LOCALAPPDATA") {
		return windows_data_dir(&PathBuf::from(d));
	}
	if let Some(d) = std::env::var_os("XDG_DATA_HOME") {
		return PathBuf::from(d).join("chaoslock");
	}
	std::env::var_os("HOME").map(PathBuf::from).unwrap_or_default().join(".local/share/chaoslock")
}

/// Keep settings and the game mirror from installs that predate the Chaoslock rename.
#[cfg(windows)]
pub(crate) fn windows_data_dir(parent: &std::path::Path) -> PathBuf {
	let new = parent.join("Chaoslock");
	let old = parent.join("DeadlockChaos");
	if new.exists() || !old.is_dir() {
		return new;
	}
	if std::fs::rename(&old, &new).is_ok() || new.is_dir() { new } else { old }
}
