//! Where Steam and Deadlock are, and who last signed in to Steam here.

use std::path::{Path, PathBuf};

const DEADLOCK_APP_ID: &str = "1422450";

pub fn is_deadlock_dir(dir: &Path) -> bool {
	dir.join("game/citadel/gameinfo.gi").is_file() && dir.join("game/bin/win64").is_dir()
}

/// The Steam client's folder on this machine, if it has one.
pub fn steam_path() -> Option<PathBuf> {
	#[cfg(windows)]
	{
		crate::win::registry_string(true, r"Software\Valve\Steam", "SteamPath")
			.or_else(|| crate::win::registry_string(false, r"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"))
			.map(PathBuf::from)
			.filter(|p| p.is_dir())
	}
	#[cfg(not(windows))]
	{
		let home = PathBuf::from(std::env::var_os("HOME")?);
		[".local/share/Steam", ".steam/steam"].iter().map(|p| home.join(p)).find(|p| p.join("steamapps").is_dir())
	}
}

/// The Deadlock install in any of Steam's libraries (the folder holding game/).
pub fn find_deadlock() -> Option<PathBuf> {
	let steam = steam_path()?;
	let mut libraries = vec![steam.clone()];
	if let Ok(text) = std::fs::read_to_string(steam.join("steamapps/libraryfolders.vdf")) {
		if let Some(root) = crate::vdf::parse(&text).child("libraryfolders") {
			libraries.extend(root.entries().filter_map(|(_, lib)| lib.value("path")).map(PathBuf::from));
		}
	}
	libraries.dedup();
	libraries.into_iter().find_map(|lib| {
		let steamapps = lib.join("steamapps");
		let install_dir = std::fs::read_to_string(steamapps.join(format!("appmanifest_{DEADLOCK_APP_ID}.acf")))
			.ok()
			.and_then(|t| crate::vdf::parse(&t).child("AppState").and_then(|a| a.value("installdir")).map(str::to_string))
			.unwrap_or_else(|| "Deadlock".into());
		let dir = steamapps.join("common").join(install_dir);
		is_deadlock_dir(&dir).then_some(dir)
	})
}

/// The account last signed in to Steam here: (SteamID64, persona name).
pub fn last_user() -> Option<(String, String)> {
	let text = std::fs::read_to_string(steam_path()?.join("config/loginusers.vdf")).ok()?;
	let root = crate::vdf::parse(&text);
	let users = root.child("users")?;
	let pick = users.entries().find(|(_, u)| u.value("MostRecent") == Some("1")).or_else(|| users.entries().next())?;
	Some((pick.0.to_string(), pick.1.value("PersonaName").unwrap_or("host").to_string()))
}
