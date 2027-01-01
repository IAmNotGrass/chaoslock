//! WebSocket messages exchanged with the UI in `ChaoslockServer/ui/app.js`.
//! Several pages may be open at once. Replies to `ready` go to the requesting page,
//! and broadcasts go to all connected pages.

use crate::host::{Event, Host, LOBBY_MAP};
use crate::images::GameImages;
use crate::log::{self, Entry};
use crate::modes::{self, ModeStore};
use serde_json::{Value, json};
use std::collections::VecDeque;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};
use tokio::sync::{broadcast, mpsc, watch};

const MAX_ENTRIES: usize = 60_000;

// Only the host can judge pressure from other processes, including the game client.
#[derive(Default)]
struct MemoryWatch {
	low_since: Option<Instant>,
	warned: bool,
}

impl MemoryWatch {
	fn update(&mut self, now: Instant, sample: Option<(u64, u64)>) -> bool {
		let Some((available, total)) = sample.filter(|(_, total)| *total > 0) else {
			self.low_since = None;
			return false;
		};
		if available >= 2048 || available >= total / 10 {
			self.low_since = None;
			if available >= 3072 || available >= total * 15 / 100 { self.warned = false; }
			return false;
		}
		let start = *self.low_since.get_or_insert(now);
		if self.warned || now.duration_since(start) < Duration::from_secs(30) { return false; }
		self.warned = true;
		true
	}
}

#[cfg(windows)]
fn host_memory_mib() -> Option<(u64, u64)> {
	use windows_sys::Win32::System::SystemInformation::{GlobalMemoryStatusEx, MEMORYSTATUSEX};
	let mut m: MEMORYSTATUSEX = unsafe { std::mem::zeroed() };
	m.dwLength = std::mem::size_of_val(&m) as u32;
	(unsafe { GlobalMemoryStatusEx(&mut m) } != 0).then_some((m.ullAvailPhys >> 20, m.ullTotalPhys >> 20))
}

#[cfg(not(windows))]
fn host_memory_mib() -> Option<(u64, u64)> {
	let mem = std::fs::read_to_string("/proc/meminfo").ok()?;
	let mib = |key: &str| mem.lines().find_map(|l| l.strip_prefix(key))?.split_whitespace().next()?.parse::<u64>().ok().map(|n| n / 1024);
	Some((mib("MemAvailable:")?, mib("MemTotal:")?))
}

// Avoid loading Midtown just to send everyone back to Hideout.
fn room_command(command: &str) -> &str {
	let mut words = command.split_ascii_whitespace();
	let verb = words.next().unwrap_or_default();
	let target = words.next().unwrap_or_default().trim_matches('"');
	if words.next().is_none() && (verb.eq_ignore_ascii_case("map") || verb.eq_ignore_ascii_case("changelevel"))
		&& (target.eq_ignore_ascii_case("dl_midtown") || target.eq_ignore_ascii_case(LOBBY_MAP)) {
		return "chaos_restart";
	}
	command
}

struct State {
	draft_dirty: bool,
	run: u64,
	state: String,
	detail: Option<String>,
	connect: Option<String>,
	current_mode: Option<Value>,
	match_start: Instant,
	/// idle, notfound, components, sync, done, failed
	prep_stage: String,
	prep_error: Option<String>,
	prep_running: bool,
}

pub struct App {
	pub host: Arc<Host>,
	pub images: GameImages,
	modes: Mutex<ModeStore>,
	out: broadcast::Sender<String>,
	map: watch::Sender<String>,
	st: Mutex<State>,
	server_ops: tokio::sync::Mutex<()>,
	/// Every line, for the log download and for pages opened later.
	all: Mutex<VecDeque<Entry>>,
	shell: Option<Shell>,
	bad_state_line: std::sync::atomic::AtomicBool,
	/// The plugin's last full state, with the quick states since merged in.
	live_state: Mutex<Option<Value>>,
	/// The 录像 list last sent, so it goes out again only when something changed.
	replays_sent: Mutex<String>,
	replay_index: Mutex<crate::replays::Index>,
	replay_watch: watch::Sender<()>,
	replay_refresh: tokio::sync::Notify,
	replay_tidy: std::sync::atomic::AtomicBool,
}

pub type Reply = mpsc::UnboundedSender<String>;

/// What the app asks of the window it runs in (the Windows app); none when headless.
pub enum ShellRequest {
	/// Close the window and exit (the server is already stopped).
	Quit,
}
pub type Shell = Arc<dyn Fn(ShellRequest) + Send + Sync>;

pub enum Close {
	Now,
	PageAsks,
	AskHere(&'static str),
}

fn msg(kind: &str, mut fields: Value) -> String {
	fields["type"] = json!(kind);
	fields.to_string()
}

impl App {
	/// `shell`: the window this runs in, for the Windows app; None when headless.
	pub fn new(data: PathBuf, shell: Option<Shell>) -> Arc<App> {
		let (tx, mut rx) = mpsc::unbounded_channel();
		let host = Host::new(data, tx);
		let app = Arc::new(App {
			modes: Mutex::new(ModeStore::load(host.paths.modes())),
			host,
			images: GameImages::new(),
			out: broadcast::channel(1024).0,
			map: watch::channel(String::new()).0,
			server_ops: tokio::sync::Mutex::new(()),
			st: Mutex::new(State {
				draft_dirty: false,
				run: 0,
				state: "stopped".into(),
				detail: None,
				connect: None,
				current_mode: None,
				match_start: Instant::now(),
				prep_stage: "idle".into(),
				prep_error: None,
				prep_running: false,
			}),
			all: Mutex::new(VecDeque::new()),
			shell,
			bad_state_line: std::sync::atomic::AtomicBool::new(false),
			live_state: Mutex::new(None),
			replays_sent: Mutex::new(String::new()),
			replay_index: Mutex::new(Default::default()),
			replay_watch: watch::channel(()).0,
			replay_refresh: tokio::sync::Notify::new(),
			replay_tidy: std::sync::atomic::AtomicBool::new(true),
		});
		let me = app.clone();
		tokio::spawn(async move {
			while let Some(e) = rx.recv().await {
				match e {
					Event::Stage(s) => me.on_stage(s),
					Event::Connect { run, address, join } => {
						let _op = me.server_ops.lock().await;
						if me.host.active(run) && me.st.lock().unwrap().state == "loading" {
							me.on_connect(address, join);
						}
					}
					Event::Exited { run, code } => {
						let _op = me.server_ops.lock().await;
						if me.st.lock().unwrap().run == run {
							me.on_exited(code);
						}
					}
				}
			}
		});
		let me = app.clone();
		tokio::spawn(async move {
			let mut tick = tokio::time::interval(Duration::from_millis(100));
			let mut n = 0u32;
			let mut memory = MemoryWatch::default();
			let mut run = None;
			loop {
				tick.tick().await;
				me.flush();
				n += 1;
				if n % 100 == 0 {
					me.images.tidy();
					let active = {
						let st = me.st.lock().unwrap();
						(st.state == "running").then_some(st.run)
					};
					if active != run { memory = MemoryWatch::default(); run = active; }
					if active.is_some() && memory.update(Instant::now(), host_memory_mib()) {
						let text = "房主电脑可用内存偏低，可能出现卡顿。请关闭闲置程序，或在本局结束后停服再开。";
						log::warn(text);
						me.post("banner", json!({"text":text,"tone":"accent","seconds":20}));
					}
				}
			}
		});
		let worker = app.clone();
		tokio::spawn(async move {
			// Single worker coalesces requests. Browsing never postpones retention checks.
			let mut next_tidy = Instant::now();
			loop {
				let now = Instant::now();
				let mut tidy = worker.replay_tidy.swap(false, std::sync::atomic::Ordering::Relaxed);
				if now >= next_tidy {
					tidy = true;
					next_tidy = now + Duration::from_secs(600);
				}
				let target = worker.clone();
				let _ = tokio::task::spawn_blocking(move || target.refresh_replays(tidy)).await;
				let period = if worker.replay_watch.receiver_count() > 0 { 5 } else { 60 };
				tokio::select! {
					_ = worker.replay_refresh.notified() => {}
					_ = tokio::time::sleep(Duration::from_secs(period).min(next_tidy.saturating_duration_since(Instant::now()))) => {}
				}
			}
		});

		// Serialize changes so a slow map-on command cannot overtake a later map-off.
		// Closed sockets automatically drop their receiver, including on abrupt disconnect.
		let weak = Arc::downgrade(&app);
		tokio::spawn(async move {
			let mut applied = None;
			let mut failed = false;
			let mut retry = Instant::now();
			loop {
				tokio::time::sleep(Duration::from_millis(250)).await;
				let Some(app) = weak.upgrade() else { break };
				let run = {
					let st = app.st.lock().unwrap();
					if st.state != "running" { applied = None; failed = false; continue; }
					st.run
				};
				let want = app.map.receiver_count() > 0;
				// New processes start with telemetry disabled. A plugin hot reload may also
				// reset it, so verify the last reported state before retrying a lost command.
				if applied.is_none() && !want { applied = Some((run, false)); }
				if applied == Some((run, want)) {
					if Instant::now() < retry { continue; }
					let last = app.live_state.lock().unwrap();
					if !failed && last.as_ref().is_none_or(|s| (s["networkOnly"] != true) == want) { continue; }
				}
				failed = app.host.map_feed(want).await.is_err();
				applied = Some((run, want));
				retry = Instant::now() + Duration::from_secs(4);
			}
		});
		log::info(format!("服务器文件放在独立目录（{}），不会修改 Deadlock 游戏目录。", app.host.paths.data.display()));
		// Plugins that 1.0.7 and older downloaded from the update server; new versions only come
		// as GitHub releases now, with the plugin built in.
		let _ = std::fs::remove_dir_all(app.host.paths.data.join("updates"));
		app.start_auto_prepare();
		app
	}

	pub fn subscribe(&self) -> broadcast::Receiver<String> {
		self.out.subscribe()
	}

	pub fn subscribe_map(&self) -> watch::Receiver<String> {
		let rx = self.map.subscribe();
		// Send a useful idle header even when the game is sleeping without players.
		let last = self.live_state.lock().unwrap().clone();
		self.post_live(last.as_ref().filter(|s| s["networkOnly"] != true));
		rx
	}

	fn post(&self, kind: &str, fields: Value) {
		let _ = self.out.send(msg(kind, fields));
	}

	fn status(&self, text: &str) {
		self.post("status", json!({ "text": text }));
	}

	// ── Messages from the page ─────────────────────────────────────

	pub fn handle(self: &Arc<Self>, m: Value, reply: &Reply) {
		let s = &self.host;
		match m["type"].as_str().unwrap_or("") {
			"ready" => {
				self.send_everything(reply);
				self.start_auto_prepare();
			}
			"start" => {
				let me = self.clone();
				tokio::spawn(async move { me.start_server(m["mode"].clone(), m["room"].clone()).await });
			}
			"stop" => {
				let me = self.clone();
				tokio::spawn(async move { me.stop_server().await });
			}
			"switchMode" => {
				let me = self.clone();
				tokio::spawn(async move { me.switch_mode(m["mode"].clone()).await });
			}
			"network" => {
				let me = self.clone();
				let reply = reply.clone();
				tokio::spawn(async move {
					let action = m["action"].as_str().unwrap_or("");
					let result = me.network(action, m["region"].as_str()).await;
					let mut response = json!({"action":action, "request":m["request"].as_u64()});
					match result {
						Ok(value) => response["data"] = value,
						Err(error) => response["error"] = json!(error),
					}
					let _ = reply.send(msg("network", response));
				});
			}
			"command" => {
				let me = self.clone();
				let text = m["text"].as_str().unwrap_or("").to_string();
				tokio::spawn(async move { me.run(&text).await });
			}
			"player" => {
				let slot = m["slot"].as_i64().unwrap_or(-1);
				let Some(ticket) = m["ticket"].as_i64().filter(|t| (1..=i32::MAX as i64).contains(t)) else {
					self.status("请刷新对局后重试。");
					return;
				};
				let cmd = match m["act"].as_str() {
					Some("kick") => format!("chaos_kick {slot} {ticket}"),
					Some("team") => format!("chaos_team {slot} {ticket}"),
					_ => return,
				};
				let me = self.clone();
				tokio::spawn(async move { me.run(&cmd).await });
			}
			"open" => self.open(m["what"].as_str().unwrap_or("")),
			"saveRoom" => {
				if let Err(e) = self.save_room(&m["room"]) {
					self.post("banner", json!({"text":e,"tone":"danger","seconds":8}));
				}
			}
			"saveSettings" => {
				let d = &m["data"];
				let name = d["name"].as_str().unwrap_or("").trim().to_string();
				if !crate::settings::cfg_safe(&name) {
					self.post("serverStatus", json!({ "text": "服务器名称不能包含英文双引号或换行" }));
					return;
				}
				if let Err(text) = s.update_settings(|st| {
					st.name = if name.is_empty() { "Chaoslock".into() } else { name };
					if let Some(p) = d["port"].as_u64() {
						st.port = p.clamp(1025, 65535) as u16;
					}
					let dir = d["deadlockDir"].as_str().unwrap_or("").trim();
					st.deadlock_dir = (!dir.is_empty()).then(|| dir.to_string());
				}) {
					self.post("serverStatus", json!({ "text": text }));
					return;
				}
				let text = if s.running() { "设置已保存，重启服务器后生效" } else { "设置已保存" };
				self.post("serverStatus", json!({ "text": text }));
				let stage = self.st.lock().unwrap().prep_stage.clone();
				if stage == "notfound" || stage == "failed" {
					self.start_auto_prepare();
				}
			}
			"setRecord" | "setReplayDays" => {
				let tidy = m["type"] == "setReplayDays";
				let result = s.update_settings(|st| {
					if tidy { st.replay_days = m["days"].as_u64().unwrap_or(0).min(365) as u32; }
					else { st.record = m["on"].as_bool().unwrap_or(true); }
				});
				if let Err(text) = result {
					self.post("banner", json!({"text": text, "tone":"danger", "seconds":8}));
					self.send_replays(reply);
					return;
				}
				self.request_replays(tidy);
			}
			"deleteReplay" => {
				let name = m["name"].as_str().unwrap_or("");
				if let Some(file) = self.replay_file(name) {
					let Some(server) = self.host.server_dir() else { return };
					let Some(root) = server.parent() else { return };
					if file.parent() != Some(crate::replays::dir(&server).as_path()) { return; }
					if let Err(e) = s.claim_server(root) { self.status(&e); return; }
					match std::fs::remove_file(&file) {
						Ok(()) => log::info(format!("已删除录像：{name}")),
						Err(e) => self.status(&format!("删除失败：{e}")),
					}
					self.request_replays(false);
				}
			}
			"revealReplay" => {
				let Some(file) = self.replay_file(m["name"].as_str().unwrap_or("")) else { return };
				if self.shell.is_none() {
					self.status(&format!("在服务器上：{}", file.display()));
					return;
				}
				#[cfg(windows)]
				let _ = std::process::Command::new("explorer.exe").arg(format!("/select,{}", file.display())).spawn();
			}
			"setDevMode" => {
				if let Err(text) = s.update_settings(|st| st.dev_mode = m["on"].as_bool().unwrap_or(false)) {
					self.post("banner", json!({"text":text,"tone":"danger","seconds":8}));
				}
			}
			op @ ("saveMode" | "deleteMode") => {
				let mut ms = self.modes.lock().unwrap();
				let request = m["request"].as_str();
				if ms.read_error {
					let _ = reply.send(msg("modeError", json!({"request":request,"text":"玩法库只读，请修复 modes.json 后重启。"})));
					return;
				}
				let (saved, edit, status) = if op == "deleteMode" {
					let Some(id) = m["id"].as_str() else { return };
					if self.st.lock().unwrap().current_mode.as_ref().and_then(|v| v["id"].as_str()) == Some(id) {
						let _ = reply.send(msg("modeError", json!({ "request": request, "text": "玩法正在对局中使用，结束对局后才能删除。" })));
						return;
					}
					(ms.update(|next| next.delete(id)), None, None)
				} else {
					let mode = &m["mode"];
					let Some(id) = mode["id"].as_str() else { return };
					if mode["builtIn"] == true {
						let _ = reply.send(msg("modeError", json!({ "request": request, "text": "请刷新面板后新建玩法。" })));
						return;
					}
					// A delayed quick adjustment must never recreate a removed mode.
					let quiet = m["quiet"] == true;
					if quiet && !ms.custom.iter().any(|v| v["id"] == id) {
						let _ = reply.send(msg("modeError", json!({"request":request,"text":"原玩法已删除，请另存草稿。"})));
						return;
					}
					let saved = ms.update(|next| next.upsert(mode));
					if quiet { (saved, None, None) } else { (saved, Some(id), Some("已保存")) }
				};
				if !saved {
					let _ = reply.send(msg("modeError", json!({ "request": request, "text": "玩法未保存，请检查文件是否被修改、磁盘空间和写入权限。" })));
					return;
				}
				// Send the committed snapshot before another panel can change the same mode.
				let _ = self.out.send(Self::modes_message(&ms, edit, status, request));
			}
			"draftChanged" if self.desktop() => {
				self.st.lock().unwrap().draft_dirty = m["dirty"].as_bool().unwrap_or(false);
			}
			"closeConfirmed" => {
				let me = self.clone();
				tokio::spawn(async move {
					me.host.stop().await;
					me.quit();
				});
			}
			// Headless, copy, saving the log and links are done by the page itself.
			_ => {}
		}
	}

	fn send_everything(&self, reply: &Reply) {
		let send = |kind: &str, fields: Value| {
			let _ = reply.send(msg(kind, fields));
		};
		send("versions", json!({ "app": crate::VERSION }));
		let s = self.host.settings.lock().unwrap().clone();
		send(
			"settings",
			json!({ "data": {
				"name": s.name, "password": s.password, "map": s.map, "maxPlayers": s.max_players,
				"bots": s.bots, "brawlBots": s.brawl_bots,
				"sdr": s.sdr, "relay":s.relay, "port": s.port, "deadlockDir": s.deadlock_dir.unwrap_or_default(), "devMode": s.dev_mode,
			}}),
		);
		let _ = reply.send(Self::modes_message(&self.modes.lock().unwrap(), None, None, None));
		if s.read_error {
			send("banner", json!({"text":"设置读取失败，已暂停清理录像。请修复 settings.json 后重启。","tone":"danger","seconds":0}));
		}
		self.send_replays(reply);
		let _ = reply.send(msg("readiness", json!({ "items": self.readiness_items() })));
		let st = self.st.lock().unwrap();
		send("state", json!({ "state": st.state, "detail": st.detail }));
		if let Some(c) = &st.connect {
			send("connect", json!({ "command": c }));
		}
		send("current", Self::current_message(st.current_mode.as_ref()));
		drop(st);
		let all = self.all.lock().unwrap();
		let recent: Vec<&Entry> = all.iter().skip(all.len().saturating_sub(4000)).collect();
		if !recent.is_empty() {
			send("log", json!({ "entries": recent }));
		}
	}

	fn current_message(mode: Option<&Value>) -> Value {
		json!({ "mode": mode.and_then(|m| m["id"].as_str()), "pack": mode.and_then(modes::pack_options) })
	}

	fn modes_message(ms: &ModeStore, edit: Option<&str>, status: Option<&str>, request: Option<&str>) -> String {
		let mut m = json!({ "custom": ms.custom, "selected": ms.selected, "readError": ms.read_error });
		if let Some(e) = edit {
			m["edit"] = json!(e);
		}
		if let Some(id) = request {
			m["request"] = json!(id);
		}
		if let Some(s) = status {
			m["status"] = json!(s);
		}
		msg("modes", m)
	}

	fn save_room(&self, room: &Value) -> Result<(), String> {
		if !room.is_object() {
			return Err("房间设置格式无效".into());
		}
		let password = room["password"].as_str().unwrap_or("");
		if !crate::settings::cfg_safe(password) {
			return Err("密码不能包含英文双引号或换行".into());
		}
		let setup = |key: &str, cap: u8| -> Result<Option<crate::settings::BotSetup>, String> {
			let Some(value) = room.get(key) else { return Ok(None) };
			let bots: crate::settings::BotSetup = serde_json::from_value(value.clone()).map_err(|_| "机器人设置无效")?;
			if bots.amber > cap || bots.sapphire > cap { return Err("机器人数量超过队伍上限".into()); }
			Ok(Some(bots))
		};
		let bots = setup("bots", 6)?;
		let brawl_bots = setup("brawlBots", 4)?;
		self.host.update_settings(|s| {
			if let Some(b) = bots { s.bots = b; }
			if let Some(b) = brawl_bots { s.brawl_bots = b; }
			s.map = room["map"].as_str().filter(|m| !m.is_empty() && m.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'_')).unwrap_or("dl_midtown").into();
			if let Some(n) = room["maxPlayers"].as_u64() {
				s.max_players = n.clamp(1, 32) as u32;
			}
			s.password = password.into();
			if let Some(sdr) = room["sdr"].as_bool() {
				s.sdr = sdr;
			}
		})
	}

	fn open(self: &Arc<Self>, what: &str) {
		if what == "saveLog" && self.shell.is_some() {
			let me = self.clone();
			tokio::spawn(async move { me.save_log().await });
			return;
		}
		let path = match what {
			"config" => self.plugin_config_or_default(),
			"serverDir" => Some(self.host.server_dir().and_then(|d| d.parent().map(PathBuf::from)).unwrap_or_else(|| self.host.paths.data.clone())),
			"gameDir" => self.host.client_dir(),
			_ => return,
		};
		let Some(path) = path.filter(|p| p.exists()) else {
			self.status(match what {
				"config" => "找不到插件配置（先在「设置」填好 Deadlock 目录）",
				"gameDir" => "没有找到 Deadlock 目录",
				_ => "找不到这个位置",
			});
			return;
		};
		if self.shell.is_none() {
			self.status(&format!("在服务器上：{}", path.display()));
			return;
		}
		#[cfg(windows)]
		crate::win::reveal(&path);
	}

	/// The plugin's config file, also before the first start: written from the default the
	/// program carries if it isn't there yet (once the game, and so the server folder, is known).
	fn plugin_config_or_default(&self) -> Option<PathBuf> {
		let win64 = self.host.server_dir()?.join("game/bin/win64");
		if let Err(e) = self.host.ensure_plugin_config(&win64) {
			log::error(e);
			return None;
		}
		self.host.plugin_config()
	}

	/// The whole log to a file the host picks (the Windows app).
	async fn save_log(self: Arc<Self>) {
		let name = format!("chaos-server-{}.log", timestamp());
		#[cfg(windows)]
		let file = tokio::task::spawn_blocking(move || crate::win::save_log_as(&name)).await.unwrap();
		#[cfg(not(windows))]
		let file = Some(std::env::temp_dir().join(name));
		let Some(file) = file else { return };
		match std::fs::write(&file, self.log_text()) {
			Ok(()) => {
				log::ok(format!("日志已保存：{}", file.display()));
				self.status("日志已保存");
			}
			Err(e) => log::error(format!("日志保存失败：{e}")),
		}
	}

	pub fn desktop(&self) -> bool {
		self.shell.is_some()
	}

	fn quit(&self) {
		if let Some(shell) = &self.shell {
			shell(ShellRequest::Quit);
		}
	}

	/// A local draft can be lost even with no server. The native prompt also
	/// works if the window has temporarily lost its connection to the host.
	pub fn request_close(&self) -> Close {
		let dirty = self.st.lock().unwrap().draft_dirty;
		let running = self.host.running();
		if dirty && !running && self.out.receiver_count() > 0 {
			self.post("confirmClose", json!({"running":false}));
			Close::PageAsks
		} else if !running {
			if dirty { Close::AskHere("玩法尚未保存，放弃修改并关闭窗口吗？") } else { Close::Now }
		} else if self.out.receiver_count() == 0 {
			Close::AskHere(if dirty { "关闭会丢失未保存的玩法并停止服务器。确定吗？" } else { "服务器正在运行，关闭窗口会同时停止服务器。确定吗？" })
		} else {
			self.post("confirmClose", json!({"running":true}));
			Close::PageAsks
		}
	}

	/// Stops the server (if any) and exits; for a close the page can't answer.
	pub async fn shut_down(&self) {
		self.host.stop().await;
		self.quit();
	}

	// ── Getting ready ──────────────────────────────────────────────

	// Getting the server ready starts by itself, so the first start doesn't wait for it; the 开局
	// page shows how far it got.
	fn start_auto_prepare(self: &Arc<Self>) {
		if self.host.settings.lock().unwrap().read_error { return; }
		{
			let mut st = self.st.lock().unwrap();
			if st.prep_running || st.prep_stage == "done" || self.host.running() {
				return;
			}
			if self.host.client_dir().is_none() {
				st.prep_stage = "notfound".into();
				drop(st);
				self.send_readiness();
				return;
			}
			st.prep_running = true;
			st.prep_stage = "components".into();
		}
		self.send_readiness();
		let me = self.clone();
		tokio::spawn(async move {
			let _op = me.server_ops.lock().await;
			if !matches!(me.st.lock().unwrap().state.as_str(), "stopped" | "failed") {
				me.st.lock().unwrap().prep_running = false;
				return;
			}
			let settings = me.host.settings.lock().unwrap().clone();
			let r = me.host.prepare(&settings).await;
			let mut st = me.st.lock().unwrap();
			st.prep_running = false;
			if let Err(e) = r {
				st.prep_stage = "failed".into();
				st.prep_error = Some(e.clone());
				drop(st);
				log::warn(format!("开服准备没有完成：{e}（开服时会重试）"));
				me.send_readiness();
			}
		});
	}

	fn on_stage(&self, stage: &str) {
		{
			let mut st = self.st.lock().unwrap();
			if st.prep_stage == "done" {
				return; // later starts prepare again; the card stays folded away
			}
			st.prep_stage = stage.into();
		}
		self.send_readiness();
	}

	fn send_readiness(&self) {
		self.post("readiness", json!({ "items": self.readiness_items() }));
	}

	/// The 开局 page's checklist: the game, the server components, the game files.
	fn readiness_items(&self) -> Value {
		let st = self.st.lock().unwrap();
		let order = ["components", "sync", "done"];
		let at = |s: &str| order.iter().position(|x| *x == s);
		let state_of = |step: &str| -> &str {
			if st.prep_stage == "failed" {
				return if st.prep_error.is_some() && step == "components" { "fail" } else { "todo" };
			}
			match (at(&st.prep_stage), at(step)) {
				(Some(a), Some(b)) if a > b => "ok",
				_ if st.prep_stage == step => "busy",
				_ => "todo",
			}
		};
		let item = |label: &str, state: &str, detail: String| json!({ "label": label, "state": state, "detail": detail });
		if st.prep_stage == "notfound" {
			return json!([
				item("游戏目录", "fail", if cfg!(windows) { "没有自动找到，在「设置」里填 Deadlock 目录，或开服时选择" } else { "没有找到，在「设置」里填 Deadlock 目录（SteamCMD 下载到的位置）" }.into()),
				item("服务器组件", "todo", String::new()),
				item("同步游戏文件", "todo", String::new()),
			]);
		}
		let client = self.host.client_dir().map(|p| p.display().to_string()).unwrap_or_default();
		let comp = state_of("components");
		let sync = state_of("sync");
		json!([
			item("游戏目录", if st.prep_stage == "idle" { "busy" } else { "ok" }, client),
			item("服务器组件", comp, match comp {
				"ok" => if cfg!(windows) { "Deadworks 和 .NET 运行时已就绪" } else { "Wine、Deadworks 和 .NET 运行时已就绪" }.into(),
				"busy" => "下载和检查 Deadworks、.NET 运行时（第一次约 40 MB）".into(),
				"fail" => format!("失败：{}（开服时会重试）", st.prep_error.clone().unwrap_or_default()),
				_ => "等待中".into(),
			}),
			item("同步游戏文件", sync, match sync {
				"ok" => "完成".into(),
				"busy" => if cfg!(windows) { "从你的 Deadlock 链接游戏文件，不下载也不占额外空间" } else { "从 Deadlock 目录链接游戏文件，不复制也不占额外空间" }.into(),
				_ => "等待中".into(),
			}),
		])
	}

	// ── Server ─────────────────────────────────────────────────────

	fn set_state(&self, state: &str, detail: Option<String>) {
		{
			let mut st = self.st.lock().unwrap();
			st.state = state.into();
			st.detail = detail.clone();
		}
		self.post("state", json!({ "state": state, "detail": detail }));
	}

	async fn start_server(self: Arc<Self>, mode: Value, room: Value) {
		// Reserve the start before writing any room or mode settings.
		let run = {
			let mut st = self.st.lock().unwrap();
			if st.state != "stopped" && st.state != "failed" {
				return;
			}
			st.run += 1;
			st.state = "preparing".into();
			st.detail = None;
			st.run
		};
		self.post("state", json!({ "state": "preparing", "detail": null }));
		let _op = self.server_ops.lock().await;
		{
			let st = self.st.lock().unwrap();
			if st.run != run || st.state != "preparing" {
				return;
			}
		}
		if let Err(e) = self.save_room(&room) {
			self.set_state("failed", Some(e));
			return;
		}
		{
			let mut ms = self.modes.lock().unwrap();
			if !ms.update(|next| next.selected = mode["id"].as_str().map(str::to_string)) {
				self.status("无法保存开局选择，请检查玩法库。");
			}
		}
		#[cfg(windows)]
		if self.shell.is_some() && self.host.client_dir().is_none() {
			if let Err(e) = self.ask_deadlock_dir().await {
				log::error(e);
				self.set_state("failed", None);
				return;
			}
		}
		let r = async {
			let settings = self.host.settings.lock().unwrap().clone();
			self.host.prepare(&settings).await?;
			self.apply_mode(&mode, &settings)?;
			let map = LOBBY_MAP.to_owned();
			self.host.launch(run, settings, modes::pack_options(&mode).as_ref()).await?;
			Ok::<_, String>(map)
		}
		.await;
		match r {
			Ok(map) => {
				self.st.lock().unwrap().current_mode = Some(mode.clone());
				self.post("current", Self::current_message(Some(&mode)));
				self.set_state("loading", Some(map));
			}
			Err(e) => {
				log::error(e);
				self.set_state("failed", None);
			}
		}
	}

	/// The Windows app, when Steam's libraries don't have Deadlock: the host picks the folder.
	#[cfg(windows)]
	async fn ask_deadlock_dir(&self) -> Result<(), String> {
		log::warn("没有自动找到 Deadlock，请选择 Deadlock 安装目录（包含 game 文件夹的那一层）");
		loop {
			let picked = tokio::task::spawn_blocking(|| crate::win::pick_folder("选择 Deadlock 安装目录（包含 game 文件夹的那一层）"))
				.await
				.unwrap()
				.ok_or("已取消")?;
			// The folder itself, or the one above when game\ (or something in it) was picked.
			let found = picked.ancestors().take(3).find(|d| crate::steam::is_deadlock_dir(d)).map(PathBuf::from);
			match found {
				Some(dir) => {
					log::ok(dir.display().to_string());
					self.host.update_settings(|s| s.deadlock_dir = Some(dir.display().to_string()))?;
					return Ok(());
				}
				None => log::warn(format!("{} 不是 Deadlock 目录（里面应该有 game 文件夹），请重新选择", picked.display())),
			}
		}
	}

	fn apply_mode(&self, mode: &Value, settings: &crate::settings::Settings) -> Result<(), String> {
		modes::apply(&self.host.plugin_config().ok_or("找不到插件配置文件")?, mode, settings)?;
		log::ok(format!("玩法：{}", mode["title"].as_str().unwrap_or("")));
		Ok(())
	}

	async fn stop_server(self: Arc<Self>) {
		let _op = self.server_ops.lock().await;
		if !self.host.running() {
			if self.st.lock().unwrap().state == "preparing" { self.set_state("stopped", None); }
			return;
		}
		self.set_state("stopping", None);
		self.host.stop().await;
	}

	async fn switch_mode(self: Arc<Self>, mode: Value) {
		let _op = self.server_ops.lock().await;
		if !self.host.running() || self.st.lock().unwrap().state != "running" {
			return;
		}
		if self.st.lock().unwrap().current_mode.as_ref().and_then(modes::pack_options) != modes::pack_options(&mode) {
			self.status("更改乱斗或圣诞商店设置需要重新开服。");
			return;
		}
		let settings = self.host.settings.lock().unwrap().clone();
		if let Err(e) = self.apply_mode(&mode, &settings) {
			self.status(&format!("切换玩法失败：{e}"));
			log::error(format!("切换玩法失败：{e}"));
			return;
		}
		let duplicate = format!("citadel_allow_duplicate_heroes {}", modes::duplicate_heroes(&mode) as i32);
		let commands = ["dw_reloadconfig Chaoslock", &duplicate, "chaos_restart"];
		for command in commands {
			if let Err(e) = self.host.mode_command(command).await {
				let message = format!("玩法切换未确认（{command}）：{e}。请检查对局后再重试。");
				log::error(&message);
				self.status(&message);
				self.st.lock().unwrap().current_mode = None;
				self.post("current", json!({ "mode": null }));
				let _ = self.map.send(msg("live", json!({ "live": null })));
				return;
			}
		}
		self.st.lock().unwrap().match_start = Instant::now();
		{
			let mut ms = self.modes.lock().unwrap();
			if !ms.update(|next| next.selected = mode["id"].as_str().map(str::to_string)) {
				self.status("无法保存开局选择，请检查玩法库。");
			}
		}
		self.st.lock().unwrap().current_mode = Some(mode.clone());
		self.post("current", Self::current_message(Some(&mode)));
		self.status(&format!("已切换到「{}」，返回等待阶段", mode["title"].as_str().unwrap_or("")));
	}

	fn on_connect(self: &Arc<Self>, address: String, join: String) {
		let mode = {
			let mut st = self.st.lock().unwrap();
			st.connect = Some(join.clone());
			st.match_start = Instant::now();
			st.current_mode.clone()
		};
		let map = self.st.lock().unwrap().detail.clone();
		self.set_state("running", map);
		self.request_replays(false);
		self.post("connect", json!({ "command": join }));
		*self.live_state.lock().unwrap() = None;
		self.post_live(None);
		log::ok(format!("服务器已就绪！朋友加入地址：{address}"));
		if let Some(mode) = mode {
			let me = self.clone();
			let id = self.st.lock().unwrap().run;
			tokio::spawn(async move {
				let _op = me.server_ops.lock().await;
				let current = me.st.lock().unwrap().current_mode.clone();
				if me.host.active(id) && current.as_ref() == Some(&mode) {
					let command = format!("citadel_allow_duplicate_heroes {}", modes::duplicate_heroes(&mode) as i32);
					if let Err(e) = me.host.command(&command).await { log::error(format!("命令失败：{e}")); }
				}
			});
		}
	}

	fn on_exited(&self, code: i32) {
		log::warn(format!("服务器已退出（退出码 {code}）。如果不是你手动停止的，请到「设置」保存日志发给开发者。"));
		{
			let mut st = self.st.lock().unwrap();
			st.connect = None;
			st.current_mode = None;
		}
		self.set_state("stopped", None);
		self.request_replays(false);
		self.post("current", json!({ "mode": null }));
		let _ = self.map.send(msg("live", json!({ "live": null })));
	}

	async fn network(&self, action: &str, region: Option<&str>) -> Result<Value, String> {
		use crate::network;
		let _op = self.server_ops.lock().await;
		let active = self.host.running_sdr();
		if action == "region" {
			let previous = self.host.settings.lock().unwrap().relay.clone();
			let code = region.filter(|s| network::valid_region(s)).ok_or("无效的中继地区")?;
			if active == Some(true) {
				let out = self.host.diagnostic(&network::region_command(code)).await?;
				if network::region_value(&out) != Some(code) {
					return Err("未能确认中继设置，请重试".into());
				}
			}
			if let Err(e) = self.host.update_settings(|s| s.relay = code.to_owned()) {
				if active == Some(true) {
					let reset = self.host.diagnostic(&network::region_command(&previous)).await;
					if reset.as_deref().ok().and_then(network::region_value) != Some(previous.as_str()) {
						return Err("未能保存或还原中继地区，请重新选择。".into());
					}
				}
				return Err(e);
			}
			self.post("relay", json!({"region":code}));
			return Ok(json!(code));
		}
		if active.is_none() { return Err("请先开服".into()); }
		match action {
			"probe" => network::relays(&self.host.diagnostic("net_print_sdr_ping_times").await?),
			"stats" => {
				let out = self.host.diagnostic("net_status;net_connections_stats").await?;
				if !out.contains("Net status") && !out.contains("Socket '") {
					return Err("暂未收到连接统计".into());
				}
				let state = self.live_state.lock().unwrap();
				Ok(network::connections(&out, state.as_ref().unwrap_or(&Value::Null)))
			}
			_ => Err("无效的网络操作".into()),
		}
	}

	async fn run(&self, command: &str) {
		let _op = self.server_ops.lock().await;
		let command = room_command(command.trim());
		if command.is_empty() || !self.host.running() {
			return;
		}
		match self.host.command(command).await {
			Ok(()) if matches!(command, "chaos_restart" | "dw_chaos_restart") => self.st.lock().unwrap().match_start = Instant::now(),
			Err(e) => log::error(format!("命令失败：{e}")),
			_ => {}
		}
	}

	// ── Log and live state ─────────────────────────────────────────

	fn flush(&self) {
		let d = log::drain();
		if let Some(p) = d.progress {
			self.post("progress", json!({ "text": p }));
		}
		if !d.state_lines.is_empty() {
			for line in &d.state_lines {
				self.take_state(line);
			}
			if self.map.receiver_count() > 0 {
				let live = self.live_state.lock().unwrap().clone();
				if let Some(state) = live.as_ref().filter(|s| s["networkOnly"] != true) {
					self.post_live(Some(state));
				}
			}
		}
		if d.entries.is_empty() {
			return;
		}
		{
			let mut all = self.all.lock().unwrap();
			all.extend(d.entries.iter().cloned());
			while all.len() > MAX_ENTRIES {
				all.pop_front();
			}
		}
		for batch in d.entries.chunks(2000) {
			self.post("log", json!({ "entries": batch }));
		}
	}

	/// Takes in one of the plugin's state lines. A full state (once a second) replaces the last one;
	/// it leaves out the zipline nodes (null) while they haven't changed. A quick state (between
	/// full ones) has only the players and troopers.
	fn take_state(&self, line: &str) {
		match serde_json::from_str::<Value>(line) {
			Ok(mut s) => {
				if let Some(map @ ("dl_hideout" | "dl_midtown")) = s["map"].as_str() {
					let mut st = self.st.lock().unwrap();
					if st.state == "running" && st.detail.as_deref() != Some(map) {
						st.detail = Some(map.to_owned());
						st.match_start = Instant::now();
						self.post("stageMap", json!({ "map": map }));
					}
				}
				let mut last = self.live_state.lock().unwrap();
				if s["quick"].as_bool() == Some(true) {
					if let Some(last) = last.as_mut() {
						for key in ["players", "troopers"] {
							last[key] = s[key].take();
						}
					}
					return;
				}
				if s["networkOnly"] != true && s["map"] != LOBBY_MAP && s["zipNodes"].is_null() {
					if let Some(prev) = last.as_mut().filter(|prev| prev["map"] == s["map"]) {
						s["zipNodes"] = prev["zipNodes"].take();
					}
				}
				*last = Some(s);
			}
			// Once: a line that never parses would otherwise leave the page empty without a word.
			Err(e) if !self.bad_state_line.swap(true, std::sync::atomic::Ordering::Relaxed) => {
				let tail: String = line.chars().rev().take(80).collect::<Vec<_>>().into_iter().rev().collect();
				log::warn(format!("插件的对局数据无法解析（{e}，长度 {}，结尾：{tail}）", line.len()));
			}
			Err(_) => {}
		}
	}

	/// The 对局 page's data. Without a state line (the server sleeps while nobody is on it, and the
	/// plugin with it) the page still gets the mode, map and time, marked idle.
	fn post_live(&self, s: Option<&Value>) {
		if self.map.receiver_count() == 0 { return; }
		let st = self.st.lock().unwrap();
		let Some(mode) = st.current_mode.as_ref().filter(|_| st.state == "running") else { return };
		let empty = json!({});
		let s = s.unwrap_or(&empty);
		let list = |key: &str| if s[key].is_array() { s[key].clone() } else { json!([]) };
		let mut players = list("players");
		for row in players.as_array_mut().unwrap() {
			if let Some(fields) = row.as_object_mut() { fields.remove("peer"); }
		}
		let live = json!({
			"mode": mode["id"],
			"map": s["map"].as_str().or(st.detail.as_deref()).unwrap_or(LOBBY_MAP),
			"uptime": st.match_start.elapsed().as_secs(),
			"idle": s.get("players").is_none(),
			"bounds": s["bounds"],
			"players": players,
			"event": s["main"],
			"room": s["room"],
			"next": s["next"],
			"nextTotal": s["nextTotal"],
			"paused": s["paused"],
			"bonus": list("bonus"),
			"troopers": list("troopers"),
			"camps": list("camps"),
			"mapMarkers": s["mapMarkers"],
			"zipNodes": list("zipNodes"),
			"eventVaults": list("eventVaults"),
			"objectives": list("objectives"),
		});
		drop(st);
		let _ = self.map.send(msg("live", json!({ "live": live })));
	}


	// ── Recordings ─────────────────────────────────────────────────

	/// An existing demo in the server's replays folder, by its bare name.
	pub fn replay_file(&self, name: &str) -> Option<PathBuf> {
		if !crate::replays::valid_name(name) {
			return None;
		}
		let file = crate::replays::dir(&self.host.server_dir()?).join(name);
		file.is_file().then_some(file)
	}

	pub fn watch_replays(&self) -> watch::Receiver<()> {
		let receiver = self.replay_watch.subscribe();
		self.request_replays(false);
		receiver
	}

	fn request_replays(&self, tidy: bool) {
		if tidy { self.replay_tidy.store(true, std::sync::atomic::Ordering::Relaxed); }
		self.replay_refresh.notify_one();
	}

	fn send_replays(&self, reply: &Reply) {
		let snapshot = self.replays_sent.lock().unwrap().clone();
		if !snapshot.is_empty() { let _ = reply.send(snapshot); }
		else { self.request_replays(false); }
	}

	fn replays_message(&self) -> String {
		let record = self.host.settings.lock().unwrap().record;
		let list = self.host.server_dir().map(|d| self.replay_index.lock().unwrap().list(&crate::replays::dir(&d))).unwrap_or_default();
		// Still being written: unfinished (no length yet) and touched in the last half minute.
		let now = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0);
		let running = self.host.recording_enabled();
		let recording = list.iter().find(|r| running.is_some() && r.seconds.is_none() && now.saturating_sub(r.modified) < 30).map(|r| r.name.clone());
		// runningRecords: what the running server was started with (the switch applies at the next start).
		let days = self.host.settings.lock().unwrap().replay_days;
		msg("replays", json!({ "record": record, "keepDays": days, "runningRecords": running, "recording": recording, "list": list }))
	}

	/// Sends the 录像 list when it changed; `tidy` removes old recordings first.
	fn refresh_replays(&self, tidy: bool) {
		if tidy && let Some(d) = self.host.server_dir() && let Some(root) = d.parent()
			&& self.host.claim_server(root).is_ok() {
			let settings = self.host.settings.lock().unwrap();
			if settings.retention_confirmed(&self.host.paths.settings()) {
				crate::replays::tidy(&crate::replays::dir(&d), settings.replay_days);
			}
		}
		let m = self.replays_message();
		let mut sent = self.replays_sent.lock().unwrap();
		if *sent != m {
			*sent = m.clone();
			drop(sent);
			let _ = self.out.send(m);
		}
	}

	/// The whole log as text, for the 保存日志 download.
	pub fn log_text(&self) -> String {
		let all = self.all.lock().unwrap();
		let mut out = String::new();
		for e in all.iter() {
			let mark = match e.k {
				log::Kind::Step => "▶ ",
				log::Kind::Ok => "✔ ",
				log::Kind::Warn => "! ",
				log::Kind::Error => "✘ ",
				_ => "",
			};
			out.push_str(mark);
			out.push_str(&e.t);
			out.push('\n');
		}
		out
	}

	pub fn deadlock_dir(&self) -> Option<PathBuf> {
		self.host.client_dir()
	}
}

/// "20261118-153012" (UTC), for file names.
fn timestamp() -> String {
	stamp(std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0) as i64)
}

fn stamp(secs: i64) -> String {
	let (days, rem) = (secs.div_euclid(86400), secs.rem_euclid(86400));
	// Civil date from days since 1970-01-01 (Howard Hinnant's algorithm).
	let z = days + 719_468;
	let era = z.div_euclid(146_097);
	let doe = z - era * 146_097;
	let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146_096) / 365;
	let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
	let mp = (5 * doy + 2) / 153;
	let d = doy - (153 * mp + 2) / 5 + 1;
	let m = if mp < 10 { mp + 3 } else { mp - 9 };
	let y = yoe + era * 400 + i64::from(m <= 2);
	format!("{y:04}{m:02}{d:02}-{:02}{:02}{:02}", rem / 3600, rem / 60 % 60, rem % 60)
}

#[cfg(test)]
mod tests {
	#[test]
	fn direct_map_restarts_use_ready_room() {
		for cmd in ["changelevel dl_midtown", "map dl_hideout", "MAP \"dl_midtown\""] {
			assert_eq!(super::room_command(cmd), "chaos_restart");
		}
		for cmd in ["status", "chaos_restart 25", "echo map dl_midtown", "chaos_map 1"] {
			assert_eq!(super::room_command(cmd), cmd);
		}
	}

	#[test]
	fn memory_warning_requires_sustained_pressure_and_recovery() {
		use super::*;
		let mut watch = MemoryWatch::default();
		let t = Instant::now();
		let low = Some((800, 16384));
		assert!(!watch.update(t, low));
		assert!(!watch.update(t + Duration::from_secs(25), None));
		assert!(!watch.update(t + Duration::from_secs(30), low));
		assert!(watch.update(t + Duration::from_secs(60), low));
		assert!(!watch.update(t + Duration::from_secs(95), low));
		assert!(!watch.update(t + Duration::from_secs(100), Some((4096, 16384))));
		assert!(!watch.update(t + Duration::from_secs(105), low));
		assert!(watch.update(t + Duration::from_secs(135), low));
	}

	#[tokio::test]
	async fn live_updates_are_private_to_visible_overviews() {
		use super::*;
		let base = std::env::temp_dir().join(format!("chaoslock-map-test-{}", crate::fsx::random_hex(8)));
		crate::settings::Settings { deadlock_dir: Some(base.join("absent-game").display().to_string()), ..Default::default() }
			.save(&base.join("settings.json")).unwrap();
		let app = App::new(base.clone(), None);
		{
			let mut st = app.st.lock().unwrap();
			st.current_mode = Some(json!({"id":"match"}));
			st.state = "running".into();
		}
		let watching = app.watch_replays();
		assert_eq!(app.replay_watch.receiver_count(), 1);
		drop(watching);
		assert_eq!(app.replay_watch.receiver_count(), 0);
		let mut other_page = app.subscribe();
		app.take_state(r#"{"networkOnly":true,"players":[{"peer":"private"}]}"#);
		let mut first = app.subscribe_map();
		assert!(first.has_changed().unwrap());
		let idle: Value = serde_json::from_str(&first.borrow_and_update()).unwrap();
		assert_eq!(idle["live"]["idle"], true);
		assert_eq!(idle["live"]["players"], json!([]));
		let mut second = app.subscribe_map();
		assert_eq!(app.map.receiver_count(), 2);
		drop(first);
		let state = json!({"players":[{"slot":1,"peer":"private"}],"mapMarkers":[{"kind":"large","team":3}]});
		app.post_live(Some(&state));
		let snapshot: Value = serde_json::from_str(&second.borrow_and_update()).unwrap();
		assert_eq!(snapshot["live"]["players"], json!([{"slot":1}]));
		assert_eq!(snapshot["live"]["mapMarkers"], state["mapMarkers"]);
		assert!(other_page.try_recv().is_err());
		app.take_state(r#"{"map":"dl_midtown","zipNodes":[[1,2]]}"#);
		app.take_state(r#"{"map":"dl_hideout","room":{"phase":"practice"},"players":[]}"#);
		assert_eq!(app.st.lock().unwrap().detail.as_deref(), Some("dl_hideout"));
		assert!(app.live_state.lock().unwrap().as_ref().unwrap()["zipNodes"].is_null());
		app.take_state(r#"{"networkOnly":true,"map":"dl_midtown","players":[]}"#);
		assert_eq!(app.st.lock().unwrap().detail.as_deref(), Some("dl_midtown"));
		drop(second);
		assert_eq!(app.map.receiver_count(), 0);
		app.post_live(None);
		assert_eq!(*app.map.borrow(), snapshot.to_string());
		let _ = std::fs::remove_dir_all(base);
	}

	#[tokio::test]
	async fn room_bot_settings_are_separate_and_survive_old_panels() {
		use super::*;
		let base = std::env::temp_dir().join(format!("chaoslock-bots-{}", crate::fsx::random_hex(8)));
		std::fs::create_dir_all(&base).unwrap();
		let file = base.join("settings.json");
		std::fs::write(&file, r#"{"maxPlayers":10}"#).unwrap();
		let app = App::new(base.clone(), None);
		assert_eq!(app.host.settings.lock().unwrap().bots.amber, 0);
		app.save_room(&json!({"bots":{"amber":5,"difficulty":"hard"}, "brawlBots":{"sapphire":3}})).unwrap();
		app.save_room(&json!({"maxPlayers":7})).unwrap();
		for invalid in [json!({"bots":{"amber":-1}}), json!({"bots":{"difficulty":"expert"}}), json!({"brawlBots":{"sapphire":5}})] {
			assert!(app.save_room(&invalid).is_err());
		}
		let s = crate::settings::Settings::load(&file);
		assert_eq!((s.bots.amber, s.brawl_bots.sapphire, s.max_players), (5, 3, 7));
		assert_eq!(s.bots.difficulty, crate::settings::BotLevel::Hard);
		assert_eq!(s.brawl_bots.difficulty, crate::settings::BotLevel::Medium);
		let _ = std::fs::remove_dir_all(base);
	}

	#[tokio::test]
	async fn delete_acknowledges_the_request_and_protects_the_running_mode() {
		use super::*;
		let base = std::env::temp_dir().join(format!("chaoslock-library-test-{}", crate::fsx::random_hex(8)));
		crate::settings::Settings { deadlock_dir: Some(base.join("absent-game").display().to_string()), ..Default::default() }
			.save(&base.join("settings.json")).unwrap();
		let app = App::new(base.clone(), None);
		let mut events = app.subscribe();
		let (reply, mut errors) = mpsc::unbounded_channel();
		let current = json!({"id":"live"});
		app.st.lock().unwrap().current_mode = Some(current.clone());
		{
			let mut modes = app.modes.lock().unwrap();
			modes.upsert(&current);
			modes.upsert(&json!({"id":"other"}));
		}
		app.handle(json!({"type":"deleteMode","id":"live","request":"a"}), &reply);
		let denied: Value = serde_json::from_str(&errors.try_recv().unwrap()).unwrap();
		assert_eq!(denied["type"], "modeError");
		assert_eq!(denied["request"], "a");
		app.handle(json!({"type":"deleteMode","id":"other","request":"b"}), &reply);
		let ack: Value = serde_json::from_str(&events.try_recv().unwrap()).unwrap();
		assert_eq!(ack["request"], "b");
		assert_eq!(ack["custom"], json!([current]));
		assert!(ack.get("edit").is_none());
		let _ = std::fs::remove_dir_all(base);
	}

	#[tokio::test]
	async fn concurrent_starts_reserve_one_instance_before_saving_room() {
		use super::*;
		let base = std::env::temp_dir().join(format!("chaoslock-start-test-{}", crate::fsx::random_hex(8)));
		let settings = crate::settings::Settings {
			deadlock_dir: Some(base.join("absent-game").display().to_string()),
			..Default::default()
		};
		settings.save(&base.join("settings.json")).unwrap();
		let app = App::new(base.clone(), None);
		let mut events = app.subscribe();
		// Pause preparation while two panels submit different rooms.
		let gate = app.server_ops.lock().await;
		let first = tokio::spawn(app.clone().start_server(json!({"id":"first"}), json!({"password":"first-room"})));
		tokio::time::timeout(Duration::from_secs(2), async {
			loop {
				let message: Value = serde_json::from_str(&events.recv().await.unwrap()).unwrap();
				if message["type"] == "state" && message["state"] == "preparing" { break; }
			}
		}).await.unwrap();
		app.clone().start_server(json!({"id":"second"}), json!({"password":"second-room"})).await;
		assert_eq!(app.st.lock().unwrap().run, 1);
		drop(gate);
		first.await.unwrap();
		assert_eq!(app.host.settings.lock().unwrap().password, "first-room");
		assert_eq!(app.st.lock().unwrap().state, "failed"); // fixture deliberately has no game
		std::fs::remove_dir_all(base).unwrap();
	}

	#[test]
	fn running_pack_is_independent_of_library_edits() {
		use super::*;
		let live = json!({"id":"a","base":"streetBrawl","brawl":{"Hands":3,"ChristmasMode":false,"BrokerWeights":{"x":50}}});
		let mut edited = live.clone();
		edited["brawl"]["Hands"] = json!(5);
		assert_eq!(App::current_message(Some(&live))["pack"],json!({"Hands":3}));
		assert_ne!(App::current_message(Some(&live)),App::current_message(Some(&edited)));
	}

	#[test]
	fn stamp() {
		assert_eq!(super::stamp(0), "19700101-000000");
		assert_eq!(super::stamp(951_782_400), "20000229-000000"); // a leap day
		assert_eq!(super::stamp(1_795_003_217), "20261118-120017");
	}
}
