//! Fetches the two things a Deadworks server needs besides the game: Deadworks and a .NET 10
//! runtime (the Windows one: the server runs under Wine). Blocking; run off the async threads.

use crate::log;
use sha2::{Digest, Sha512};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::time::Duration;

const DEADWORKS_REPO: &str = "https://github.com/Deadworks-net/deadworks";
const DOTNET_METADATA: &str = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json";
const COMPLETE: &str = ".complete";

pub(crate) fn agent() -> ureq::Agent {
	let b = ureq::AgentBuilder::new()
		.timeout_connect(Duration::from_secs(20))
		// A download with no bytes for this long fails and is retried.
		.timeout_read(Duration::from_secs(30))
		.user_agent(concat!("chaoslock/", env!("CARGO_PKG_VERSION")));
	#[cfg(windows)]
	let b = match native_tls::TlsConnector::new() {
		Ok(tls) => b.tls_connector(std::sync::Arc::new(tls)),
		Err(_) => b,
	};
	b.build()
}

// 0.6.9 had the Christmas API, but exits before loading plugins on build 6965.
fn check_deadworks(tag: &str) -> Result<(), String> {
	let version = tag.trim_start_matches('v').split(['-', '+']).next().unwrap_or_default();
	let parts: Vec<_> = version.split('.').filter_map(|v| v.parse::<u32>().ok()).collect();
	if matches!(parts.as_slice(), [major, minor, patch] if (*major, *minor, *patch) < (0, 6, 10)) {
		return Err(format!("Deadworks {tag} 与当前 Deadlock 服务端不兼容，请联网更新到 v0.6.10 或更高版本"));
	}
	Ok(())
}

#[test]
fn deadworks_christmas_api() {
	assert!(check_deadworks("v0.6.8").is_err());
	assert!(check_deadworks("v0.6.9").is_err());
	assert!(check_deadworks("0.6.10").is_ok());
	assert!(check_deadworks("v0.7.0").is_ok());
}

/// The newest Deadworks release extracted under `cache`; returns (tag, folder). Offline, the
/// last one downloaded.
pub fn ensure_deadworks(cache: &Path) -> Result<(String, PathBuf), String> {
	log::status("获取 Deadworks 版本信息…");
	// The releases/latest redirect rather than the API: unauthenticated API calls are rate-limited.
	let latest = agent()
		.head(&format!("{DEADWORKS_REPO}/releases/latest"))
		.call()
		.map_err(|e| e.to_string())
		.and_then(|r| {
			let url = r.get_url().to_string();
			url.rsplit_once("/releases/tag/").map(|(_, t)| t.to_string()).ok_or_else(|| format!("意外的地址 {url}"))
		})
		.and_then(|t| if t.chars().all(|c| c.is_ascii_alphanumeric() || ".-_".contains(c)) { Ok(t) } else { Err(format!("意外的版本号 {t}")) });
	let tag = match latest {
		Ok(t) => t,
		Err(e) => {
			let installed = installed(cache).ok_or_else(|| format!("无法获取 Deadworks 最新版本：{e}"))?;
			let tag = installed.file_name().unwrap().to_string_lossy().to_string();
			check_deadworks(&tag)?;
			log::warn(format!("无法检查 Deadworks 更新（{e}），使用已下载的 {tag}"));
			return Ok((tag, installed));
		}
	};
	check_deadworks(&tag)?;
	let dir = cache.join(&tag);
	if !dir.join(COMPLETE).exists() {
		let url = format!("{DEADWORKS_REPO}/releases/download/{tag}/deadworks-{tag}.zip");
		let zip = download(&url, &cache.join(format!("{tag}.zip")), &format!("Deadworks {tag}"))?;
		extract(&zip, &dir)?;
		let _ = std::fs::remove_file(zip);
	}
	Ok((tag, dir))
}

/// The newest .NET 10 runtime for Windows extracted under `cache`; returns its folder (DOTNET_ROOT).
pub fn ensure_dotnet(cache: &Path) -> Result<PathBuf, String> {
	log::status("获取 .NET 版本信息…");
	let meta = agent()
		.get(DOTNET_METADATA)
		.call()
		.map_err(|e| e.to_string())
		.and_then(|r| r.into_string().map_err(|e| e.to_string()))
		.and_then(|t| serde_json::from_str::<serde_json::Value>(&t).map_err(|e| e.to_string()));
	let picked = meta.and_then(|m| {
		let version = m["latest-runtime"].as_str().ok_or_else(|| "没有 latest-runtime".to_string())?.to_string();
		let file = m["releases"]
			.as_array()
			.into_iter()
			.flatten()
			.map(|r| &r["runtime"])
			.find(|r| r["version"].as_str() == Some(&version))
			.and_then(|r| r["files"].as_array())
			.and_then(|fs| fs.iter().find(|f| f["name"] == "dotnet-runtime-win-x64.zip"))
			.ok_or_else(|| "没有 Windows 运行时下载".to_string())?;
		Ok::<_, String>((version, file["url"].as_str().unwrap_or("").to_string(), file["hash"].as_str().unwrap_or("").to_lowercase()))
	});
	let (version, url, sha512) = match picked {
		Ok(p) => p,
		Err(e) => {
			let installed = installed(cache).ok_or_else(|| format!("无法获取 .NET 运行时信息：{e}"))?;
			log::warn(format!("无法检查 .NET 更新（{e}），使用已下载的 {}", installed.file_name().unwrap().to_string_lossy()));
			return Ok(installed);
		}
	};
	let dir = cache.join(&version);
	if !dir.join(COMPLETE).exists() {
		let zip = download(&url, &cache.join(format!("dotnet-{version}.zip")), &format!(".NET 运行时 {version}"))?;
		let mut h = Sha512::new();
		let mut f = std::fs::File::open(&zip).map_err(|e| e.to_string())?;
		let mut buf = vec![0u8; 1 << 16];
		loop {
			let n = f.read(&mut buf).map_err(|e| e.to_string())?;
			if n == 0 {
				break;
			}
			h.update(&buf[..n]);
		}
		if crate::fsx::hex(&h.finalize()) != sha512 {
			let _ = std::fs::remove_file(&zip);
			return Err(".NET 运行时下载校验失败，请重试".into());
		}
		extract(&zip, &dir)?;
		let _ = std::fs::remove_file(zip);
	}
	Ok(dir)
}

/// The most recently completed install in a cache folder, for offline starts.
fn installed(cache: &Path) -> Option<PathBuf> {
	std::fs::read_dir(cache)
		.ok()?
		.filter_map(Result::ok)
		.map(|e| e.path())
		.filter(|p| p.join(COMPLETE).exists())
		.max_by_key(|p| p.metadata().and_then(|m| m.modified()).ok())
}

fn extract(zip: &Path, dir: &Path) -> Result<(), String> {
	if dir.exists() {
		std::fs::remove_dir_all(dir).map_err(|e| e.to_string())?;
	}
	let f = std::fs::File::open(zip).map_err(|e| e.to_string())?;
	let mut a = zip::ZipArchive::new(f).map_err(|e| format!("压缩包损坏：{e}"))?;
	a.extract(dir).map_err(|e| format!("解压失败：{e}"))?;
	std::fs::write(dir.join(COMPLETE), b"").map_err(|e| e.to_string())
}

fn download(url: &str, dest: &Path, label: &str) -> Result<PathBuf, String> {
	std::fs::create_dir_all(dest.parent().unwrap()).map_err(|e| e.to_string())?;
	let part = dest.with_extension("part");
	const ATTEMPTS: u32 = 4;
	for attempt in 1..=ATTEMPTS {
		match download_once(url, &part, label) {
			Ok(()) => {
				std::fs::rename(&part, dest).map_err(|e| e.to_string())?;
				log::status(format!("下载 {label}：完成"));
				return Ok(dest.to_path_buf());
			}
			Err(e) if attempt < ATTEMPTS => {
				log::warn(format!("下载 {label} 中断（{e}），{attempt}/{} 次重试", ATTEMPTS - 1));
				std::thread::sleep(Duration::from_secs(2 * attempt as u64));
			}
			Err(e) => return Err(format!("下载 {label} 失败：{e}")),
		}
	}
	unreachable!()
}

fn download_once(url: &str, part: &Path, label: &str) -> Result<(), String> {
	let resp = agent().get(url).call().map_err(|e| e.to_string())?;
	let total: u64 = resp.header("content-length").and_then(|v| v.parse().ok()).unwrap_or(0);
	let mut src = resp.into_reader();
	let mut dst = std::fs::File::create(part).map_err(|e| e.to_string())?;
	let mut buf = vec![0u8; 1 << 16];
	let (mut done, mut last) = (0u64, std::time::Instant::now());
	loop {
		let n = src.read(&mut buf).map_err(|e| e.to_string())?;
		if n == 0 {
			break;
		}
		dst.write_all(&buf[..n]).map_err(|e| e.to_string())?;
		done += n as u64;
		if last.elapsed() > Duration::from_millis(200) {
			last = std::time::Instant::now();
			log::status(if total > 0 { format!("下载 {label}：{} / {}", log::size(done), log::size(total)) } else { format!("下载 {label}：{}", log::size(done)) });
		}
	}
	if total > 0 && done < total {
		return Err(format!("只收到 {} / {}", log::size(done), log::size(total)));
	}
	Ok(())
}
