//! Everything the core does is reported here. The web side drains it every 100 ms; lines worth a
//! person's attention also go to stdout (the journal, when run as a service).

use serde::Serialize;
use std::sync::Mutex;
use std::time::Instant;

#[derive(Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Kind {
	Info,
	Step,
	Ok,
	Warn,
	Error,
	Server,
}

#[derive(Clone, Serialize)]
pub struct Entry {
	pub t: String,
	pub k: Kind,
	pub key: bool,
}

#[derive(Default)]
struct Hub {
	pending: Vec<Entry>,
	progress: Option<String>,
	state_line: Option<String>,
	show_all_until: Option<Instant>,
}

static HUB: Mutex<Option<Hub>> = Mutex::new(None);
static QUIET: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);

/// Nothing to stdout (the Windows app has no console).
pub fn quiet_stdout() {
	QUIET.store(true, std::sync::atomic::Ordering::Relaxed);
}

fn with<R>(f: impl FnOnce(&mut Hub) -> R) -> R {
	let mut g = HUB.lock().unwrap();
	f(g.get_or_insert_with(Hub::default))
}

/// The plugin's state lines for the app (see Chaoslock/State.cs), not for people.
pub const STATE_PREFIX: &str = "[Chaos/state] ";

pub fn line(text: impl Into<String>, k: Kind) {
	let t = text.into();
	if k == Kind::Server {
		if let Some(i) = t.find(STATE_PREFIX) {
			let state = t[i + STATE_PREFIX.len()..].to_string();
			with(|h| h.state_line = Some(state));
			return;
		}
	}
	let key = with(|h| is_key(&t, k, h.show_all_until.is_some_and(|u| Instant::now() < u)));
	// The journal gets only the lines that matter, not what a command made visible in the page.
	if !QUIET.load(std::sync::atomic::Ordering::Relaxed) && (k != Kind::Server || is_key(&t, k, false)) {
		let mark = match k {
			Kind::Step => "▶ ",
			Kind::Ok => "✔ ",
			Kind::Warn => "! ",
			Kind::Error => "✘ ",
			_ => "",
		};
		println!("{mark}{t}");
	}
	with(|h| h.pending.push(Entry { t, k, key }));
}

pub fn info(t: impl Into<String>) { line(t, Kind::Info) }
pub fn step(t: impl Into<String>) { line(t, Kind::Step) }
pub fn ok(t: impl Into<String>) { line(t, Kind::Ok) }
pub fn warn(t: impl Into<String>) { line(t, Kind::Warn) }
pub fn error(t: impl Into<String>) { line(t, Kind::Error) }
pub fn server(t: impl Into<String>) { line(t, Kind::Server) }

/// Short status for long operations (downloads, file sync). Replaces the previous one.
pub fn status(t: impl Into<String>) {
	let t = t.into();
	with(|h| h.progress = Some(t));
}

/// Whatever the server prints for a while is shown even under the key-only filter.
pub fn show_all_for(secs: f32) {
	with(|h| h.show_all_until = Some(Instant::now() + std::time::Duration::from_secs_f32(secs)));
}

pub struct Drained {
	pub entries: Vec<Entry>,
	pub progress: Option<String>,
	pub state_line: Option<String>,
}

pub fn drain() -> Drained {
	with(|h| Drained {
		entries: std::mem::take(&mut h.pending),
		progress: h.progress.take(),
		state_line: h.state_line.take(),
	})
}

/// Server lines worth seeing by default. Everything else is engine chatter.
fn is_key(t: &str, k: Kind, forced: bool) -> bool {
	if k != Kind::Server || forced {
		return true;
	}
	if t.contains("ERROR_FILEOPEN") {
		return false; // missing cosmetic assets, harmless
	}
	// Steam networking's STUN probes failing where that route is blocked; players still connect.
	if t.to_ascii_lowercase().contains("wsasendto") {
		return false;
	}
	let lower = t.to_ascii_lowercase();
	["[Chaos", "[PluginLoader]", "[WRN]", "[ERR]", "[CRT]", "Assert", "Exception", "0xC0000", "ServerSteamID", "Deadworks v", "was not precached"]
		.iter()
		.any(|s| t.contains(s))
		|| lower.contains("fatal")
		|| t.starts_with("   at ") // .NET stack trace after a crash
		|| t.starts_with("Client #")
		|| t.starts_with("Disconnect") // players joining and leaving
		|| t.starts_with("dw_")
		|| t.starts_with("> ") // our commands, echoed
}

pub fn size(bytes: u64) -> String {
	match bytes {
		b if b >= 1 << 30 => format!("{:.1} GB", b as f64 / (1u64 << 30) as f64),
		b if b >= 1 << 20 => format!("{:.1} MB", b as f64 / (1u64 << 20) as f64),
		b => format!("{:.0} KB", b as f64 / 1024.0),
	}
}
