//! The server's match recordings: SourceTV demos the game writes itself (tv_citadel_auto_record)
//! into the server's game/citadel/replays, one per match, named like
//! "auto-20261120-2031-dl_midtown-Chaoslock.dem". Kept as many days as the host chose.

use serde::Serialize;
use std::io::{Read, Seek, SeekFrom};
use std::path::{Path, PathBuf};
use std::time::{Duration, SystemTime};

#[derive(Serialize, PartialEq)]
pub struct Replay {
	pub name: String,
	pub size: u64,
	/// Unix seconds of the last write.
	pub modified: u64,
	/// Length, once the recording is finished (the game writes it at the end).
	pub seconds: Option<f32>,
}

pub fn dir(server: &Path) -> PathBuf {
	server.join("game/citadel/replays")
}

/// A bare file name of a demo: nothing that reaches outside the folder.
pub fn valid_name(name: &str) -> bool {
	name.ends_with(".dem") && !name.starts_with('.') && !name.contains(['/', '\\', ':', '\0'])
}

/// Only cache finished demos. A still-open recording may acquire its footer later.
#[derive(Default)]
pub struct Index {
	completed: std::collections::HashMap<PathBuf, (u64, SystemTime, f32)>,
}

impl Index {
	/// Newest first.
	pub fn list(&mut self, dir: &Path) -> Vec<Replay> {
		let mut next = std::collections::HashMap::new();
		let Ok(rd) = std::fs::read_dir(dir) else { return vec![] };
		let mut out: Vec<Replay> = rd
			.flatten()
			.filter_map(|e| {
				let name = e.file_name().into_string().ok().filter(|n| valid_name(n))?;
				let meta = e.metadata().ok().filter(|m| m.is_file())?;
				let time = meta.modified().ok()?;
				let modified = time.duration_since(SystemTime::UNIX_EPOCH).ok()?.as_secs();
				let size = meta.len();
				let path = e.path();
				let seconds = self.completed.get(&path)
					.filter(|(n, t, _)| *n == size && *t == time)
					.map(|(_, _, seconds)| *seconds)
					.or_else(|| playback_time(&path));
				if let Some(seconds) = seconds { next.insert(path, (size, time, seconds)); }
				Some(Replay { seconds, name, size, modified })
			})
			.collect();
		self.completed = next;
		out.sort_by(|a, b| b.modified.cmp(&a.modified).then_with(|| b.name.cmp(&a.name)));
		out
	}
}

/// Removes demos older than `days` (0: none).
pub fn tidy(dir: &Path, days: u32) {
	let Ok(rd) = std::fs::read_dir(dir) else { return };
	if days == 0 {
		return;
	}
	let Some(cutoff) = SystemTime::now().checked_sub(Duration::from_secs(u64::from(days) * 86400)) else { return };
	for e in rd.flatten() {
		let name = e.file_name().to_string_lossy().into_owned();
		let old = e.metadata().ok().and_then(|m| m.modified().ok()).is_some_and(|t| t < cutoff);
		if valid_name(&name) && old && std::fs::remove_file(e.path()).is_ok() {
			crate::log::info(format!("已删除 {days} 天前的录像：{name}"));
		}
	}
}

/// The length in the demo's file info, which the game writes when the recording ends. A Source 2
/// demo starts with "PBDEMS2\0" and the offset of that record; it's 0 until then.
fn playback_time(file: &Path) -> Option<f32> {
	let mut f = std::fs::File::open(file).ok()?;
	let mut head = [0u8; 12];
	f.read_exact(&mut head).ok()?;
	if &head[..8] != b"PBDEMS2\0" {
		return None;
	}
	let at = u32::from_le_bytes(head[8..12].try_into().unwrap()) as u64;
	if at == 0 {
		return None;
	}
	f.seek(SeekFrom::Start(at)).ok()?;
	let mut rec = Vec::new();
	f.take(4096).read_to_end(&mut rec).ok()?;
	file_info_seconds(&rec)
}

/// From a DEM_FileInfo record: command, tick, size (varints), then CDemoFileInfo, whose field 1
/// is playback_time (a float).
fn file_info_seconds(rec: &[u8]) -> Option<f32> {
	let mut p = 0;
	let cmd = varint(rec, &mut p)?;
	if cmd & !64 != 2 || cmd & 64 != 0 {
		return None; // not DEM_FileInfo, or compressed (the game doesn't compress this one)
	}
	varint(rec, &mut p)?;
	let size = varint(rec, &mut p)? as usize;
	let msg = rec.get(p..p + size)?;
	let mut q = 0;
	while q < msg.len() {
		let key = varint(msg, &mut q)?;
		match (key >> 3, key & 7) {
			(1, 5) => return Some(f32::from_le_bytes(msg.get(q..q + 4)?.try_into().ok()?)),
			(_, 0) => { varint(msg, &mut q)?; }
			(_, 1) => q += 8,
			(_, 5) => q += 4,
			(_, 2) => { let n = varint(msg, &mut q)? as usize; q += n; }
			_ => return None,
		}
	}
	None
}

fn varint(b: &[u8], p: &mut usize) -> Option<u64> {
	let mut v = 0u64;
	for shift in (0..64).step_by(7) {
		let byte = *b.get(*p)?;
		*p += 1;
		v |= u64::from(byte & 0x7f) << shift;
		if byte & 0x80 == 0 {
			return Some(v);
		}
	}
	None
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn reads_the_length() {
		// The file info records of two demos the game recorded (81.6 s and 42 s).
		let a = [0x02, 0xe7, 0x28, 0x0b, 0x0d, 0x00, 0x38, 0xa3, 0x42, 0x10, 0xe7, 0x28, 0x18, 0xcd, 0x0d];
		let b = [0x02, 0x80, 0x15, 0x0b, 0x0d, 0x00, 0x00, 0x28, 0x42, 0x10, 0x80, 0x15, 0x18, 0x80, 0x07];
		assert!((file_info_seconds(&a).unwrap() - 81.6).abs() < 0.01);
		assert_eq!(file_info_seconds(&b), Some(42.0));
		assert_eq!(file_info_seconds(&[0x07, 0x00, 0x00]), None);
	}

	#[test]
	fn names() {
		assert!(valid_name("auto-20261120-2031-dl_midtown-Chaoslock.dem"));
		for bad in ["../x.dem", "a/b.dem", "a\\b.dem", "x.txt", ".dem", "C:x.dem"] {
			assert!(!valid_name(bad), "{bad}");
		}
	}

	#[test]
	fn lists_and_tidies() {
		let d = std::env::temp_dir().join(format!("chaoslock-replays-{}", crate::fsx::random_hex(8)));
		std::fs::create_dir_all(&d).unwrap();
		let mut demo = b"PBDEMS2\0".to_vec();
		demo.extend(12u32.to_le_bytes());
		demo.extend([0x02, 0x80, 0x15, 0x0b, 0x0d, 0x00, 0x00, 0x28, 0x42, 0x10, 0x80, 0x15, 0x18, 0x80, 0x07]);
		std::fs::write(d.join("new.dem"), &demo).unwrap();
		std::fs::write(d.join("recording.dem"), b"PBDEMS2\0\0\0\0\0").unwrap();
		std::fs::write(d.join("notes.txt"), b"x").unwrap();
		let old = d.join("old.dem");
		std::fs::write(&old, b"x").unwrap();
		std::fs::File::options().write(true).open(&old).unwrap()
			.set_modified(SystemTime::now() - Duration::from_secs(3 * 86400 + 60)).unwrap();
		tidy(&d, 0);
		assert!(old.exists());
		tidy(&d, 3);
		assert!(!old.exists() && d.join("notes.txt").exists());
		let mut index = Index::default();
		let l = index.list(&d);
		assert_eq!(l.len(), 2);
		let new = l.iter().find(|r| r.name == "new.dem").unwrap();
		assert_eq!(new.seconds, Some(42.0));
		assert_eq!(l.iter().find(|r| r.name == "recording.dem").unwrap().seconds, None);
		assert_eq!(index.completed.len(), 1);
		assert_eq!(index.list(&d).len(), 2);
		std::fs::write(d.join("recording.dem"), &demo).unwrap();
		std::fs::remove_file(d.join("new.dem")).unwrap();
		let latest = index.list(&d);
		assert_eq!(latest.len(), 1);
		assert_eq!(latest[0].seconds, Some(42.0));
		assert_eq!(index.completed.len(), 1);
		std::fs::remove_dir_all(d).unwrap();
	}
}
