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
	/// Whole states since the last drain, oldest first: a full state and the quick ones after it
	/// can land in the same drain, and the app needs each of them.
	state_lines: Vec<String>,
	show_all_until: Option<Instant>,
	/// The state being put together from its parts: (seq, parts so far).
	state_parts: Option<(usize, Vec<Option<String>>)>,
}

impl Hub {
	fn add_state_part(&mut self, seq: usize, i: usize, n: usize, part: &str) {
		if n == 0 || i == 0 || i > n || n > 200 {
			return;
		}
		if self.state_parts.as_ref().is_none_or(|(s, p)| *s != seq || p.len() != n) {
			self.state_parts = Some((seq, vec![None; n])); // a new state; a half-received older one goes
		}
		let parts = &mut self.state_parts.as_mut().unwrap().1;
		parts[i - 1] = Some(part.to_string());
		if parts.iter().all(Option::is_some) {
			self.state_lines.push(self.state_parts.take().unwrap().1.into_iter().flatten().collect());
		}
	}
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
const STATE_PART_PREFIX: &str = "[Chaos/state ";

pub fn line(text: impl Into<String>, k: Kind) {
	let t = text.into();
	if k == Kind::Server {
		if let Some(i) = t.find(STATE_PREFIX) {
			let state = t[i + STATE_PREFIX.len()..].to_string();
			with(|h| h.state_lines.push(state));
			return;
		}
		if let Some(i) = t.find(STATE_PART_PREFIX) {
			// "[Chaos/state 17 2/3] …": a long state comes in parts (the engine's console cuts
			// lines at about 2 KB); the last part completes it.
			let rest = &t[i + STATE_PART_PREFIX.len()..];
			if let Some((head, part)) = rest.split_once("] ") {
				let mut it = head.split([' ', '/']).map(|x| x.parse::<usize>().ok());
				if let (Some(Some(seq)), Some(Some(n_i)), Some(Some(n))) = (it.next(), it.next(), it.next()) {
					with(|h| h.add_state_part(seq, n_i, n, part));
				}
			}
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
	pub state_lines: Vec<String>,
}

pub fn drain() -> Drained {
	with(|h| Drained {
		entries: std::mem::take(&mut h.pending),
		progress: h.progress.take(),
		state_lines: std::mem::take(&mut h.state_lines),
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

#[cfg(test)]
mod tests {
	#[test]
	fn state_in_parts() {
		let pre = "[2026-11-19 16:20:01.000] [deadworks] [INF] [managed] ";
		// A half-received older state is dropped when a new one starts.
		super::server(format!("{pre}[Chaos/state 7 1/2] {{\"old\":"));
		super::server(format!("{pre}[Chaos/state 8 2/3] \"b\",\"c\":"));
		super::server(format!("{pre}[Chaos/state 8 1/3] {{\"a\":"));
		assert!(super::drain().state_lines.is_empty());
		super::server(format!("{pre}[Chaos/state 8 3/3] 1}}"));
		assert_eq!(super::drain().state_lines, ["{\"a\":\"b\",\"c\":1}"]);
		// The one-line form older plugins write.
		super::server(format!("{pre}[Chaos/state] {{\"x\":2}}"));
		assert_eq!(super::drain().state_lines, ["{\"x\":2}"]);
		// The Windows launcher bypasses the console limit and gets an entire map in one line.
		let full = serde_json::json!({"players":[{"name":"玩家"}], "zipNodes":vec![[12,34,2]; 334]}).to_string();
		assert!(full.len() > 2048);
		super::server(format!("{}{full}", super::STATE_PREFIX));
		assert_eq!(super::drain().state_lines, [full]);
		// Two states before a drain: both, in order.
		super::server(format!("{pre}[Chaos/state 9 1/1] {{\"full\":1}}"));
		super::server(format!("{pre}[Chaos/state 10 1/1] {{\"quick\":true}}"));
		assert_eq!(super::drain().state_lines, ["{\"full\":1}", "{\"quick\":true}"]);
	}
}
