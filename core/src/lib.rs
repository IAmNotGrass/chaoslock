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
#[cfg(unix)]
mod rcon;
mod settings;
mod steam;
pub mod updater;
mod vdf;
pub mod web;
#[cfg(windows)]
pub mod win;

use std::path::PathBuf;

/// Settings, modes and updates: %LOCALAPPDATA%\Chaoslock on Windows (where the C# app kept them
/// too), ~/.local/share/chaoslock elsewhere. CHAOSLOCK_DATA overrides.
pub fn default_data_dir() -> PathBuf {
	if let Some(d) = std::env::var_os("CHAOSLOCK_DATA") {
		return d.into();
	}
	#[cfg(windows)]
	if let Some(d) = std::env::var_os("LOCALAPPDATA") {
		return PathBuf::from(d).join("Chaoslock");
	}
	if let Some(d) = std::env::var_os("XDG_DATA_HOME") {
		return PathBuf::from(d).join("chaoslock");
	}
	std::env::var_os("HOME").map(PathBuf::from).unwrap_or_default().join(".local/share/chaoslock")
}
