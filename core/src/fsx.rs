//! Small file helpers.

use std::io::Write;
use std::path::Path;

/// Writes through a temporary file, so a crash never leaves a half-written file behind.
pub fn write_atomic(file: &Path, data: &[u8]) -> std::io::Result<()> {
	if let Some(dir) = file.parent() {
		std::fs::create_dir_all(dir)?;
	}
	let tmp = file.with_extension("tmp");
	{
		let mut f = std::fs::File::create(&tmp)?;
		f.write_all(data)?;
		f.sync_all()?;
	}
	std::fs::rename(tmp, file)
}

/// Replaces whatever is at `dst` (a file, or a link into the game install) with a real file:
/// never writes through a link.
pub fn put_file(dst: &Path, data: &[u8]) -> std::io::Result<()> {
	if let Some(dir) = dst.parent() {
		std::fs::create_dir_all(dir)?;
	}
	if dst.symlink_metadata().is_ok() {
		std::fs::remove_file(dst)?;
	}
	std::fs::write(dst, data)
}

/// Like [`put_file`], copying from `src`.
pub fn put_copy(src: &Path, dst: &Path) -> std::io::Result<()> {
	if let Some(dir) = dst.parent() {
		std::fs::create_dir_all(dir)?;
	}
	if dst.symlink_metadata().is_ok() {
		std::fs::remove_file(dst)?;
	}
	std::fs::copy(src, dst).map(|_| ())
}

pub fn random_hex(bytes: usize) -> String {
	let mut b = vec![0u8; bytes];
	getrandom::fill(&mut b).expect("no randomness from the OS");
	hex(&b)
}

pub fn hex(b: &[u8]) -> String {
	b.iter().map(|x| format!("{x:02x}")).collect()
}
