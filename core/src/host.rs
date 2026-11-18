//! Prepares and runs one Deadworks server under Wine: link the game into a server folder, install
//! Deadworks, the .NET runtime and the plugin, start it with its output piped here, and send
//! commands over RCON.
//!
//! The game install is only ever read: the server runs from a tree of per-file symlinks into it
//! (the way the Deadworks docker image does it), and everything Deadworks, the plugin or the engine
//! write lands in that tree as real files.

use crate::log;
use crate::rcon::Rcon;
use crate::settings::Settings;
use std::collections::HashSet;
use std::net::{IpAddr, Ipv4Addr, SocketAddr, UdpSocket};
use std::path::{Path, PathBuf};
use std::process::Stdio;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use tokio::io::{AsyncBufReadExt, BufReader};
use tokio::sync::mpsc::UnboundedSender;

const PLUGIN_NAME: &str = "Chaoslock";
const SERVER_CFG: &str = "chaos_server.cfg";
pub const PLUGIN_DLL: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/Chaoslock.dll"));
pub const PLUGIN_CONFIG: &[u8] = include_bytes!("../../configs/Chaoslock/Chaoslock.jsonc");

/// What the host tells the app about.
pub enum Event {
	/// Which part of prepare is running: "components", "sync", then "done".
	Stage(&'static str),
	/// What players type to join, once the server is up.
	Connect(String),
	/// The server process ended (stopped, crashed or closed).
	Exited(i32),
}

pub struct Paths {
	pub data: PathBuf,
}

impl Paths {
	pub fn settings(&self) -> PathBuf { self.data.join("settings.json") }
	pub fn modes(&self) -> PathBuf { self.data.join("modes.json") }
	fn tree(&self) -> PathBuf { self.data.join("server") }
	fn win64(&self) -> PathBuf { self.tree().join("game/bin/win64") }
	pub fn plugin_config(&self) -> PathBuf { self.win64().join(format!("configs/{PLUGIN_NAME}/{PLUGIN_NAME}.jsonc")) }
	fn prefix(&self) -> PathBuf { self.data.join("wineprefix") }
	fn steamworks(&self) -> PathBuf { self.data.join("steamworks") }
}

pub fn is_deadlock_dir(dir: &Path) -> bool {
	dir.join("game/citadel/gameinfo.gi").is_file() && dir.join("game/bin/win64").is_dir()
}

/// The Deadlock folder: the one set in settings, else the usual SteamCMD and Steam places.
pub fn find_deadlock(settings: &Settings) -> Option<PathBuf> {
	if let Some(d) = settings.deadlock_dir.as_deref().filter(|d| !d.is_empty()) {
		let d = PathBuf::from(d);
		return is_deadlock_dir(&d).then_some(d);
	}
	let home = PathBuf::from(std::env::var_os("HOME")?);
	[
		"deadlock",
		"Deadlock",
		"Steam/steamapps/common/Deadlock",
		".steam/steamcmd/steamapps/common/Deadlock",
		"steamcmd/steamapps/common/Deadlock",
		".local/share/Steam/steamapps/common/Deadlock",
		".steam/steam/steamapps/common/Deadlock",
	]
	.iter()
	.map(|p| home.join(p))
	.find(|d| is_deadlock_dir(d))
}

struct Wine {
	wine: PathBuf,
	wineserver: PathBuf,
	prefix: PathBuf,
}

fn which(name: &str) -> Option<PathBuf> {
	std::env::split_paths(&std::env::var_os("PATH")?).map(|d| d.join(name)).find(|p| p.is_file())
}

impl Wine {
	fn find(settings: &Settings, prefix: PathBuf) -> Result<Wine, String> {
		let wine = match settings.wine.as_deref().filter(|w| !w.is_empty()) {
			Some(w) => PathBuf::from(w),
			None => which("wine").ok_or("没有找到 Wine。请先安装（Debian/Ubuntu：sudo apt install wine wine64），或在 settings.json 的 wine 里填 wine 的路径")?,
		};
		if !wine.is_file() {
			return Err(format!("Wine 路径无效：{}", wine.display()));
		}
		let wineserver = wine.with_file_name("wineserver");
		let wineserver = if wineserver.is_file() { wineserver } else { which("wineserver").ok_or("没有找到 wineserver")? };
		Ok(Wine { wine, wineserver, prefix })
	}

	fn command(&self, program: &Path) -> tokio::process::Command {
		let mut c = tokio::process::Command::new(program);
		c.env("WINEPREFIX", &self.prefix)
			.env("WINEARCH", "win64")
			.env("WINEDEBUG", "-all")
			.env("WINEDLLOVERRIDES", "mshtml,winemenubuilder.exe=d")
			// Without a full ICU in Wine, .NET quits at start; Windows' NLS functions work under Wine.
			.env("DOTNET_SYSTEM_GLOBALIZATION_USENLS", "1");
		c
	}

	/// A plain 64-bit prefix, made once (~30 s).
	async fn init(&self) -> Result<(), String> {
		if self.prefix.join("system.reg").exists() {
			return Ok(());
		}
		log::status("创建 Wine 环境（只需一次，约半分钟）");
		// mscoree only off for this: keeps wineboot from installing wine-mono. It must be on at run
		// time, Wine's loader maps every managed assembly through it.
		let mut c = self.command(&self.wine);
		c.args(["wineboot", "--init"]).env("WINEDLLOVERRIDES", "mscoree,mshtml=").stdin(Stdio::null()).stdout(Stdio::null()).stderr(Stdio::null());
		c.status().await.map_err(|e| format!("Wine 无法运行：{e}"))?;
		self.command(&self.wineserver).arg("-w").status().await.map_err(|e| e.to_string())?;
		if !self.prefix.join("system.reg").exists() {
			return Err("Wine 环境创建失败".into());
		}
		Ok(())
	}

	/// Ends everything running in the prefix: the server belongs to the wineserver, not to us.
	async fn kill(&self) {
		let _ = self.command(&self.wineserver).arg("-k").status().await;
	}
}

fn windows_path(p: &Path) -> String {
	format!("Z:{}", p.to_string_lossy().replace('/', "\\"))
}

struct Running {
	stopped: Arc<AtomicBool>,
}

#[derive(Default)]
struct Ready {
	client: Option<PathBuf>,
	dotnet: Option<PathBuf>,
}

pub struct Host {
	pub paths: Paths,
	pub settings: Mutex<Settings>,
	events: UnboundedSender<Event>,
	ready: Mutex<Ready>,
	running: Mutex<Option<Running>>,
	connect: Mutex<Option<String>>,
	rcon: tokio::sync::Mutex<Option<Rcon>>,
	rcon_password: String,
	prepare_gate: tokio::sync::Mutex<()>,
}

impl Host {
	pub fn new(data: PathBuf, events: UnboundedSender<Event>) -> Arc<Host> {
		let paths = Paths { data };
		let settings = Settings::load(&paths.settings());
		let pw_file = paths.data.join("rcon_password");
		let rcon_password = std::fs::read_to_string(&pw_file).ok().map(|s| s.trim().to_string()).filter(|s| s.len() >= 16).unwrap_or_else(|| {
			let pw = crate::fsx::random_hex(18);
			let _ = crate::fsx::write_atomic(&pw_file, pw.as_bytes());
			private(&pw_file);
			pw
		});
		Arc::new(Host {
			paths,
			settings: Mutex::new(settings),
			events,
			ready: Mutex::new(Ready::default()),
			running: Mutex::new(None),
			connect: Mutex::new(None),
			rcon: tokio::sync::Mutex::new(None),
			rcon_password,
			prepare_gate: tokio::sync::Mutex::new(()),
		})
	}

	pub fn save_settings(&self) {
		if let Err(e) = self.settings.lock().unwrap().save(&self.paths.settings()) {
			log::error(format!("settings.json 保存失败：{e}"));
		}
	}

	pub fn running(&self) -> bool {
		self.running.lock().unwrap().is_some()
	}

	pub fn client_dir(&self) -> Option<PathBuf> {
		self.ready.lock().unwrap().client.clone().or_else(|| find_deadlock(&self.settings.lock().unwrap()))
	}

	fn wine(&self) -> Result<Wine, String> {
		Wine::find(&self.settings.lock().unwrap(), self.paths.prefix())
	}

	// ── Prepare ────────────────────────────────────────────────────

	/// Everything up to launching. Only one runs at a time.
	pub async fn prepare(self: &Arc<Self>) -> Result<(), String> {
		let _gate = self.prepare_gate.lock().await;
		log::step("查找 Deadlock");
		let settings = self.settings.lock().unwrap().clone();
		let client = find_deadlock(&settings).ok_or("没有找到 Deadlock。用 SteamCMD 下载后，在「设置」里填 Deadlock 目录（包含 game 文件夹的那一层）")?;
		log::ok(client.display().to_string());
		std::fs::create_dir_all(&self.paths.data).map_err(|e| e.to_string())?;

		let _ = self.events.send(Event::Stage("components"));
		log::step("检查 Wine");
		let wine = self.wine()?;
		log::ok(wine.wine.display().to_string());

		log::step("准备 .NET 运行时");
		let cache = self.paths.data.join("dotnet");
		let dotnet = tokio::task::spawn_blocking(move || crate::downloads::ensure_dotnet(&cache)).await.unwrap()?;
		log::ok(dotnet.file_name().unwrap().to_string_lossy().to_string());

		log::step("准备 Deadworks");
		let cache = self.paths.data.join("deadworks");
		let (tag, release) = tokio::task::spawn_blocking(move || crate::downloads::ensure_deadworks(&cache)).await.unwrap()?;
		log::ok(tag);

		log::step("准备 Wine 环境");
		wine.init().await?;
		let steamclient = self.steamclient(&client).await?;
		log::ok(format!("Steam 组件：{}", steamclient.display()));

		let _ = self.events.send(Event::Stage("sync"));
		log::step("链接游戏文件到服务器目录");
		let (tree, sdr, s) = (self.paths.tree(), settings.sdr, settings.clone());
		let pw = self.rcon_password.clone();
		let client2 = client.clone();
		tokio::task::spawn_blocking(move || build_tree(&client2, &tree, &release, &steamclient, sdr, &s, &pw)).await.unwrap()?;
		log::ok("完成");

		let mut r = self.ready.lock().unwrap();
		r.client = Some(client);
		r.dotnet = Some(dotnet);
		drop(r);
		log::status("");
		let _ = self.events.send(Event::Stage("done"));
		Ok(())
	}

	/// Windows' steamclient64.dll, which the server needs to sign in to Steam (no Steam client
	/// under Wine). It's the Steamworks SDK Redist (app 1007, no account needed); fetched with
	/// SteamCMD when it's on PATH.
	async fn steamclient(&self, client: &Path) -> Result<PathBuf, String> {
		let home = PathBuf::from(std::env::var_os("HOME").unwrap_or_default());
		let candidates = [
			self.paths.steamworks(),
			client.parent().map(|p| p.join("Steamworks SDK Redist")).unwrap_or_default(),
			home.join(".local/share/Steam/legacycompat"),
			home.join(".steam/steam/legacycompat"),
		];
		if let Some(dir) = candidates.iter().find(|d| d.join("steamclient64.dll").is_file()) {
			return Ok(dir.clone());
		}
		let target = self.paths.steamworks();
		if let Some(steamcmd) = which("steamcmd").or_else(|| which("steamcmd.sh")) {
			log::status("用 SteamCMD 下载 Steam 组件（Steamworks SDK Redist）");
			let status = tokio::process::Command::new(steamcmd)
				.args(["+@sSteamCmdForcePlatformType", "windows", "+force_install_dir"])
				.arg(&target)
				.args(["+login", "anonymous", "+app_update", "1007", "+quit"])
				.stdin(Stdio::null())
				.stdout(Stdio::null())
				.stderr(Stdio::null())
				.status()
				.await;
			if status.is_ok() && target.join("steamclient64.dll").is_file() {
				return Ok(target);
			}
		}
		Err(format!(
			"没有找到 Steam 组件 steamclient64.dll。用 SteamCMD 下载：steamcmd +@sSteamCmdForcePlatformType windows +force_install_dir {} +login anonymous +app_update 1007 +quit",
			target.display()
		))
	}

	// ── Run ────────────────────────────────────────────────────────

	pub async fn launch(self: &Arc<Self>) -> Result<(), String> {
		let dotnet = self.ready.lock().unwrap().dotnet.clone().ok_or("还没有准备好")?;
		let settings = self.settings.lock().unwrap().clone();
		*self.connect.lock().unwrap() = None;
		*self.rcon.lock().await = None;
		let wine = self.wine()?;
		// A server left over from a crash (of ours or of this program) keeps the port.
		wine.kill().await;
		if !port_free(settings.port).await {
			return Err(format!("UDP 端口 {} 被其他程序占用（可能是另一个服务器）。关掉它，或在「设置」里换一个端口。", settings.port));
		}

		let win64 = self.paths.win64();
		let mut c = wine.command(&wine.wine);
		c.arg("deadworks.exe")
			.args(server_args(&settings))
			.current_dir(&win64)
			.env("DOTNET_ROOT", windows_path(&dotnet))
			.stdin(Stdio::null())
			.stdout(Stdio::piped())
			.stderr(Stdio::piped());
		let mut child = c.spawn().map_err(|e| format!("服务器启动失败：{e}"))?;
		let stopped = Arc::new(AtomicBool::new(false));
		*self.running.lock().unwrap() = Some(Running { stopped: stopped.clone() });
		log::ok("服务器已启动，正在加载地图…");

		let (out, err) = (child.stdout.take().unwrap(), child.stderr.take().unwrap());
		let me = self.clone();
		tokio::spawn(async move { me.read_output(out).await });
		let me = self.clone();
		tokio::spawn(async move { me.read_output(err).await });
		let me = self.clone();
		tokio::spawn(async move {
			let code = child.wait().await.ok().and_then(|s| s.code()).unwrap_or(-1);
			// Whatever the engine left behind in the prefix goes with it.
			if let Ok(w) = me.wine() {
				w.kill().await;
			}
			*me.running.lock().unwrap() = None;
			*me.rcon.lock().await = None;
			let _ = me.events.send(Event::Exited(code));
		});
		let me = self.clone();
		tokio::spawn(async move {
			tokio::time::sleep(std::time::Duration::from_secs(600)).await;
			if me.running() && !stopped.load(Ordering::Relaxed) && me.connect.lock().unwrap().is_none() {
				log::warn("等了 10 分钟仍没取到连接地址。在命令框输入 status，找 steamid 那一行的 [A:1:…]");
			}
		});
		Ok(())
	}

	async fn read_output(self: Arc<Self>, pipe: impl tokio::io::AsyncRead + Unpin) {
		let mut r = BufReader::new(pipe);
		let mut buf = Vec::new();
		loop {
			buf.clear();
			match r.read_until(b'\n', &mut buf).await {
				Ok(0) | Err(_) => return,
				Ok(_) => {}
			}
			let line = String::from_utf8_lossy(&buf);
			let line = line.trim_end_matches(['\r', '\n']);
			// Without a console for stdin the engine complains about it every tick.
			if line.is_empty() || line.contains("CTextConsoleWin::GetLine") {
				continue;
			}
			self.on_output(line);
		}
	}

	fn on_output(self: &Arc<Self>, line: &str) {
		log::server(line);
		// Plugin load results are easy to miss among thousands of lines; call them out.
		if let Some(i) = line.find("[PluginLoader] Failed to load") {
			log::error(format!("插件加载失败，事件不会生效：{}。请导出日志发给开发者。", &line[i + 15..]));
		} else if line.contains("[Chaos] Loaded with") {
			log::ok("Chaoslock 插件已加载");
		} else if line.contains("Failed to find signature") || line.contains("Failed to find patch signature") {
			log::error("Deadworks 还不支持这个版本的游戏（游戏刚更新过）。等 Deadworks 发布新版本后重新开服。");
		}
		// Logged once the server has signed in to Steam, i.e. when it can take players.
		if line.contains("ServerSteamID") && self.connect.lock().unwrap().is_none() {
			let sdr = self.settings.lock().unwrap().sdr;
			if sdr {
				if let Some(id) = sdr_id(line) {
					self.announce(format!("connect {id}"));
				}
			} else {
				let me = self.clone();
				tokio::spawn(async move { me.announce_public_address().await });
			}
		}
	}

	/// The server works out its public address itself (status: "udp/ip : 10.0.0.5:27015 (public
	/// 203.0.113.7:27015)"); that's what players outside need.
	async fn announce_public_address(self: Arc<Self>) {
		let port = self.settings.lock().unwrap().port;
		for _ in 0..10 {
			if let Ok(out) = self.exec("status").await {
				if let Some(addr) = out.lines().find(|l| l.contains("udp/ip")).and_then(|l| l.split("(public ").nth(1)).and_then(|s| s.split(')').next()) {
					self.announce(format!("connect {addr}"));
					return;
				}
			}
			tokio::time::sleep(std::time::Duration::from_secs(3)).await;
		}
		log::warn("没有取到服务器的公网地址，先显示本机地址；如果在云服务器上，请用它的公网 IP");
		self.announce(format!("connect {}:{port}", lan_ip().map(|i| i.to_string()).unwrap_or_else(|| "你的公网IP".into())));
	}

	fn announce(&self, connect: String) {
		let mut c = self.connect.lock().unwrap();
		if c.is_some() {
			return;
		}
		*c = Some(connect.clone());
		let pw = self.settings.lock().unwrap().password.clone();
		let _ = self.events.send(Event::Connect(if pw.is_empty() { connect } else { format!("password {pw}; {connect}") }));
	}

	/// Sends a console command; what it prints goes to the log. Deadworks registers plugin
	/// commands for the console as `dw_<name>`, so a bare `chaos_…` gets the prefix added.
	pub async fn command(&self, command: &str) -> Result<(), String> {
		let mut command = command.trim().to_string();
		if command.is_empty() {
			return Ok(());
		}
		if command.starts_with("chaos_") {
			command = format!("dw_{command}");
		}
		log::show_all_for(2.5);
		log::server(format!("> {command}"));
		let out = self.exec(&command).await?;
		for l in out.lines().filter(|l| !l.trim().is_empty()) {
			log::server(l);
		}
		Ok(())
	}

	async fn exec(&self, command: &str) -> Result<String, String> {
		if !self.running() {
			return Err("服务器没有在运行".into());
		}
		let mut rcon = self.rcon.lock().await;
		for attempt in 0..2 {
			if rcon.is_none() {
				*rcon = Some(Rcon::connect(self.rcon_addr(), &self.rcon_password).await.map_err(|e| format!("连接服务器控制台失败：{e}"))?);
			}
			match rcon.as_mut().unwrap().exec(command).await {
				Ok(out) => return Ok(out),
				Err(e) => {
					*rcon = None; // reconnect once: the server may have restarted its listener
					if attempt == 1 {
						return Err(e);
					}
				}
			}
		}
		unreachable!()
	}

	/// The engine listens for RCON on the machine's main address, not on loopback.
	fn rcon_addr(&self) -> SocketAddr {
		SocketAddr::new(lan_ip().unwrap_or(IpAddr::V4(Ipv4Addr::LOCALHOST)), self.settings.lock().unwrap().port)
	}

	/// Asks the server to quit, then ends it if it hasn't after a few seconds.
	pub async fn stop(&self) {
		let Some(stopped) = self.running.lock().unwrap().as_ref().map(|r| r.stopped.clone()) else { return };
		stopped.store(true, Ordering::Relaxed);
		log::step("停止服务器");
		let _ = tokio::time::timeout(std::time::Duration::from_secs(5), self.exec("quit")).await;
		for _ in 0..20 {
			if !self.running() {
				return;
			}
			tokio::time::sleep(std::time::Duration::from_millis(500)).await;
		}
		if let Ok(w) = self.wine() {
			w.kill().await;
		}
	}
}

/// Same flags the official Deadworks launcher uses, plus -usercon for RCON.
fn server_args(s: &Settings) -> Vec<String> {
	let mut a: Vec<String> = ["-dedicated", "-console", "-insecure", "-allow_no_lobby_connect", "-usercon", "-maxplayers"].map(String::from).to_vec();
	a.push(s.max_players.to_string());
	if s.sdr {
		a.push("-nomaster".into());
	}
	a.extend(
		[
			"+hostport", &s.port.to_string(),
			"+tv_citadel_auto_record", "0",
			"+spec_replay_enable", "0",
			"+tv_enable", "0",
			"+citadel_upload_replay_enabled", "0",
			"+exec", SERVER_CFG,
			"+map", &s.map,
		]
		.map(String::from),
	);
	a
}

/// "[A:1:570253314:51555]" from "SV:  ServerSteamID=[A:1:570253314:51555] (90293420156608514)."
fn sdr_id(line: &str) -> Option<&str> {
	let start = line.find("[A:1:")?;
	let end = start + line[start..].find(']')? + 1;
	let inner = &line[start + 5..end - 1];
	inner.split(':').all(|p| !p.is_empty() && p.bytes().all(|b| b.is_ascii_digit())).then(|| &line[start..end])
}

pub fn lan_ip() -> Option<IpAddr> {
	let s = UdpSocket::bind("0.0.0.0:0").ok()?;
	s.connect("192.0.2.1:9").ok()?; // picks the default route; sends nothing
	s.local_addr().ok().map(|a| a.ip())
}

async fn port_free(port: u16) -> bool {
	for _ in 0..10 {
		if UdpSocket::bind(("0.0.0.0", port)).is_ok() {
			return true;
		}
		tokio::time::sleep(std::time::Duration::from_millis(500)).await;
	}
	false
}

fn private(file: &Path) {
	#[cfg(unix)]
	{
		use std::os::unix::fs::PermissionsExt;
		let _ = std::fs::set_permissions(file, std::fs::Permissions::from_mode(0o600));
	}
}

// ── The server's tree ──────────────────────────────────────────────

/// Never linked from the game: player mods, and what Deadworks or Chaoslock provide.
const EXCLUDED: &[&str] = &[
	"game/citadel/addons/",
	"game/bin/win64/managed/",
	"game/bin/win64/configs/",
	"game/bin/win64/logs/",
	"game/citadel/gameinfo.gi",
];

#[cfg(unix)]
fn build_tree(client: &Path, tree: &Path, release: &Path, steamclient: &Path, sdr: bool, s: &Settings, rcon_password: &str) -> Result<(), String> {
	use std::os::unix::fs::symlink;
	let io = |e: std::io::Error| e.to_string();

	// Release files win over the game's (deadworks.exe, its DLLs).
	let release_files: HashSet<String> = walk(release).into_iter().filter(|r| r.starts_with("game/")).collect();

	// Links are rebuilt on every start (~4000, well under a second), so files a game update added
	// or removed follow. Real files in the tree belong to the server and stay.
	for rel in walk(tree) {
		let p = tree.join(&rel);
		if let Ok(target) = std::fs::read_link(&p) {
			if target.starts_with(client) || !p.exists() {
				let _ = std::fs::remove_file(&p);
			}
		}
	}
	let mut linked = 0;
	for rel in walk(&client.join("game")).into_iter().map(|r| format!("game/{r}")) {
		if EXCLUDED.iter().any(|x| rel.starts_with(x)) || release_files.contains(&rel) {
			continue;
		}
		let dst = tree.join(&rel);
		if dst.symlink_metadata().is_ok() {
			continue;
		}
		std::fs::create_dir_all(dst.parent().unwrap()).map_err(io)?;
		symlink(client.join(&rel), &dst).map_err(io)?;
		linked += 1;
		if linked % 500 == 0 {
			log::status(format!("链接游戏文件 {linked} 个"));
		}
	}
	log::status(format!("链接游戏文件 {linked} 个"));

	// Deadworks, removing what an older release had.
	let state = tree.join(".chaoslock-release.json");
	let previous: Vec<String> = std::fs::read_to_string(&state).ok().and_then(|t| serde_json::from_str(&t).ok()).unwrap_or_default();
	for gone in previous.iter().filter(|r| !release_files.contains(*r)) {
		let _ = std::fs::remove_file(tree.join(gone));
	}
	for rel in &release_files {
		crate::fsx::put_copy(&release.join(rel), &tree.join(rel)).map_err(io)?;
	}
	let mut list: Vec<&String> = release_files.iter().collect();
	list.sort();
	std::fs::write(&state, serde_json::to_string(&list).unwrap()).map_err(io)?;

	let gameinfo = std::fs::read_to_string(client.join("game/citadel/gameinfo.gi")).map_err(io)?;
	crate::fsx::put_file(&tree.join("game/citadel/gameinfo.gi"), crate::gameinfo::render(&gameinfo, sdr)?.as_bytes()).map_err(io)?;

	// Real Steam without a Steam client: steamclient64.dll (and its two helpers) beside the exe.
	let win64 = tree.join("game/bin/win64");
	for f in ["steamclient64.dll", "tier0_s64.dll", "vstdlib_s64.dll"] {
		if steamclient.join(f).is_file() {
			crate::fsx::put_copy(&steamclient.join(f), &win64.join(f)).map_err(io)?;
		}
	}
	crate::fsx::put_file(&win64.join("steam_appid.txt"), b"1422450\n").map_err(io)?;

	log::step("安装 Chaoslock 插件");
	crate::fsx::put_file(&win64.join(format!("managed/plugins/{PLUGIN_NAME}.dll")), PLUGIN_DLL).map_err(io)?;
	// Keep the host's edits: only write the default config the first time.
	let cfg = win64.join(format!("configs/{PLUGIN_NAME}/{PLUGIN_NAME}.jsonc"));
	if !cfg.exists() {
		crate::fsx::put_file(&cfg, PLUGIN_CONFIG).map_err(io)?;
	}
	log::ok("插件已安装");

	let cfg = tree.join("game/citadel/cfg").join(SERVER_CFG);
	crate::fsx::put_file(
		&cfg,
		format!(
			"// Written by Chaoslock on every start.\nhostname \"{}\"\nsv_password \"{}\"\nrcon_password \"{}\"\nsv_pausable 1\n",
			s.name, s.password, rcon_password
		)
		.as_bytes(),
	)
	.map_err(io)?;
	private(&cfg);
	Ok(())
}

/// Every file under `root`, relative and with forward slashes. Symlinked directories aren't followed.
fn walk(root: &Path) -> Vec<String> {
	let mut out = vec![];
	let mut stack = vec![PathBuf::new()];
	while let Some(rel) = stack.pop() {
		let Ok(rd) = std::fs::read_dir(root.join(&rel)) else { continue };
		for e in rd.flatten() {
			let r = rel.join(e.file_name());
			match e.file_type() {
				Ok(t) if t.is_dir() => stack.push(r),
				Ok(_) => out.push(r.to_string_lossy().replace('\\', "/")),
				Err(_) => {}
			}
		}
	}
	out
}

#[cfg(test)]
mod tests {
	#[test]
	fn sdr_id() {
		assert_eq!(super::sdr_id("SV:  ServerSteamID=[A:1:570253314:51555] (90293420156608514)."), Some("[A:1:570253314:51555]"));
		assert_eq!(super::sdr_id("nothing [A:1:x:1]"), None);
	}
}
