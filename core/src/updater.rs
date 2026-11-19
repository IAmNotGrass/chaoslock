//! Plugin updates from the configured server. Windows app releases are distributed on GitHub.

use crate::log;
use serde::Deserialize;
use sha2::{Digest, Sha256};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::time::Duration;

#[derive(Deserialize, Clone)]
pub struct FileEntry {
	pub file: String,
	pub sha256: String,
}

#[derive(Deserialize, Clone)]
pub struct Manifest {
	pub version: String,
	pub plugin: Option<FileEntry>,
}

pub const CURRENT: &str = env!("CARGO_PKG_VERSION");

fn version(s: &str) -> Option<(u32, u32, u32)> {
	let mut p = s.trim().split('.').map(|x| x.parse::<u32>().ok());
	Some((p.next()??, p.next().flatten().unwrap_or(0), p.next().flatten().unwrap_or(0)))
}

use crate::downloads::agent;

fn join(base: &str, file: &str) -> String {
	if base.ends_with('/') { format!("{base}{file}") } else { format!("{base}/{file}") }
}

pub struct Updater {
	dir: PathBuf,
}

impl Updater {
	pub fn new(data: &Path) -> Updater {
		Updater { dir: data.join("updates") }
	}

	fn cached_plugin(&self) -> PathBuf {
		self.dir.join("Chaoslock.dll")
	}
	fn cached_version(&self) -> PathBuf {
		self.dir.join("plugin.version")
	}

	pub fn fetch_manifest(url: &str) -> Result<Manifest, String> {
		let r = agent().get(&join(url, "latest.json")).timeout(Duration::from_secs(20)).call().map_err(|e| e.to_string())?;
		serde_json::from_str(&r.into_string().map_err(|e| e.to_string())?).map_err(|e| format!("latest.json 格式不对：{e}"))
	}

	/// The plugin to install: the cached update when it's at least as new as the one built in.
	pub fn plugin_to_install(&self) -> Option<PathBuf> {
		let v = std::fs::read_to_string(self.cached_version()).ok()?;
		(self.cached_plugin().is_file() && version(&v)? >= version(CURRENT)?).then(|| self.cached_plugin())
	}

	/// The plugin version a server started now gets.
	pub fn plugin_version(&self) -> String {
		match self.plugin_to_install() {
			Some(_) => std::fs::read_to_string(self.cached_version()).map(|v| v.trim().to_string()).unwrap_or_else(|_| CURRENT.into()),
			None => CURRENT.into(),
		}
	}

	/// Fetches the manifest's plugin into the cache if it differs from the cached one; true when it did.
	pub fn update_plugin_cache(&self, url: &str, m: &Manifest) -> Result<bool, String> {
		let Some(p) = &m.plugin else { return Ok(false) };
		std::fs::create_dir_all(&self.dir).map_err(|e| e.to_string())?;
		if sha256_of(&self.cached_plugin()).is_some_and(|h| h.eq_ignore_ascii_case(&p.sha256)) {
			let _ = std::fs::write(self.cached_version(), &m.version);
			return Ok(false);
		}
		download(url, p, &self.cached_plugin())?;
		std::fs::write(self.cached_version(), &m.version).map_err(|e| e.to_string())?;
		Ok(true)
	}

	/// Puts the cached plugin into `plugin_dir` if it differs; true when it did.
	pub fn deploy_cached_plugin(&self, plugin_dir: &Path) -> bool {
		let Some(cached) = self.plugin_to_install() else { return false };
		let target = plugin_dir.join("Chaoslock.dll");
		if sha256_of(&target).is_some() && sha256_of(&target) == sha256_of(&cached) {
			return false;
		}
		crate::fsx::put_copy(&cached, &target).is_ok()
	}

}

fn sha256_of(file: &Path) -> Option<String> {
	let mut f = std::fs::File::open(file).ok()?;
	let mut h = Sha256::new();
	let mut buf = vec![0u8; 1 << 16];
	loop {
		let n = f.read(&mut buf).ok()?;
		if n == 0 {
			break;
		}
		h.update(&buf[..n]);
	}
	Some(crate::fsx::hex(&h.finalize()))
}

/// Downloads `entry` to `dest`, checking its hash. The partial file is named after the hash and
/// kept when every attempt fails, so the next check carries on from there.
fn download(url: &str, entry: &FileEntry, dest: &Path) -> Result<(), String> {
	let tag: String = entry.sha256.chars().take(12).collect();
	let part = PathBuf::from(format!("{}.{tag}.download", dest.display()));
	let src = join(url, &entry.file);
	const ATTEMPTS: u32 = 4;
	for attempt in 1..=ATTEMPTS {
		match download_once(&src, &part, &entry.file) {
			Ok(()) => break,
			Err(e) if attempt < ATTEMPTS => {
				log::status(format!("下载 {} 中断（{e}），{attempt}/{} 次重试", entry.file, ATTEMPTS - 1));
				std::thread::sleep(Duration::from_secs(2 * attempt as u64));
			}
			Err(e) => return Err(e),
		}
	}
	if !sha256_of(&part).is_some_and(|h| h.eq_ignore_ascii_case(&entry.sha256)) {
		let _ = std::fs::remove_file(&part);
		return Err(format!("{} 校验失败（下载不完整或文件被改过）", entry.file));
	}
	std::fs::rename(&part, dest).map_err(|e| e.to_string())?;
	log::status(format!("下载 {}：完成", entry.file));
	Ok(())
}

/// Appends to `part`, resuming with a Range request when the server allows it.
fn download_once(url: &str, part: &Path, label: &str) -> Result<(), String> {
	let have = part.metadata().map(|m| m.len()).unwrap_or(0);
	let mut req = agent().get(url);
	if have > 0 {
		req = req.set("Range", &format!("bytes={have}-"));
	}
	let resp = match req.call() {
		Ok(r) => r,
		Err(ureq::Error::Status(416, _)) => {
			let _ = std::fs::remove_file(part); // already complete or stale; start over
			return Err("断点无效，重新下载".into());
		}
		Err(e) => return Err(e.to_string()),
	};
	let resumed = have > 0 && resp.status() == 206;
	let have = if resumed { have } else { 0 };
	let total = resp.header("content-length").and_then(|v| v.parse::<u64>().ok()).map(|l| l + have).unwrap_or(0);
	let mut f = std::fs::OpenOptions::new().create(true).append(resumed).write(true).truncate(!resumed).open(part).map_err(|e| e.to_string())?;
	let mut src = resp.into_reader();
	let mut buf = vec![0u8; 1 << 16];
	let (mut done, mut last) = (have, std::time::Instant::now());
	loop {
		let n = src.read(&mut buf).map_err(|e| e.to_string())?;
		if n == 0 {
			break;
		}
		f.write_all(&buf[..n]).map_err(|e| e.to_string())?;
		done += n as u64;
		if last.elapsed() > Duration::from_millis(300) {
			last = std::time::Instant::now();
			log::status(if total > 0 { format!("下载更新 {label}：{} / {}", log::size(done), log::size(total)) } else { format!("下载更新 {label}：{}", log::size(done)) });
		}
	}
	if total > 0 && done < total {
		return Err(format!("只收到 {} / {}", log::size(done), log::size(total)));
	}
	Ok(())
}
