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

/// Keep the returned file open for the entire lifetime of the owner. Never unlink
/// the lock file: on Unix an already-open inode would stay locked independently.
pub fn lock_directory(root: &std::path::Path, name: &str) -> Result<std::fs::File, String> {
	std::fs::create_dir_all(root).map_err(|e| format!("无法创建 {}：{e}", root.display()))?;
	let file = std::fs::OpenOptions::new().read(true).write(true).create(true).truncate(false)
		.open(root.join(name)).map_err(|e| format!("无法锁定 {}：{e}", root.display()))?;
	file.try_lock().map_err(|e| match e {
		std::fs::TryLockError::WouldBlock => format!("另一个 Chaoslock 正在使用 {}，请返回已打开的窗口。", root.display()),
		std::fs::TryLockError::Error(e) => format!("无法锁定 {}：{e}", root.display()),
	})?;
	Ok(file)
}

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
