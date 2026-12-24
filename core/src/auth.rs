//! The panel's password. Only its Argon2 hash is stored (auth.json); a session is a random token in
//! an HttpOnly cookie, kept in memory (a restart signs everyone out). Wrong passwords are slowed
//! down per address.

use std::collections::HashMap;
use std::net::IpAddr;
use std::path::{Path, PathBuf};
use std::sync::Mutex;
use std::time::{Duration, Instant};

pub const COOKIE: &str = "chaoslock_session";
const SESSION_DAYS: u64 = 30;
const MAX_FAILURES: u32 = 5;
const LOCKOUT: Duration = Duration::from_secs(60);

#[derive(serde::Serialize, serde::Deserialize)]
struct Stored {
	salt: String,
	hash: String,
}

pub struct Auth {
	file: PathBuf,
	stored: Mutex<Option<Stored>>,
	sessions: Mutex<HashMap<String, Instant>>,
	failures: Mutex<HashMap<IpAddr, (u32, Instant)>>,
	/// One-time tickets the Windows app opens its window with (instead of a password).
	tickets: Mutex<HashMap<String, Instant>>,
}

fn derive(password: &str, salt: &[u8]) -> Vec<u8> {
	let mut out = vec![0u8; 32];
	argon2::Argon2::default().hash_password_into(password.as_bytes(), salt, &mut out).expect("argon2");
	out
}

fn unhex(s: &str) -> Vec<u8> {
	(0..s.len() / 2).filter_map(|i| u8::from_str_radix(s.get(i * 2..i * 2 + 2)?, 16).ok()).collect()
}

/// A password people can type: 16 characters without look-alikes.
pub fn generate_password() -> String {
	const CHARS: &[u8] = b"abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789";
	let mut b = [0u8; 16];
	getrandom::fill(&mut b).expect("no randomness from the OS");
	b.iter().map(|x| CHARS[*x as usize % CHARS.len()] as char).collect()
}

impl Auth {
	pub fn load(file: PathBuf) -> Auth {
		let stored = std::fs::read_to_string(&file).ok().and_then(|t| serde_json::from_str(&t).ok());
		Auth { file, stored: Mutex::new(stored), sessions: Mutex::new(HashMap::new()), failures: Mutex::new(HashMap::new()), tickets: Mutex::new(HashMap::new()) }
	}

	/// No password at all: only tickets get in (the Windows app's own window).
	pub fn tickets_only() -> Auth {
		Auth::load(PathBuf::new())
	}

	/// A ticket that signs in once, within a minute.
	pub fn issue_ticket(&self) -> String {
		let t = crate::fsx::random_hex(32);
		self.tickets.lock().unwrap().insert(t.clone(), Instant::now() + Duration::from_secs(60));
		t
	}

	/// Exchanges a ticket for a session token.
	pub fn redeem(&self, ticket: &str) -> Option<String> {
		let until = self.tickets.lock().unwrap().remove(ticket)?;
		if until < Instant::now() {
			return None;
		}
		let token = crate::fsx::random_hex(32);
		self.sessions.lock().unwrap().insert(token.clone(), Instant::now() + Duration::from_secs(SESSION_DAYS * 86400));
		Some(token)
	}

	pub fn has_password(&self) -> bool {
		self.stored.lock().unwrap().is_some()
	}

	pub fn set_password(&self, password: &str) -> std::io::Result<()> {
		let salt = crate::fsx::random_hex(16);
		let stored = Stored { hash: crate::fsx::hex(&derive(password, &unhex(&salt))), salt };
		write_private(&self.file, serde_json::to_string_pretty(&stored).unwrap().as_bytes())?;
		*self.stored.lock().unwrap() = Some(stored);
		// A new password signs everyone out.
		self.sessions.lock().unwrap().clear();
		Ok(())
	}

	/// Checks a sign-in; returns a new session token, or why not.
	pub fn sign_in(&self, from: IpAddr, password: &str) -> Result<String, String> {
		{
			let f = self.failures.lock().unwrap();
			if let Some((n, at)) = f.get(&from) {
				if *n >= MAX_FAILURES && at.elapsed() < LOCKOUT {
					return Err(format!("密码错误次数太多，请 {} 秒后再试", (LOCKOUT - at.elapsed()).as_secs() + 1));
				}
			}
		}
		let ok = self.stored.lock().unwrap().as_ref().is_some_and(|s| {
			let a = derive(password, &unhex(&s.salt));
			let b = unhex(&s.hash);
			a.len() == b.len() && a.iter().zip(&b).fold(0u8, |acc, (x, y)| acc | (x ^ y)) == 0
		});
		if !ok {
			let mut f = self.failures.lock().unwrap();
			let e = f.entry(from).or_insert((0, Instant::now()));
			if e.1.elapsed() > LOCKOUT {
				*e = (0, Instant::now());
			}
			e.0 += 1;
			e.1 = Instant::now();
			crate::log::warn(format!("面板登录失败（来自 {from}）"));
			return Err("密码不对".into());
		}
		self.failures.lock().unwrap().remove(&from);
		let token = crate::fsx::random_hex(32);
		self.sessions.lock().unwrap().insert(token.clone(), Instant::now() + Duration::from_secs(SESSION_DAYS * 86400));
		Ok(token)
	}

	pub fn valid(&self, token: &str) -> bool {
		let mut s = self.sessions.lock().unwrap();
		s.retain(|_, until| *until > Instant::now());
		s.contains_key(token)
	}

	pub fn sign_out(&self, token: &str) {
		self.sessions.lock().unwrap().remove(token);
	}

	pub fn session_max_age() -> u64 {
		SESSION_DAYS * 86400
	}
}

fn write_private(file: &Path, data: &[u8]) -> std::io::Result<()> {
	crate::fsx::write_atomic(file, data)?;
	#[cfg(unix)]
	{
		use std::os::unix::fs::PermissionsExt;
		std::fs::set_permissions(file, std::fs::Permissions::from_mode(0o600))?;
	}
	Ok(())
}

#[cfg(test)]
mod tests {
	use super::*;
	#[test]
	fn logout_and_expiry_invalidate_the_specific_session() {
		let auth = Auth::tickets_only();
		let first = auth.redeem(&auth.issue_ticket()).unwrap();
		let second = auth.redeem(&auth.issue_ticket()).unwrap();
		assert!(auth.valid(&first));
		auth.sign_out(&first);
		assert!(!auth.valid(&first));
		assert!(auth.valid(&second));
		auth.sessions.lock().unwrap().insert(second.clone(), Instant::now());
		assert!(!auth.valid(&second));
	}
}
