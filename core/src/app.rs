//! What the page talks to: the same JSON messages the Windows app's window handles
//! (ChaoslockServer/WebWindow.cs; ui/app.js lists them), over a WebSocket. Several pages may be
//! open at once: answers to one page's `ready` go to that page, everything else to all of them.

use crate::host::{self, Event, Host};
use crate::images::GameImages;
use crate::log::{self, Entry};
use crate::modes::{self, ModeStore};
use serde_json::{Value, json};
use std::collections::VecDeque;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};
use tokio::sync::{broadcast, mpsc};

const MAX_ENTRIES: usize = 60_000;

struct State {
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
	st: Mutex<State>,
	/// Every line, for the log download and for pages opened later.
	all: Mutex<VecDeque<Entry>>,
}

pub type Reply = mpsc::UnboundedSender<String>;

fn msg(kind: &str, mut fields: Value) -> String {
	fields["type"] = json!(kind);
	fields.to_string()
}

impl App {
	pub fn new(data: PathBuf) -> Arc<App> {
		let (tx, mut rx) = mpsc::unbounded_channel();
		let host = Host::new(data, tx);
		let app = Arc::new(App {
			modes: Mutex::new(ModeStore::load(host.paths.modes())),
			host,
			images: GameImages::new(),
			out: broadcast::channel(1024).0,
			st: Mutex::new(State {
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
		});
		let me = app.clone();
		tokio::spawn(async move {
			while let Some(e) = rx.recv().await {
				match e {
					Event::Stage(s) => me.on_stage(s),
					Event::Connect(c) => me.on_connect(c),
					Event::Exited(code) => me.on_exited(code),
				}
			}
		});
		let me = app.clone();
		tokio::spawn(async move {
			let mut tick = tokio::time::interval(Duration::from_millis(100));
			let mut n = 0u32;
			loop {
				tick.tick().await;
				me.flush();
				n += 1;
				if n % 100 == 0 {
					me.images.tidy();
				}
			}
		});
		log::info(format!("服务器文件放在独立目录（{}），不会修改 Deadlock 游戏目录。", app.host.paths.data.display()));
		app.start_auto_prepare();
		app
	}

	pub fn subscribe(&self) -> broadcast::Receiver<String> {
		self.out.subscribe()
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
			"command" => {
				let me = self.clone();
				let text = m["text"].as_str().unwrap_or("").to_string();
				tokio::spawn(async move { me.run(&text).await });
			}
			"player" => {
				let slot = m["slot"].as_i64().unwrap_or(-1);
				let cmd = if m["act"] == "kick" { format!("chaos_kick {slot}") } else { format!("chaos_team {slot}") };
				let me = self.clone();
				tokio::spawn(async move { me.run(&cmd).await });
			}
			"open" => self.open(m["what"].as_str().unwrap_or("")),
			"saveRoom" => self.save_room(&m["room"]),
			"saveSettings" => {
				let d = &m["data"];
				let name = d["name"].as_str().unwrap_or("").trim().to_string();
				if !crate::settings::cfg_safe(&name) {
					self.post("serverStatus", json!({ "text": "服务器名称不能包含英文双引号或换行" }));
					return;
				}
				{
					let mut st = s.settings.lock().unwrap();
					st.name = if name.is_empty() { "Chaoslock".into() } else { name };
					if let Some(p) = d["port"].as_u64() {
						st.port = p.clamp(1025, 65535) as u16;
					}
					let dir = d["deadlockDir"].as_str().unwrap_or("").trim();
					st.deadlock_dir = (!dir.is_empty()).then(|| dir.to_string());
				}
				s.save_settings();
				let text = if s.running() { "设置已保存，重启服务器后生效" } else { "设置已保存" };
				self.post("serverStatus", json!({ "text": text }));
				let stage = self.st.lock().unwrap().prep_stage.clone();
				if stage == "notfound" || stage == "failed" {
					self.start_auto_prepare();
				}
			}
			"setDevMode" => {
				s.settings.lock().unwrap().dev_mode = m["on"].as_bool().unwrap_or(false);
				s.save_settings();
			}
			"checkUpdates" => {
				self.post("serverStatus", json!({ "text": format!("当前版本 v{}。服务器版暂不自动更新：替换 chaoslock 程序文件后重启服务即可。", env!("CARGO_PKG_VERSION")) }));
			}
			"saveMode" => {
				let mode = &m["mode"];
				{
					let mut ms = self.modes.lock().unwrap();
					ms.upsert(mode);
					ms.save();
				}
				// quiet: saved from the 开局 panel, so the 玩法 page keeps whatever it has open.
				let message = if m["quiet"].as_bool() == Some(true) {
					self.modes_message(None, None)
				} else {
					let status = if m["edit"].as_bool() == Some(true) { "已复制，可以开始修改" } else { "已保存" };
					self.modes_message(mode["id"].as_str(), Some(status))
				};
				let _ = self.out.send(message);
			}
			"resetMode" => {
				let id = m["id"].as_str().unwrap_or("");
				{
					let mut ms = self.modes.lock().unwrap();
					ms.reset(id);
					ms.save();
				}
				let _ = self.out.send(self.modes_message(Some(id), Some("已恢复默认")));
			}
			"deleteMode" => {
				{
					let mut ms = self.modes.lock().unwrap();
					ms.delete(m["id"].as_str().unwrap_or(""));
					ms.save();
				}
				let _ = self.out.send(self.modes_message(Some("chaos"), None));
			}
			// copy, saveLog and links are done by the page itself; there's no window to close.
			_ => {}
		}
	}

	fn send_everything(&self, reply: &Reply) {
		let send = |kind: &str, fields: Value| {
			let _ = reply.send(msg(kind, fields));
		};
		send("versions", json!({ "app": env!("CARGO_PKG_VERSION"), "plugin": plugin_version() }));
		let s = self.host.settings.lock().unwrap().clone();
		send(
			"settings",
			json!({ "data": {
				"name": s.name, "password": s.password, "map": s.map, "maxPlayers": s.max_players,
				"sdr": s.sdr, "port": s.port, "deadlockDir": s.deadlock_dir.unwrap_or_default(), "devMode": s.dev_mode,
			}}),
		);
		let _ = reply.send(self.modes_message(None, None));
		let _ = reply.send(msg("readiness", json!({ "items": self.readiness_items() })));
		let st = self.st.lock().unwrap();
		send("state", json!({ "state": st.state, "detail": st.detail }));
		if let Some(c) = &st.connect {
			send("connect", json!({ "command": c }));
		}
		send("current", json!({ "mode": st.current_mode.as_ref().and_then(|m| m["id"].as_str()) }));
		drop(st);
		let all = self.all.lock().unwrap();
		let recent: Vec<&Entry> = all.iter().skip(all.len().saturating_sub(4000)).collect();
		if !recent.is_empty() {
			send("log", json!({ "entries": recent }));
		}
	}

	fn modes_message(&self, edit: Option<&str>, status: Option<&str>) -> String {
		let ms = self.modes.lock().unwrap();
		let mut m = json!({ "custom": ms.custom, "adjusted": ms.adjusted, "selected": ms.selected });
		if let Some(e) = edit {
			m["edit"] = json!(e);
		}
		if let Some(s) = status {
			m["status"] = json!(s);
		}
		msg("modes", m)
	}

	fn save_room(&self, room: &Value) {
		if !room.is_object() {
			return;
		}
		let password = room["password"].as_str().unwrap_or("");
		if !crate::settings::cfg_safe(password) {
			self.status("密码不能包含英文双引号或换行");
			return;
		}
		{
			let mut s = self.host.settings.lock().unwrap();
			s.map = room["map"].as_str().filter(|m| !m.is_empty() && m.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'_')).unwrap_or("dl_midtown").into();
			if let Some(n) = room["maxPlayers"].as_u64() {
				s.max_players = n.clamp(1, 32) as u32;
			}
			s.password = password.into();
			if let Some(sdr) = room["sdr"].as_bool() {
				s.sdr = sdr;
			}
		}
		self.host.save_settings();
	}

	fn open(&self, what: &str) {
		let path = match what {
			"config" => Some(self.host.paths.plugin_config()),
			"serverDir" => Some(self.host.paths.data.clone()),
			"gameDir" => self.host.client_dir(),
			_ => None,
		};
		match path {
			Some(p) => self.status(&format!("在服务器上：{}", p.display())),
			None if what == "gameDir" => self.status("没有找到 Deadlock 目录"),
			None => {}
		}
	}

	// ── Getting ready ──────────────────────────────────────────────

	// Getting the server ready starts by itself, so the first start doesn't wait for it; the 开局
	// page shows how far it got.
	fn start_auto_prepare(self: &Arc<Self>) {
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
			let r = me.host.prepare().await;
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
				item("找到 Deadlock", "fail", "没有找到，在「设置」里填 Deadlock 目录（SteamCMD 下载到的位置）".into()),
				item("服务器组件", "todo", "找到 Deadlock 后自动准备".into()),
				item("同步游戏文件", "todo", "找到 Deadlock 后自动准备".into()),
			]);
		}
		let client = self.host.client_dir().map(|p| p.display().to_string()).unwrap_or_default();
		let comp = state_of("components");
		let sync = state_of("sync");
		json!([
			item("找到 Deadlock", if st.prep_stage == "idle" { "busy" } else { "ok" }, client),
			item("服务器组件", comp, match comp {
				"ok" => "Wine、Deadworks 和 .NET 运行时已就绪".into(),
				"busy" => "下载和检查 Deadworks、.NET 运行时（第一次约 40 MB）".into(),
				"fail" => format!("失败：{}（开服时会重试）", st.prep_error.clone().unwrap_or_default()),
				_ => "等待中".into(),
			}),
			item("同步游戏文件", sync, match sync {
				"ok" => "完成".into(),
				"busy" => "从 Deadlock 目录链接游戏文件，不复制也不占额外空间".into(),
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
		{
			let st = self.st.lock().unwrap();
			if st.state != "stopped" && st.state != "failed" {
				return;
			}
		}
		self.save_room(&room);
		{
			let mut ms = self.modes.lock().unwrap();
			ms.selected = mode["id"].as_str().map(str::to_string);
			ms.save();
		}
		self.set_state("preparing", None);
		let r = async {
			self.host.prepare().await?;
			self.apply_mode(&mode)?;
			self.host.launch().await
		}
		.await;
		match r {
			Ok(()) => {
				self.st.lock().unwrap().current_mode = Some(mode.clone());
				self.post("current", json!({ "mode": mode["id"] }));
				let map = self.host.settings.lock().unwrap().map.clone();
				self.set_state("loading", Some(map));
			}
			Err(e) => {
				log::error(e);
				self.set_state("failed", None);
			}
		}
	}

	fn apply_mode(&self, mode: &Value) -> Result<(), String> {
		modes::apply(&self.host.paths.plugin_config(), mode)?;
		log::ok(format!("玩法：{}", mode["title"].as_str().unwrap_or("")));
		Ok(())
	}

	async fn stop_server(self: Arc<Self>) {
		if !self.host.running() {
			return;
		}
		self.set_state("stopping", None);
		self.host.stop().await;
	}

	async fn switch_mode(self: Arc<Self>, mode: Value) {
		if !self.host.running() {
			return;
		}
		if let Err(e) = self.apply_mode(&mode) {
			log::error(format!("切换玩法失败：{e}"));
			return;
		}
		{
			let mut ms = self.modes.lock().unwrap();
			ms.selected = mode["id"].as_str().map(str::to_string);
			ms.save();
		}
		self.run("dw_reloadconfig Chaoslock").await;
		self.run(&format!("citadel_allow_duplicate_heroes {}", modes::duplicate_heroes(&mode) as i32)).await;
		self.run("chaos_restart").await;
		self.st.lock().unwrap().current_mode = Some(mode.clone());
		self.post("current", json!({ "mode": mode["id"] }));
		self.status(&format!("已切换到「{}」，比赛重新开始", mode["title"].as_str().unwrap_or("")));
	}

	fn on_connect(self: &Arc<Self>, cmd: String) {
		let mode = {
			let mut st = self.st.lock().unwrap();
			st.connect = Some(cmd.clone());
			st.match_start = Instant::now();
			st.current_mode.clone()
		};
		let map = self.host.settings.lock().unwrap().map.clone();
		self.set_state("running", Some(map));
		self.post("connect", json!({ "command": cmd }));
		log::ok(format!("服务器已就绪！朋友加入命令：{cmd}"));
		if let Some(mode) = mode {
			let me = self.clone();
			tokio::spawn(async move { me.run(&format!("citadel_allow_duplicate_heroes {}", modes::duplicate_heroes(&mode) as i32)).await });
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
		self.post("current", json!({ "mode": null }));
		self.post("live", json!({ "live": null }));
	}

	async fn run(&self, command: &str) {
		let command = command.trim();
		if command.is_empty() || !self.host.running() {
			return;
		}
		if command.ends_with("chaos_restart") {
			self.st.lock().unwrap().match_start = Instant::now();
		}
		if let Err(e) = self.host.command(command).await {
			log::error(format!("命令失败：{e}"));
		}
	}

	// ── Log and live state ─────────────────────────────────────────

	fn flush(&self) {
		let d = log::drain();
		if let Some(p) = d.progress {
			self.post("progress", json!({ "text": p }));
		}
		if let Some(line) = d.state_line {
			self.send_live(&line);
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

	/// The plugin's state line, reshaped for the 对局 page.
	fn send_live(&self, line: &str) {
		let st = self.st.lock().unwrap();
		let Some(mode) = st.current_mode.as_ref().filter(|_| st.state == "running") else { return };
		let Ok(s) = serde_json::from_str::<Value>(line) else { return }; // cut short; another comes in 2 s
		let live = json!({
			"mode": mode["id"],
			"map": s["map"].as_str().map(str::to_string).unwrap_or_else(|| self.host.settings.lock().unwrap().map.clone()),
			"uptime": st.match_start.elapsed().as_secs(),
			"players": if s["players"].is_array() { s["players"].clone() } else { json!([]) },
			"event": s["main"],
			"next": s["next"],
			"bonus": if s["bonus"].is_array() { s["bonus"].clone() } else { json!([]) },
		});
		drop(st);
		self.post("live", json!({ "live": live }));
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

/// The plugin's version, from the version resource in its DLL ("FileVersion" in UTF-16).
fn plugin_version() -> String {
	let key: Vec<u8> = "FileVersion\0".encode_utf16().flat_map(u16::to_le_bytes).collect();
	let dll = host::PLUGIN_DLL;
	let Some(at) = dll.windows(key.len()).position(|w| w == key.as_slice()) else { return "?".into() };
	let mut i = at + key.len();
	i += (4 - i % 4) % 4; // the value is 32-bit aligned
	let mut v = String::new();
	while i + 1 < dll.len() {
		let c = u16::from_le_bytes([dll[i], dll[i + 1]]);
		if c == 0 {
			break;
		}
		v.push(char::from_u32(c as u32).unwrap_or('?'));
		i += 2;
	}
	// 0.9.45.0 → 0.9.45
	v.strip_suffix(".0").map(str::to_string).unwrap_or(v)
}
