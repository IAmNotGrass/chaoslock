//! Pictures from the host's own Deadlock install (item icons, hero portraits) for the UI, read out
//! of game/citadel/pak01_dir.vpk and turned into PNG when the page asks for them
//! (game-image/<path in the pak>). Nothing of the game ships with Chaoslock.
//!
//! Item art can be BC3 (DXT5), raw BGRA8888 or an embedded PNG.

use std::collections::HashMap;
use std::fs::File;
use std::io::{Read, Seek, SeekFrom};
use std::path::{Path, PathBuf};
use std::sync::Mutex;
use std::time::{Duration, Instant};

struct Entry {
	archive: u16,
	offset: u32,
	length: u32,
	preload: Vec<u8>,
}

struct Vpk {
	dir: PathBuf,
	data_start: u64,
	entries: HashMap<String, Entry>,
}

fn u16le(b: &[u8], at: usize) -> Option<u16> {
	Some(u16::from_le_bytes(b.get(at..at + 2)?.try_into().ok()?))
}
fn u32le(b: &[u8], at: usize) -> Option<u32> {
	Some(u32::from_le_bytes(b.get(at..at + 4)?.try_into().ok()?))
}

impl Vpk {
	fn open(dir: &Path) -> Option<Vpk> {
		let b = std::fs::read(dir).ok()?;
		if u32le(&b, 0)? != 0x55aa_1234 || u32le(&b, 4)? != 2 {
			return None;
		}
		let end = 28 + u32le(&b, 8)? as usize;
		let mut p = 28usize;
		let cstr = |p: &mut usize| -> Option<String> {
			let s = *p;
			while *b.get(*p)? != 0 {
				*p += 1;
			}
			*p += 1;
			Some(String::from_utf8_lossy(&b[s..*p - 1]).into_owned())
		};
		let mut entries = HashMap::new();
		loop {
			let ext = cstr(&mut p)?;
			if ext.is_empty() {
				break;
			}
			loop {
				let dirp = cstr(&mut p)?;
				if dirp.is_empty() {
					break;
				}
				loop {
					let name = cstr(&mut p)?;
					if name.is_empty() {
						break;
					}
					let preload_len = u16le(&b, p + 4)? as usize;
					let e = Entry {
						archive: u16le(&b, p + 6)?,
						offset: u32le(&b, p + 8)?,
						length: u32le(&b, p + 12)?,
						preload: b.get(p + 18..p + 18 + preload_len)?.to_vec(),
					};
					p += 18 + preload_len;
					let full = if dirp == " " { format!("{name}.{ext}") } else { format!("{dirp}/{name}.{ext}") };
					entries.insert(full, e);
				}
			}
			if p > end {
				return None;
			}
		}
		Some(Vpk { dir: dir.to_path_buf(), data_start: end as u64, entries })
	}

	fn read(&self, path: &str) -> Option<Vec<u8>> {
		let e = self.entries.get(path)?;
		let mut out = e.preload.clone();
		if e.length > 0 {
			let (file, off) = if e.archive == 0x7fff {
				(self.dir.clone(), self.data_start + e.offset as u64)
			} else {
				let name = self.dir.file_name()?.to_str()?.replace("_dir.vpk", &format!("_{:03}.vpk", e.archive));
				(self.dir.with_file_name(name), e.offset as u64)
			};
			let mut f = File::open(file).ok()?;
			f.seek(SeekFrom::Start(off)).ok()?;
			let mut buf = vec![0; e.length as usize];
			f.read_exact(&mut buf).ok()?;
			out.extend(buf);
		}
		Some(out)
	}
}

/// Decode the largest BC3 mip, stored last. Each 4x4 block has separate
/// interpolated alpha and RGB565 palettes with little-endian indices.
fn bc3_rgba(pixels: &[u8], w: usize, h: usize) -> Option<Vec<u8>> {
	// Limit allocations on an invalid header. Shop icons are normally 200x200.
	if w == 0 || h == 0 || w > 4096 || h > 4096 {
		return None;
	}
	let columns = w.div_ceil(4);
	let n = columns * h.div_ceil(4) * 16;
	let blocks = pixels.get(pixels.len().checked_sub(n)?..)?;
	let mut rgba = vec![0; w * h * 4];
	for (i, b) in blocks.chunks_exact(16).enumerate() {
		let mut alpha = [b[0], b[1], 0, 0, 0, 0, 0, 255];
		let steps = if alpha[0] > alpha[1] { 7 } else { 5 };
		for j in 1..steps {
			alpha[j + 1] = (((steps - j) * b[0] as usize + j * b[1] as usize) / steps) as u8;
		}
		let mut ai = u64::from_le_bytes(b[..8].try_into().ok()?) >> 16;
		let rgb = |v: u16| {
			let (r, g, b) = (v >> 11, (v >> 5) & 63, v & 31);
			[(r << 3) | (r >> 2), (g << 2) | (g >> 4), (b << 3) | (b >> 2)]
		};
		let a = rgb(u16le(b, 8)?);
		let z = rgb(u16le(b, 10)?);
		let mut ci = u32le(b, 12)?;
		for j in 0..16 {
			let x = i % columns * 4 + j % 4;
			let y = i / columns * 4 + j / 4;
			if x < w && y < h {
				let offset = (y * w + x) * 4;
				// BC3 always has four colors, regardless of endpoint order.
				let k = [0, 3, 1, 2][(ci & 3) as usize];
				for c in 0..3 {
					rgba[offset + c] = (((3 - k) * a[c] + k * z[c]) / 3) as u8;
				}
				rgba[offset + 3] = alpha[(ai & 7) as usize];
			}
			ai >>= 3;
			ci >>= 2;
		}
	}
	Some(rgba)
}

/// The texture compiler can store Y in BC3's alpha channel and scaled
/// chroma in red and green. Such icons are opaque after reconstruction.
fn decode_ycocg(rgba: &mut [u8]) {
	for px in rgba.chunks_exact_mut(4) {
		let scale = 1 + i32::from(px[2]) / 8;
		let co = (i32::from(px[0]) - 128) / scale;
		let cg = (i32::from(px[1]) - 128) / scale;
		let y = i32::from(px[3]);
		px[0] = (y + co - cg).clamp(0, 255) as u8;
		px[1] = (y + cg).clamp(0, 255) as u8;
		px[2] = (y - co - cg).clamp(0, 255) as u8;
		px[3] = 255;
	}
}

/// A compiled texture (.vtex_c) as PNG.
fn vtex_png(b: &[u8]) -> Option<Vec<u8>> {
	let (block_off, count) = (8 + u32le(b, 8)? as usize, u32le(b, 12)? as usize);
	let data = (0..count).map(|i| block_off + i * 12).find(|&at| b.get(at..at + 4) == Some(b"DATA"))?;
	let (d_off, d_size) = (data + 4 + u32le(b, data + 4)? as usize, u32le(b, data + 8)? as usize);
	let (w, h, format) = (u16le(b, d_off + 20)? as u32, u16le(b, d_off + 22)? as u32, *b.get(d_off + 26)?);
	let pixels = b.get(d_off + d_size..)?;
	let rgba = match format {
		2 => {
			let mut rgba = bc3_rgba(pixels, w as usize, h as usize)?;
			// Only look in compiler metadata, never in the mip bytes.
			if b.get(..d_off)?.windows(5).any(|s| s == b"YCoCg") {
				decode_ycocg(&mut rgba);
			}
			rgba
		}
		16 => return pixels.starts_with(b"\x89PNG").then(|| pixels.to_vec()), // PNG_RGBA8888
		28 => {
			// BGRA8888; mips are stored smallest first, so the full size is last.
			let n = (w as usize).checked_mul(h as usize)?.checked_mul(4)?;
			let mut rgba = pixels.get(pixels.len().checked_sub(n)?..)?.to_vec();
			for px in rgba.chunks_exact_mut(4) {
				px.swap(0, 2);
			}
			rgba
		}
		_ => return None,
	};
	let mut out = Vec::new();
	let mut enc = png::Encoder::new(&mut out, w, h);
	enc.set_color(png::ColorType::Rgba);
	enc.set_depth(png::BitDepth::Eight);
	enc.write_header().ok()?.write_image_data(&rgba).ok()?;
	Some(out)
}

struct Open {
	path: PathBuf,
	vpk: Vpk,
	last_use: Instant,
}

/// Reads pictures on demand; the pak's index (~160k entries) is dropped after a minute unused.
pub struct GameImages {
	open: Mutex<Option<Open>>,
	cache: Mutex<HashMap<String, Option<Vec<u8>>>>,
}

impl GameImages {
	pub fn new() -> GameImages {
		GameImages { open: Mutex::new(None), cache: Mutex::new(HashMap::new()) }
	}

	/// A PNG for `path`, or None when there's no such picture (or no game at `deadlock_dir`).
	pub fn png(&self, deadlock_dir: Option<&Path>, path: &str) -> Option<Vec<u8>> {
		// Only the UI's pictures, nothing else from the game files.
		if !path.starts_with("panorama/images/") || !path.ends_with(".vtex_c") || path.contains("..") {
			return None;
		}
		if let Some(hit) = self.cache.lock().unwrap().get(path) {
			return hit.clone();
		}
		let pak = deadlock_dir?.join("game/citadel/pak01_dir.vpk");
		let mut open = self.open.lock().unwrap();
		if open.as_ref().is_none_or(|o| o.path != pak) {
			// No game found (yet): don't remember that, the folder may be set later.
			*open = Some(Open { vpk: Vpk::open(&pak)?, path: pak, last_use: Instant::now() });
		}
		let o = open.as_mut().unwrap();
		o.last_use = Instant::now();
		let png = o.vpk.read(path).and_then(|b| vtex_png(&b));
		self.cache.lock().unwrap().insert(path.to_string(), png.clone());
		png
	}

	/// Drops the pak index when it hasn't been used for a while.
	pub fn tidy(&self) {
		let mut open = self.open.lock().unwrap();
		if open.as_ref().is_some_and(|o| o.last_use.elapsed() > Duration::from_secs(60)) {
			*open = None;
		}
	}
}

#[cfg(test)]
mod tests {
	use super::{bc3_rgba, decode_ycocg};

	#[test]
	fn ycocg_uses_luma_not_transparency() {
		let mut px = [208, 88, 8, 140, 128, 128, 24, 254, 255, 0, 0, 90];
		decode_ycocg(&mut px);
		assert_eq!(px, [200, 120, 120, 255, 254, 254, 254, 255, 255, 0, 91, 255]);
	}

	#[test]
	fn bc3_decodes_both_alpha_tables_and_clips_edge_blocks() {
		// First row uses color indices 0, 1, 2, 3 and alpha indices 0, 1, 6, 7.
		let mut block = [0, 100, 0x88, 0x0f, 0, 0, 0, 0, 31, 0, 0, 248, 0xe4, 0, 0, 0];
		let mut data = vec![0; 16]; // smaller mip
		data.extend_from_slice(&block);
		block[..3].copy_from_slice(&[210, 0, 2]);
		data.extend_from_slice(&block);
		let row = bc3_rgba(&data, 5, 1).unwrap();
		assert_eq!(row, [0, 0, 255, 0, 255, 0, 0, 100, 85, 0, 170, 0, 170, 0, 85, 255, 0, 0, 255, 180]);
		assert!(bc3_rgba(&block, 5, 1).is_none());
		assert!(bc3_rgba(&block, 0, 0).is_none());
	}
}
