//! Prepares and runs one Deadworks server: put the game into a server folder, install Deadworks,
//! the .NET runtime and the plugin, start it with its output piped here, and send it commands.
//!
//! The game install is only ever read. The server runs from a tree of its own that points into
//! it: per-file symlinks on Linux (the way the Deadworks docker image does it), hardlinks on
//! Windows (big read-only files; the rest is copied). Deadworks, the plugin, configs and the
//! edited gameinfo.gi are real files in that tree, never written through a link.
//!
//! Linux runs the (Windows-only) server under Wine and sends commands over RCON. Windows runs it
//! directly and types commands into its hidden console, as the official Deadworks launcher does.

use crate::log;
use crate::settings::Settings;
use crate::steam;
use std::net::{IpAddr, UdpSocket};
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


// All file arguments are relative to the private server tree, also under Wine.
async fn prepare_brawl(runner: &runner::Runner, tree: &Path, dotnet: &Path, options: &serde_json::Value) -> Result<(), String> {
	const FILES: &[(&str, &[u8])] = include!(concat!(env!("OUT_DIR"), "/pack_files.rs"));
	let tool = tree.join("brawl-pack");
	let io = |e: std::io::Error| format!("准备选物资源失败：{e}");
	for (name, bytes) in FILES {
		crate::fsx::put_file(&tool.join(name), bytes).map_err(io)?;
	}
	crate::fsx::put_file(&tool.join("settings.json"), options.to_string().as_bytes()).map_err(io)?;
	let stage = format!("brawl-pack/stage-{}", crate::fsx::random_hex(8));
	#[cfg(windows)]
	let mut cmd = {
		let _ = runner;
		let mut c = tokio::process::Command::new(dotnet.join("dotnet.exe"));
		c.creation_flags(crate::win::CREATE_NO_WINDOW);
		c
	};
	#[cfg(unix)]
	let mut cmd = runner.env(&runner.wine);
	#[cfg(unix)]
	cmd.arg(dotnet.join("dotnet.exe"));
	let result = cmd.current_dir(tree)
		.args(["brawl-pack/StreetBrawlPack.dll", "game/citadel/pak01_dir.vpk", "brawl-pack/settings.json", &stage])
		.kill_on_drop(true).output().await.map_err(io)?;
	let temp = tree.join(stage);
	if !result.status.success() {
		return Err(format!("生成选物配置失败，检查游戏版本与权重设置。{}", String::from_utf8_lossy(&result.stderr).chars().take(380).collect::<String>()));
	}
	let pool = temp.join("pool.json");
	if pool.is_file() {
		crate::fsx::put_copy(&pool, &tree.join("game/bin/win64/configs/Chaoslock/brawl-pool.json")).map_err(io)?;
		let _ = std::fs::remove_file(pool);
	}
	let file = temp.join("pak01_dir.vpk");
	crate::fsx::put_copy(&file, &tree.join("game/chaoslock_brawl/pak01_dir.vpk")).map_err(io)?;
	let _ = std::fs::remove_file(file);
	let _ = std::fs::remove_file(temp.join("lab.json"));
	let _ = std::fs::remove_dir(temp);
	log::ok(format!("选物配置 · {}", String::from_utf8_lossy(&result.stdout).trim()));
	Ok(())
}

/// What the host tells the app about.
pub enum Event {
	/// Which part of prepare is running: "components", "sync", then "done".
	Stage(&'static str),
	/// What players type to join, once the server is up.
	Connect { run: u64, address: String, join: String },
	/// The server process ended (stopped, crashed or closed).
	Exited { run: u64, code: i32 },
}

pub struct Paths {
	/// Settings, modes, updates and (on Linux) everything else.
	pub data: PathBuf,
}

impl Paths {
	pub fn settings(&self) -> PathBuf {
		self.data.join("settings.json")
	}
	pub fn modes(&self) -> PathBuf {
		self.data.join("modes.json")
	}

	/// Where the server's files go (the tree, Deadworks, .NET). On Windows hardlinks only work
	/// within a volume: the data folder when it is on the game's drive, else <game drive>:\Chaoslock.
	pub fn server_root(&self, client: &Path) -> PathBuf {
		#[cfg(windows)]
		{
			use std::path::Component;
			let drive = |p: &Path| match p.components().next() {
				Some(Component::Prefix(x)) => Some(x.as_os_str().to_string_lossy().to_uppercase()),
				_ => None,
			};
			if drive(client) != drive(&self.data) {
				if let Some(d) = drive(client) {
					return crate::windows_data_dir(Path::new(&format!("{d}\\")));
				}
			}
		}
		let _ = client;
		self.data.clone()
	}
}

/// The Deadlock folder: the one set in settings, else Steam's libraries, else (Linux) the usual
/// SteamCMD places.
pub fn find_deadlock(settings: &Settings) -> Option<PathBuf> {
	if let Some(d) = settings.deadlock_dir.as_deref().filter(|d| !d.is_empty()) {
		let d = PathBuf::from(d);
		return steam::is_deadlock_dir(&d).then_some(d);
	}
	if let Some(d) = steam::find_deadlock() {
		return Some(d);
	}
	#[cfg(unix)]
	{
		let home = PathBuf::from(std::env::var_os("HOME")?);
		["deadlock", "Deadlock", "Steam/steamapps/common/Deadlock", ".steam/steamcmd/steamapps/common/Deadlock", "steamcmd/steamapps/common/Deadlock"]
			.iter()
			.map(|p| home.join(p))
			.find(|d| steam::is_deadlock_dir(d))
	}
	#[cfg(not(unix))]
	None
}

#[cfg(unix)]
fn which(name: &str) -> Option<PathBuf> {
	std::env::split_paths(&std::env::var_os("PATH")?).map(|d| d.join(name)).find(|p| p.is_file())
}

// ── How the server process runs ───────────────────────────────────

#[cfg(unix)]
mod runner {
	use super::*;

	/// On a desktop with Steam but no Wine installed: the Wine inside Steam's Proton (Experimental
	/// first, then the newest numbered one, then custom builds such as GE-Proton).
	fn steam_proton() -> Option<PathBuf> {
		let home = PathBuf::from(std::env::var_os("HOME")?);
		let mut found: Vec<(u8, String, PathBuf)> = vec![];
		for (rank, dir) in [
			(0u8, ".local/share/Steam/steamapps/common"),
			(0, ".steam/steam/steamapps/common"),
			(1, ".local/share/Steam/compatibilitytools.d"),
			(1, ".steam/root/compatibilitytools.d"),
		] {
			let Ok(rd) = std::fs::read_dir(home.join(dir)) else { continue };
			for e in rd.flatten() {
				let name = e.file_name().to_string_lossy().to_string();
				let wine = e.path().join("files/bin/wine");
				if name.contains("Proton") && wine.is_file() {
					let rank = if name == "Proton - Experimental" { 0 } else { rank + 1 };
					found.push((rank, name, wine));
				}
			}
		}
		// Names like "Proton 10.0" sort by version well enough as text within a rank.
		found.sort_by(|a, b| a.0.cmp(&b.0).then(b.1.cmp(&a.1)));
		found.into_iter().next().map(|f| f.2)
	}

	pub struct Runner {
		pub wine: PathBuf,
		wineserver: PathBuf,
		prefix: PathBuf,
	}

	impl Runner {
		pub fn find(settings: &Settings, data: &Path) -> Result<Runner, String> {
			let wine = match settings.wine.as_deref().filter(|w| !w.is_empty()) {
				Some(w) => PathBuf::from(w),
				None => which("wine").or_else(steam_proton).ok_or("没有找到 Wine。请先安装（Debian/Ubuntu：sudo apt install wine wine64），或在 settings.json 的 wine 里填 wine 的路径")?,
			};
			if !wine.is_file() {
				return Err(format!("Wine 路径无效：{}", wine.display()));
			}
			let wineserver = wine.with_file_name("wineserver");
			let wineserver = if wineserver.is_file() { wineserver } else { which("wineserver").ok_or("没有找到 wineserver")? };
			Ok(Runner { wine, wineserver, prefix: data.join("wineprefix") })
		}

		pub fn describe(&self) -> String {
			format!("Wine：{}", self.wine.display())
		}

		pub(super) fn env(&self, program: &Path) -> tokio::process::Command {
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
		pub async fn prepare(&self) -> Result<(), String> {
			if self.prefix.join("system.reg").exists() {
				return Ok(());
			}
			log::status("创建 Wine 环境（只需一次，约半分钟）");
			// mscoree only off for this: keeps wineboot from installing wine-mono. It must be on at
			// run time, Wine's loader maps every managed assembly through it.
			let mut c = self.env(&self.wine);
			c.args(["wineboot", "--init"]).env("WINEDLLOVERRIDES", "mscoree,mshtml=").stdin(Stdio::null()).stdout(Stdio::null()).stderr(Stdio::null());
			c.status().await.map_err(|e| format!("Wine 无法运行：{e}"))?;
			self.env(&self.wineserver).arg("-w").status().await.map_err(|e| e.to_string())?;
			if !self.prefix.join("system.reg").exists() {
				return Err("Wine 环境创建失败".into());
			}
			Ok(())
		}

		pub fn server(&self, win64: &Path, dotnet: &Path) -> tokio::process::Command {
			let mut c = self.env(&self.wine);
			c.arg("deadworks.exe")
				.current_dir(win64)
				.env("DOTNET_ROOT", format!("Z:{}", dotnet.to_string_lossy().replace('/', "\\")))
				// States straight to our pipe, not through the engine console (see the Windows runner).
				.env("CHAOSLOCK_STATE_STDOUT", "1")
				.env("CHAOSLOCK_MAP_ON_DEMAND", "1")
				.stdin(Stdio::null());
			c
		}

		/// Called once the process is up.
		pub fn started(&self, _child: &tokio::process::Child) {}

		/// Ends everything running in the prefix: the server belongs to the wineserver, not to us.
		pub async fn kill_all(&self, _win64: &Path) {
			let _ = self.env(&self.wineserver).arg("-k").status().await;
		}
	}
}

#[cfg(windows)]
mod runner {
	use super::*;

	pub struct Runner;

	impl Runner {
		pub fn find(_settings: &Settings, _data: &Path) -> Result<Runner, String> {
			Ok(Runner)
		}

		pub async fn prepare(&self) -> Result<(), String> {
			Ok(())
		}

		/// Same recipe as the official launcher: a hidden console of its own, stdin left on that
		/// console (this program has none, so the handle passed is null) and stdout/stderr on pipes.
		pub fn server(&self, win64: &Path, dotnet: &Path) -> tokio::process::Command {
			crate::win::reset_std_handles();
			let mut c = tokio::process::Command::new(win64.join("deadworks.exe"));
			c.current_dir(win64).env("DOTNET_ROOT", dotnet)
				.env("CHAOSLOCK_STATE_STDOUT", "1")
				.env("CHAOSLOCK_MAP_ON_DEMAND", "1")
				.stdin(Stdio::inherit()).creation_flags(crate::win::CREATE_NO_WINDOW);
			c
		}

		pub fn started(&self, child: &tokio::process::Child) {
			if let Some(h) = child.raw_handle() {
				if !crate::win::bind_to_this_program(h) {
					log::warn("无法把服务器绑定到本程序，关闭本程序时请确认服务器也已停止");
				}
			}
		}
	}
}

use runner::Runner;

// ── The host ──────────────────────────────────────────────────────

struct Running {
	id: u64,
	settings: Settings,
	stopped: AtomicBool,
	announced: AtomicBool,
	#[cfg_attr(unix, allow(dead_code))]
	pid: u32,
}

#[derive(Default)]
struct Ready {
	client: Option<PathBuf>,
	root: Option<PathBuf>,
	dotnet: Option<PathBuf>,
	/// Share a recent completed preflight with other prepares for the same installation.
	warm: Option<Preflight>,
}

#[derive(PartialEq)]
struct GameStamp {
	gameinfo: std::time::SystemTime,
	manifest: Option<std::time::SystemTime>,
}

impl GameStamp {
	fn read(client: &Path) -> Option<Self> {
		let modified = |p: &Path| std::fs::metadata(p).ok()?.modified().ok();
		let gameinfo = modified(&client.join("game/citadel/gameinfo.gi"))?;
		let manifest = client.ancestors().take(4).find_map(|d| modified(&d.join("appmanifest_1422450.acf")));
		Some(Self { gameinfo, manifest })
	}
}

struct Preflight {
	stamp: GameStamp,
	completed: std::time::Instant,
	release: PathBuf,
}

#[cfg(windows)]
struct Capture {
	run: u64,
	begin: String,
	end: String,
	output: Option<String>,
	done: tokio::sync::oneshot::Sender<String>,
}

pub struct Host {
	#[cfg(windows)]
	capture: Mutex<Option<Capture>>,
	pub paths: Paths,
	pub settings: Mutex<Settings>,
	events: UnboundedSender<Event>,
	plugin_ack: tokio::sync::broadcast::Sender<(u64, &'static str)>,
	ready: Mutex<Ready>,
	running: Mutex<Option<Arc<Running>>>,
	prepare_gate: tokio::sync::Mutex<()>,
	server_locks: Mutex<std::collections::HashMap<PathBuf, std::fs::File>>,
	#[cfg(unix)]
	/// One command at a time over RCON.
	rcon: tokio::sync::Mutex<()>,
	#[cfg(unix)]
	rcon_password: String,
	/// Windows: the command typed last, until the server echoes it.
	#[cfg(windows)]
	echo: Mutex<Option<(String, tokio::sync::oneshot::Sender<()>)>>,
	#[cfg(windows)]
	send_gate: tokio::sync::Mutex<()>,
}

impl Host {
	pub fn new(data: PathBuf, events: UnboundedSender<Event>) -> Arc<Host> {
		let paths = Paths { data };
		let settings = Settings::load(&paths.settings());
		Arc::new(Host {
			#[cfg(windows)]
			capture: Mutex::new(None),
			#[cfg(unix)]
			rcon_password: {
				let pw_file = paths.data.join("rcon_password");
				std::fs::read_to_string(&pw_file).ok().map(|s| s.trim().to_string()).filter(|s| s.len() >= 16).unwrap_or_else(|| {
					let pw = crate::fsx::random_hex(18);
					let _ = crate::fsx::write_atomic(&pw_file, pw.as_bytes());
					private(&pw_file);
					pw
				})
			},
			paths,
			settings: Mutex::new(settings),
			events,
			plugin_ack: tokio::sync::broadcast::channel(16).0,
			ready: Mutex::new(Ready::default()),
			running: Mutex::new(None),
			prepare_gate: tokio::sync::Mutex::new(()),
			server_locks: Mutex::new(Default::default()),
			#[cfg(unix)]
			rcon: tokio::sync::Mutex::new(()),
			#[cfg(windows)]
			echo: Mutex::new(None),
			#[cfg(windows)]
			send_gate: tokio::sync::Mutex::new(()),
		})
	}

	pub fn update_settings(&self, change: impl FnOnce(&mut Settings)) -> Result<(), String> {
		let mut current = self.settings.lock().unwrap();
		let mut next = current.clone();
		change(&mut next);
		next.save(&self.paths.settings()).map_err(|e| {
			let message = format!("设置未保存：{e}");
			log::error(message.clone());
			message
		})?;
		*current = next;
		Ok(())
	}

	// The mirror can live on a different drive and be shared by distinct data directories.
	pub fn claim_server(&self, root: &Path) -> Result<(), String> {
		let mut locks = self.server_locks.lock().unwrap();
		if locks.contains_key(root) { return Ok(()); }
		let lock = crate::lock_directory(root, ".server.lock")?;
		#[cfg(windows)]
		if crate::win::server_in(&root.join("server/game/bin/win64")) {
			return Err("此目录中的服务器仍在运行，请先在原窗口停服。".into());
		}
		locks.insert(root.to_owned(), lock);
		Ok(())
	}

	pub fn running(&self) -> bool {
		self.running.lock().unwrap().is_some()
	}

	/// Whether the running server records its matches (the setting it was started with).
	pub fn recording_enabled(&self) -> Option<bool> {
		self.running.lock().unwrap().as_ref().map(|r| r.settings.record)
	}

	pub fn client_dir(&self) -> Option<PathBuf> {
		self.ready.lock().unwrap().client.clone().or_else(|| find_deadlock(&self.settings.lock().unwrap()))
	}

	/// The server's own folder (holds game/), once the game was found.
	pub fn server_dir(&self) -> Option<PathBuf> {
		let root = self.ready.lock().unwrap().root.clone();
		let root = root.or_else(|| self.client_dir().map(|c| self.paths.server_root(&c)))?;
		Some(root.join("server"))
	}

	fn win64(&self) -> Option<PathBuf> {
		self.server_dir().map(|t| t.join("game/bin/win64"))
	}

	pub fn plugin_dir(&self) -> Option<PathBuf> {
		self.win64().map(|w| w.join("managed/plugins"))
	}

	pub fn plugin_config(&self) -> Option<PathBuf> {
		self.win64().map(|w| w.join(format!("configs/{PLUGIN_NAME}/{PLUGIN_NAME}.jsonc")))
	}

	fn runner(&self) -> Result<Runner, String> {
		Runner::find(&self.settings.lock().unwrap(), &self.paths.data)
	}

	// ── Prepare ────────────────────────────────────────────────────

	/// Everything up to launching. Only one runs at a time.
	pub async fn prepare(self: &Arc<Self>, settings: &Settings) -> Result<(), String> {
		let _gate = self.prepare_gate.lock().await;
		log::step("查找 Deadlock");
		let client = find_deadlock(settings).ok_or(if cfg!(windows) {
			"没有找到 Deadlock，在「设置」里填 Deadlock 目录（包含 game 文件夹的那一层）"
		} else {
			"没有找到 Deadlock。用 SteamCMD 下载后，在「设置」里填 Deadlock 目录（包含 game 文件夹的那一层）"
		})?;
		log::ok(client.display().to_string());
		let root = self.paths.server_root(&client);
		self.claim_server(&root)?;
		let stamp = GameStamp::read(&client);
		{
			let mut ready = self.ready.lock().unwrap();
			let warm = ready.warm.as_ref().is_some_and(|p| {
				ready.client.as_ref() == Some(&client)
					&& Some(&p.stamp) == stamp.as_ref()
					&& p.completed.elapsed() < std::time::Duration::from_secs(300)
					&& p.release.join(".complete").is_file()
					&& ready.dotnet.as_ref().is_some_and(|d| d.join(".complete").is_file())
					&& root.join("server/game/bin/win64/deadworks.exe").is_file()
			});
			if warm {
				drop(ready);
				self.ensure_plugin_config(&root.join("server/game/bin/win64"))?;
				return Ok(());
			}
			ready.warm = None;
		}
		std::fs::create_dir_all(&root).map_err(|e| format!("无法创建服务器目录 {}：{e}", root.display()))?;
		log::ok(format!("服务器目录：{}", root.display()));

		let _ = self.events.send(Event::Stage("components"));
		let runner = self.runner()?;
		#[cfg(unix)]
		log::ok(runner.describe());

		log::step("准备 .NET 运行时");
		let cache = root.join("dotnet");
		let dotnet = tokio::task::spawn_blocking(move || crate::downloads::ensure_dotnet(&cache)).await.unwrap()?;
		log::ok(dotnet.file_name().unwrap().to_string_lossy().to_string());

		log::step("准备 Deadworks");
		let cache = root.join("deadworks");
		let (tag, release) = tokio::task::spawn_blocking(move || crate::downloads::ensure_deadworks(&cache)).await.unwrap()?;
		log::ok(tag);

		runner.prepare().await?;
		#[cfg(unix)]
		let steamclient = {
			let s = self.steamclient(&client).await?;
			log::ok(format!("Steam 组件：{}", s.display()));
			s
		};

		let _ = self.events.send(Event::Stage("sync"));
		log::step("同步游戏文件到服务器目录");
		let tree = root.join("server");
		let (c, t, r) = (client.clone(), tree.clone(), release.clone());
		tokio::task::spawn_blocking(move || tree::build(&c, &t, &r)).await.unwrap()?;
		let win64 = tree.join("game/bin/win64");
		#[cfg(unix)]
		install_steamclient(&steamclient, &win64)?;
		log::ok("完成");

		log::step("准备 Chaoslock 插件配置");
		self.ensure_plugin_config(&win64)?;
		if let Some((id, name)) = steam::last_user() {
			if make_admin(&win64, &id, &name) {
				log::ok(format!("已把 {name} 设为服务器管理员"));
			}
		}

		let mut r = self.ready.lock().unwrap();
		r.warm = {
			stamp.filter(|before| Some(before) == GameStamp::read(&client).as_ref())
				.map(|stamp| Preflight { stamp, completed: std::time::Instant::now(), release })
		};
		r.client = Some(client);
		r.root = Some(root);
		r.dotnet = Some(dotnet);
		drop(r);
		log::status("");
		let _ = self.events.send(Event::Stage("done"));
		Ok(())
	}

	fn install_plugin(&self, win64: &Path) -> Result<(), String> {
		let io = |e: std::io::Error| e.to_string();
		let dll = win64.join(format!("managed/plugins/{PLUGIN_NAME}.dll"));
		crate::fsx::put_file(&dll, PLUGIN_DLL).map_err(io)?;
		log::ok("插件已安装");
		Ok(())
	}

	pub(crate) fn ensure_plugin_config(&self, win64: &Path) -> Result<(), String> {
		static CONFIG_INIT: Mutex<()> = Mutex::new(());
		let _guard = CONFIG_INIT.lock().unwrap();
		// Keep the host's edits: only write the default config the first time.
		let cfg = win64.join(format!("configs/{PLUGIN_NAME}/{PLUGIN_NAME}.jsonc"));
		#[cfg(windows)]
		{
			// The old DLL registers the same gameplay hooks. Retire it before installing the new one.
			for ext in ["dll", "pdb"] {
				let old = win64.join("managed/plugins").join(format!("ChaosEventsPlugin.{ext}"));
				if let Err(e) = std::fs::remove_file(&old) {
					if e.kind() != std::io::ErrorKind::NotFound {
						return Err(format!("移除旧插件 {} 失败：{e}", old.display()));
					}
				}
			}
			let old = win64.join("configs/ChaosEventsPlugin/ChaosEventsPlugin.jsonc");
			let marker = cfg.with_file_name("migrated-from-ChaosEventsPlugin");
			if old.is_file() && !marker.exists() {
				let existing = std::fs::read(&cfg);
				let take_old = match existing {
					Ok(data) => data == PLUGIN_CONFIG,
					Err(e) if e.kind() == std::io::ErrorKind::NotFound => true,
					Err(e) => return Err(format!("读取插件配置失败：{e}")),
				};
				if take_old {
					let data = std::fs::read(&old).map_err(|e| e.to_string())?;
					crate::fsx::write_atomic(&cfg, &data).map_err(|e| e.to_string())?;
					log::ok("已迁移 ChaosEventsPlugin 插件配置");
				}
				std::fs::write(marker, []).map_err(|e| e.to_string())?;
			}
		}
		if !cfg.exists() {
			crate::fsx::put_file(&cfg, PLUGIN_CONFIG).map_err(|e| e.to_string())?;
		}
		Ok(())
	}

	fn write_server_cfg(&self, tree: &Path, s: &Settings) -> Result<(), String> {
		#[allow(unused_mut)]
		let mut cfg = format!(
			"// Written by Chaoslock on every start.\nhostname \"{}\"\nsv_password \"{}\"\nsv_pausable 1\n",
			s.name, s.password
		);
		#[cfg(unix)]
		cfg.push_str(&format!("rcon_password \"{}\"\n", self.rcon_password));
		let file = tree.join("game/citadel/cfg").join(SERVER_CFG);
		crate::fsx::put_file(&file, cfg.as_bytes()).map_err(|e| e.to_string())?;
		private(&file);
		Ok(())
	}

	/// Windows' steamclient64.dll, which the server needs to sign in to Steam (no Steam client
	/// under Wine). It's the Steamworks SDK Redist (app 1007, no account needed); fetched with
	/// SteamCMD when it's on PATH.
	#[cfg(unix)]
	async fn steamclient(&self, client: &Path) -> Result<PathBuf, String> {
		let home = PathBuf::from(std::env::var_os("HOME").unwrap_or_default());
		let target = self.paths.data.join("steamworks");
		let candidates = [
			target.clone(),
			client.parent().map(|p| p.join("Steamworks SDK Redist")).unwrap_or_default(),
			home.join(".local/share/Steam/legacycompat"),
			home.join(".steam/steam/legacycompat"),
		];
		if let Some(dir) = candidates.iter().find(|d| d.join("steamclient64.dll").is_file()) {
			return Ok(dir.clone());
		}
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

	pub async fn launch(self: &Arc<Self>, id: u64, settings: Settings, pack: Option<&serde_json::Value>) -> Result<(), String> {
		let (dotnet, root, client) = {
			let r = self.ready.lock().unwrap();
			(r.dotnet.clone().ok_or("还没有准备好")?, r.root.clone().ok_or("还没有准备好")?, r.client.clone().ok_or("还没有准备好")?)
		};
		self.claim_server(&root)?;
		let tree = root.join("server");
		let win64 = tree.join("game/bin/win64");
		#[cfg(windows)]
		if crate::win::server_in(&win64) { return Err("此目录中的服务器仍在运行，请先停服。".into()); }
		let gameinfo = std::fs::read_to_string(client.join("game/citadel/gameinfo.gi")).map_err(|e| e.to_string())?;
		let mut gameinfo = crate::gameinfo::render(&gameinfo, settings.sdr)?;
		self.write_server_cfg(&tree, &settings)?;
		// A cached plugin may have changed since preflight.
		self.install_plugin(&win64)?;
		let runner = self.runner()?;
		#[cfg(unix)]
		runner.kill_all(&win64).await;
		if !port_free(settings.port).await {
			return Err(format!("UDP 端口 {} 被其他程序占用（可能是另一个服务器或游戏）。关掉它，或在「设置」里换一个端口。", settings.port));
		}

		if let Some(options) = pack {
			log::status(if options["Standard"] == true { "读取圣诞商店数据" } else { "读取原版街头乱斗数据" });
			gameinfo = crate::gameinfo::with_brawl(&gameinfo)?;
			prepare_brawl(&runner, &tree, &dotnet, options).await?;
		}
		crate::fsx::put_file(&tree.join("game/citadel/gameinfo.gi"), gameinfo.as_bytes()).map_err(|e| e.to_string())?;
		let mut c = runner.server(&win64, &dotnet);
		c.args(server_args(&settings)).stdout(Stdio::piped()).stderr(Stdio::piped());
		let mut child = c.spawn().map_err(|e| format!("服务器启动失败：{e}"))?;
		runner.started(&child);
		let run = Arc::new(Running { id, settings, stopped: AtomicBool::new(false), announced: AtomicBool::new(false), pid: child.id().unwrap_or(0) });
		*self.running.lock().unwrap() = Some(run.clone());
		log::ok("服务器已启动，正在加载地图…");

		let (out, err) = (child.stdout.take().unwrap(), child.stderr.take().unwrap());
		let me = self.clone();
		let source = run.clone();
		tokio::spawn(async move { me.read_output(out, source).await });
		let me = self.clone();
		let source = run.clone();
		tokio::spawn(async move { me.read_output(err, source).await });
		let me = self.clone();
		tokio::spawn(async move {
			let code = child.wait().await.ok().and_then(|s| s.code()).unwrap_or(-1);
			// Whatever the engine left behind (Wine's processes) goes with it.
			#[cfg(unix)]
			if let Ok(r) = me.runner() {
				r.kill_all(&win64).await;
			}
			*me.running.lock().unwrap() = None;
			let _ = me.events.send(Event::Exited { run: id, code });
		});
		let me = self.clone();
		tokio::spawn(async move {
			tokio::time::sleep(std::time::Duration::from_secs(600)).await;
			if me.active(id) && !run.stopped.load(Ordering::Relaxed) && !run.announced.load(Ordering::Relaxed) {
				log::warn("等了 10 分钟仍没取到连接地址。在命令框输入 status，找 steamid 那一行的 [A:1:…]");
			}
		});
		Ok(())
	}

	pub fn active(&self, id: u64) -> bool {
		self.running.lock().unwrap().as_ref().is_some_and(|r| r.id == id)
	}

	async fn read_output(self: Arc<Self>, pipe: impl tokio::io::AsyncRead + Unpin, run: Arc<Running>) {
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
			if line.is_empty() || line.contains("CTextConsoleWin::GetLine") || line.contains("GetNumberOfConsoleInputEvents") {
				continue;
			}
			if self.active(run.id) {
				self.on_output(line, &run);
			}
		}
	}

	fn on_output(self: &Arc<Self>, line: &str, run: &Arc<Running>) {
		if line.starts_with(log::STATE_PREFIX) {
			log::server(line);
			return;
		}
		#[cfg(windows)]
		if self.capture_diagnostic(run.id, line) { return; }
		self.observe_ack(run.id, line);
		log::server(line);
		// Plugin load results are easy to miss among thousands of lines; call them out.
		if let Some(i) = line.find("[PluginLoader] Failed to load") {
			log::error(format!("插件加载失败，事件不会生效：{}。请导出日志发给开发者。", &line[i + 15..]));
		} else if line.contains("[Chaos] Loaded with") {
			log::ok("Chaoslock 插件已加载");
		} else if line.contains("Failed to find signature") || line.contains("Failed to find patch signature") {
			log::error("Deadworks 还不支持这个版本的游戏（游戏刚更新过）。等 Deadworks 发布新版本后重新开服。");
		}
		#[cfg(windows)]
		{
			let mut echo = self.echo.lock().unwrap();
			if echo.as_ref().is_some_and(|(cmd, _)| line.trim().ends_with(cmd.as_str())) {
				let _ = echo.take().unwrap().1.send(());
			}
		}
		// Logged once the server has signed in to Steam, i.e. when it can take players.
		if line.contains("ServerSteamID") && !run.announced.load(Ordering::Relaxed) {
			let (sdr, port) = (run.settings.sdr, run.settings.port);
			if sdr {
				if let Some(id) = sdr_id(line) {
					self.announce(run, format!("connect {id}"));
				}
			} else if cfg!(unix) {
				let me = self.clone();
				let run = run.clone();
				tokio::spawn(async move { me.announce_public_address(&run).await });
			} else {
				// A PC at home: the address on its network (the host knows their public one).
				self.announce(run, format!("connect {}:{port}", lan_ip().map(|i| i.to_string()).unwrap_or_else(|| "你的公网IP".into())));
			}
		}
	}

	/// The server works out its public address itself (status: "udp/ip : 10.0.0.5:27015 (public
	/// 203.0.113.7:27015)"); that's what players outside need.
	#[cfg_attr(windows, allow(dead_code))]
	async fn announce_public_address(self: Arc<Self>, run: &Running) {
		let port = run.settings.port;
		for _ in 0..10 {
			if !self.active(run.id) || run.stopped.load(Ordering::Relaxed) {
				return;
			}
			if let Ok(out) = self.exec("status").await {
				if let Some(addr) = out.lines().find(|l| l.contains("udp/ip")).and_then(|l| l.split("(public ").nth(1)).and_then(|s| s.split(')').next()) {
					self.announce(run, format!("connect {addr}"));
					return;
				}
			}
			tokio::time::sleep(std::time::Duration::from_secs(3)).await;
		}
		log::warn("没有取到服务器的公网地址，先显示本机地址；如果在云服务器上，请用它的公网 IP");
		self.announce(run, format!("connect {}:{port}", lan_ip().map(|i| i.to_string()).unwrap_or_else(|| "你的公网IP".into())));
	}

	fn announce(&self, run: &Running, address: String) {
		if !self.active(run.id) || run.stopped.load(Ordering::Relaxed) || run.announced.swap(true, Ordering::Relaxed) {
			return;
		}
		let password = &run.settings.password;
		let join = if password.is_empty() { address.clone() } else { format!("password {password}; {address}") };
		let _ = self.events.send(Event::Connect { run: run.id, address, join });
	}

	// The plugin reports a completed reload on stdout and replies to the restart command.
	// With RCON the reply can come back on the socket instead of stdout.
	fn observe_ack(&self, run: u64, line: &str) {
		let ack = if line.contains("[Chaos] Config reloaded:") {
			"dw_reloadconfig Chaoslock"
		} else if line.contains("[Chaos] Restarting ") {
			"chaos_restart"
		} else {
			return;
		};
		let _ = self.plugin_ack.send((run, ack));
	}

	pub async fn mode_command(&self, command: &str) -> Result<(), String> {
		if !matches!(command, "dw_reloadconfig Chaoslock" | "chaos_restart") {
			return self.command(command).await;
		}
		let id = self.running.lock().unwrap().as_ref().map(|r| r.id).ok_or("服务器没有在运行")?;
		let mut ack = self.plugin_ack.subscribe();
		let sent = self.command(command).await;
		let confirmed = tokio::time::timeout(std::time::Duration::from_secs(5), async {
			while let Ok((run, name)) = ack.recv().await {
				if run == id && name == command {
					return true;
				}
			}
			false
		})
		.await;
		if confirmed == Ok(true) {
			Ok(())
		} else {
			sent.and(Err("未收到玩法插件确认，执行结果未知".into()))
		}
	}

	pub fn running_sdr(&self) -> Option<bool> {
		self.running.lock().unwrap().as_ref().map(|r| r.settings.sdr)
	}

	/// Only the panel's fixed diagnostic commands go through here. Do not forward
	/// large connection histograms or raw peer identifiers to the log/websocket.
	pub async fn diagnostic(&self, command: &str) -> Result<String, String> {
		#[cfg(unix)]
		{ self.exec(command).await }
		#[cfg(windows)]
		{
			let id = self.running.lock().unwrap().as_ref().map(|r| r.id).ok_or("服务器没有在运行")?;
			let token = crate::fsx::random_hex(6);
			let begin = format!("CL_B_{token}");
			let end = format!("CL_E_{token}");
			let query = format!("echo {begin};{command};echo {end}");
			let (done, rx) = tokio::sync::oneshot::channel();
			*self.capture.lock().unwrap() = Some(Capture { run: id, begin, end, output: None, done });
			let sent = self.exec(&query).await;
			let result = tokio::time::timeout(std::time::Duration::from_secs(3), rx).await;
			*self.capture.lock().unwrap() = None;
			match result {
				Ok(Ok(text)) => Ok(text),
				_ => sent.and(Err("服务器未返回网络数据".into())),
			}
		}
	}

	#[cfg(windows)]
	fn capture_diagnostic(&self, run: u64, line: &str) -> bool {
		let mut slot = self.capture.lock().unwrap();
		let Some(c) = slot.as_mut().filter(|c| c.run == run) else { return false };
		let text = line.trim();
		if text == c.begin {
			c.output = Some(String::new());
		} else if text == c.end {
			let captured = slot.take().unwrap();
			if let Some(out) = captured.output { let _ = captured.done.send(out); }
		} else if let Some(out) = &mut c.output {
			if line.contains("[Chaos") || line.contains("[deadworks]") { return false; }
			if out.len() < 1024 * 1024 { out.push_str(line); out.push('\n'); }
		} else {
			return false;
		}
		true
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
		#[cfg(unix)]
		{
			// Over RCON the output comes back in the reply only.
			log::server(format!("> {command}"));
			let id = self.running.lock().unwrap().as_ref().map(|r| r.id).ok_or("服务器没有在运行")?;
			let out = self.exec(&command).await?;
			for l in out.lines().filter(|l| !l.trim().is_empty()) {
				self.observe_ack(id, l);
				log::server(l);
			}
		}
		#[cfg(windows)]
		self.exec(&command).await?;
		Ok(())
	}

	/// Internal telemetry control should not change the console log filter.
	pub async fn map_feed(&self, enabled: bool) -> Result<(), String> {
		self.exec(if enabled { "dw_chaos_map 1" } else { "dw_chaos_map 0" }).await.map(|_| ())
	}

	/// Runs a command; on Linux returns its output (on Windows it arrives in the log).
	#[cfg(unix)]
	async fn exec(&self, command: &str) -> Result<String, String> {
		use std::net::{Ipv4Addr, SocketAddr};
		let port = self.running.lock().unwrap().as_ref().map(|r| r.settings.port).ok_or("服务器没有在运行")?;
		// The engine listens for RCON on the machine's main address, not on loopback.
		let addr = SocketAddr::new(lan_ip().unwrap_or(IpAddr::V4(Ipv4Addr::LOCALHOST)), port);
		// One short session per command, as the Deadworks launcher does: on a connection kept open
		// since the server started, plugin commands answered with nothing.
		let _one_at_a_time = self.rcon.lock().await;
		for attempt in 0..2 {
			let mut rcon = crate::rcon::Rcon::connect(addr, &self.rcon_password).await.map_err(|e| format!("连接服务器控制台失败：{e}"))?;
			match rcon.exec(command).await {
				Ok(out) => return Ok(out),
				// Only status is safe to send twice.
				Err(e) if command != "status" || attempt == 1 => return Err(format!("未确认命令执行结果：{e}")),
				Err(_) => {}
			}
		}
		unreachable!()
	}

	/// Types the command into the server's console, one at a time, each waiting briefly for the
	/// server's echo.
	#[cfg(windows)]
	async fn exec(&self, command: &str) -> Result<String, String> {
		let pid = self.running.lock().unwrap().as_ref().map(|r| r.pid).ok_or("服务器没有在运行")?;
		let _gate = self.send_gate.lock().await;
		let (tx, rx) = tokio::sync::oneshot::channel();
		*self.echo.lock().unwrap() = Some((command.to_string(), tx));
		let line = command.to_string();
		let sent = tokio::task::spawn_blocking(move || crate::win::console_send_line(pid, &line)).await.unwrap();
		let result = match sent {
			Ok(()) => match tokio::time::timeout(std::time::Duration::from_secs(3), rx).await {
				Ok(Ok(())) => Ok(String::new()),
				_ => Err("未收到控制台回显，命令执行结果未知".into()),
			},
			Err(e) => Err(e),
		};
		*self.echo.lock().unwrap() = None;
		result
	}

	/// Asks the server to quit, then ends it if it hasn't after a few seconds.
	pub async fn stop(&self) {
		let Some(run) = self.running.lock().unwrap().clone() else { return };
		run.stopped.store(true, Ordering::Relaxed);
		log::step("停止服务器");
		let _ = tokio::time::timeout(std::time::Duration::from_secs(5), self.exec("quit")).await;
		for _ in 0..20 {
			if !self.running() {
				return;
			}
			tokio::time::sleep(std::time::Duration::from_millis(500)).await;
		}
		#[cfg(windows)]
		if let Some(pid) = self.running.lock().unwrap().as_ref().map(|r| r.pid) {
			crate::win::kill_pid(pid);
		}
		#[cfg(unix)]
		if let (Ok(r), Some(w)) = (self.runner(), self.win64()) {
			r.kill_all(&w).await;
		}
	}
}

pub const LOBBY_MAP: &str = "dl_hideout";

/// Same flags the official Deadworks launcher uses (on Linux also -usercon, for RCON).
fn server_args(s: &Settings) -> Vec<String> {
	let mut a: Vec<String> = ["-dedicated", "-console", "-insecure", "-allow_no_lobby_connect"].map(String::from).to_vec();
	if cfg!(unix) {
		a.push("-usercon".into());
	}
	a.extend(["-maxplayers".to_string(), s.max_players.to_string()]);
	if s.sdr {
		a.push("-nomaster".into());
		if !s.relay.is_empty() && crate::network::valid_region(&s.relay) {
			a.extend(["+net_option".into(), "SDRClient_ForceRelayCluster".into(), s.relay.clone()]);
		}
	}
	// Recording: SourceTV on, and the game records each match itself (replays.rs). No one can
	// watch live through it (tv_maxclients 0): SourceTV doesn't ask for the server's password.
	let record = if s.record { "1" } else { "0" };
	a.extend(
		[
			"+hostport", &s.port.to_string(),
			"+tv_enable", record,
			"+tv_citadel_auto_record", record,
			"+tv_delay", "0",
			"+tv_maxclients", "0",
			"+spec_replay_enable", "0",
			"+citadel_upload_replay_enabled", "0",
			"+exec", SERVER_CFG,
			"+map", LOBBY_MAP,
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
	let _ = file;
}

#[cfg(unix)]
fn install_steamclient(steamclient: &Path, win64: &Path) -> Result<(), String> {
	// Real Steam without a Steam client: steamclient64.dll (and its two helpers) beside the exe.
	for f in ["steamclient64.dll", "tier0_s64.dll", "vstdlib_s64.dll"] {
		if steamclient.join(f).is_file() {
			crate::fsx::put_copy(&steamclient.join(f), &win64.join(f)).map_err(|e| e.to_string())?;
		}
	}
	crate::fsx::put_file(&win64.join("steam_appid.txt"), b"1422450\n").map_err(|e| e.to_string())
}

/// Adds the host to Deadworks' players.jsonc with the admin role, keeping existing entries.
/// True when it was added now.
fn make_admin(win64: &Path, steam_id64: &str, name: &str) -> bool {
	let file = win64.join("configs/permissions/players.jsonc");
	let mut players = match std::fs::read_to_string(&file) {
		Ok(t) => match crate::jsonc::parse(&t) {
			Ok(serde_json::Value::Object(m)) => m,
			_ => {
				log::warn("players.jsonc 格式有误，未自动添加管理员");
				return false;
			}
		},
		Err(_) => serde_json::Map::new(),
	};
	let is_admin = players.get(steam_id64).and_then(|p| p["roles"].as_array()).is_some_and(|r| r.iter().any(|x| x == "admin"));
	if is_admin {
		return false;
	}
	players.insert(steam_id64.to_string(), serde_json::json!({ "name": name, "roles": ["admin"] }));
	crate::fsx::put_file(&file, serde_json::to_string_pretty(&players).unwrap().as_bytes()).is_ok()
}

// ── The server's tree ──────────────────────────────────────────────

mod tree {
	use super::*;
	use std::collections::HashSet;

	/// Never taken from the game: player mods, and what Deadworks or Chaoslock provide.
	const EXCLUDED: &[&str] = &[
		"game/citadel/addons/",
		"game/bin/win64/managed/",
		"game/bin/win64/configs/",
		"game/bin/win64/logs/",
		"game/citadel/gameinfo.gi",
	];

	/// Read Rust's manifest, or import the matching section from the previous Windows launcher.
	fn previous_files(state: &Path, _section: &str) -> Vec<String> {
		let files: Vec<String> = match std::fs::read_to_string(state) {
			Ok(text) => serde_json::from_str(&text).unwrap_or_default(),
			#[cfg(windows)]
			Err(e) if e.kind() == std::io::ErrorKind::NotFound => {
				let text = std::fs::read_to_string(state.with_file_name(".chaos-tree.json")).unwrap_or_default();
				serde_json::from_str::<serde_json::Value>(&text).ok()
					.and_then(|v| serde_json::from_value(v[_section].clone()).ok()).unwrap_or_default()
			}
			Err(_) => Vec::new(),
		};
		files.into_iter().map(|s| s.replace('\\', "/")).filter(|s| {
			s.starts_with("game/") && s.split('/').all(|part| !part.is_empty() && part != "." && part != ".." && !part.contains(':'))
		}).collect()
	}

	/// Mirrors the game into `tree`, then lays the Deadworks release over it.
	pub fn build(client: &Path, tree: &Path, release: &Path) -> Result<(), String> {
		// Release files win over the game's (deadworks.exe, its DLLs).
		let release_files: HashSet<String> = walk(release, None).into_iter().filter(|r| r.starts_with("game/")).collect();
		let game: Vec<String> = walk(&client.join("game"), Some("citadel/replays"))
			.into_iter()
			.map(|r| format!("game/{r}"))
			.filter(|r| !EXCLUDED.iter().any(|x| r.starts_with(x)) && !release_files.contains(r))
			.collect();

		// Deadworks, removing what an older release had.
		let state = tree.join(".chaoslock-release.json");
		let previous = previous_files(&state, "release");
		for gone in previous.iter().filter(|r| !release_files.contains(*r)) {
			let _ = std::fs::remove_file(tree.join(gone));
		}
		mirror(client, tree, &game)?;
		for rel in &release_files {
			crate::fsx::put_copy(&release.join(rel), &tree.join(rel)).map_err(|e| e.to_string())?;
		}
		let mut list: Vec<&String> = release_files.iter().collect();
		list.sort();
		crate::fsx::write_atomic(&state, &serde_json::to_vec(&list).unwrap()).map_err(|e| e.to_string())
	}

	/// Linux: one symlink per game file, rebuilt every time (~4000, well under a second), so files
	/// a game update added or removed follow. Real files in the tree belong to the server and stay.
	#[cfg(unix)]
	fn mirror(client: &Path, tree: &Path, game: &[String]) -> Result<(), String> {
		use std::os::unix::fs::symlink;
		let state = tree.join(".chaoslock-tree.json");
		let managed = previous_files(&state, "game").into_iter().collect::<HashSet<_>>();
		let import = !state.exists();
		let needed: HashSet<&str> = game.iter().map(String::as_str).collect();
		for rel in walk(tree, Some("game/citadel/replays")) {
			let p = tree.join(&rel);
			if let Ok(target) = std::fs::read_link(&p) {
				// Older Linux builds did not write a manifest. Recognize their exact mirrored
				// game/... suffix, leaving custom links outside the mirror alone.
				let legacy = import && needed.contains(rel.as_str()) && target.ends_with(&rel)
					&& target.ancestors().nth(Path::new(&rel).components().count())
						.is_some_and(|root| root.join("game/citadel/gameinfo.gi").is_file());
				if target == client.join(&rel) || (target.ends_with(&rel) && managed.contains(&rel)) || legacy {
					std::fs::remove_file(&p).map_err(|e| format!("更新游戏链接 {rel} 失败：{e}"))?;
				}
			}
		}
		let mut linked = Vec::new();
		for rel in game {
			let dst = tree.join(rel);
			if dst.symlink_metadata().is_ok() {
				continue;
			}
			std::fs::create_dir_all(dst.parent().unwrap()).map_err(|e| e.to_string())?;
			symlink(client.join(rel), &dst).map_err(|e| e.to_string())?;
			linked.push(rel);
			if linked.len() % 500 == 0 {
				log::status(format!("链接游戏文件 {} 个", linked.len()));
			}
		}
		log::status(format!("链接游戏文件 {} 个", linked.len()));
		crate::fsx::write_atomic(&state, &serde_json::to_vec(&linked).unwrap()).map_err(|e| e.to_string())
	}

	/// Windows: big read-only files (vpk, dll, exe) are hardlinks to the game's (same disk
	/// blocks, no extra space; symlinks would need admin rights), everything else is copied so
	/// nothing the server writes can reach the game. Unchanged files are skipped, so it is fast
	/// after the first time; files Steam removed go too.
	#[cfg(windows)]
	fn mirror(client: &Path, tree: &Path, game: &[String]) -> Result<(), String> {
		let state = tree.join(".chaoslock-tree.json");
		let previous = previous_files(&state, "game");
		let (mut linked, mut copied, mut warned) = (0, 0, false);
		for (i, rel) in game.iter().enumerate() {
			if i % 200 == 0 {
				log::status(format!("检查游戏文件 {i} 个（新链接 {linked}，复制 {copied}）"));
			}
			let (src, dst) = (client.join(rel), tree.join(rel));
			let s = src.metadata().map_err(|e| format!("读取游戏文件 {rel} 失败：{e}"))?;
			let t = dst.metadata();
			if t.as_ref().is_ok_and(|t| t.len() == s.len() && t.modified().ok() == s.modified().ok()) {
				continue;
			}
			if dst.symlink_metadata().is_ok() {
				std::fs::remove_file(&dst).map_err(|e| format!("替换服务器文件 {rel} 失败：{e}"))?;
			}
			std::fs::create_dir_all(dst.parent().unwrap()).map_err(|e| e.to_string())?;
			let ext = src.extension().map(|e| e.to_string_lossy().to_lowercase()).unwrap_or_default();
			if matches!(ext.as_str(), "vpk" | "dll" | "exe") {
				match std::fs::hard_link(&src, &dst) {
					Ok(()) => {
						linked += 1;
						continue;
					}
					Err(e) if !warned => {
						log::warn(format!("无法创建硬链接（{e}），改为复制文件，会占用额外磁盘空间"));
						warned = true;
					}
					Err(_) => {}
				}
			}
			std::fs::copy(&src, &dst).map_err(|e| format!("复制 {rel} 失败：{e}"))?;
			copied += 1;
		}
		log::status(format!("检查游戏文件 {} 个（新链接 {linked}，复制 {copied}）", game.len()));
		let current: HashSet<String> = game.iter().map(|r| r.to_ascii_lowercase()).collect();
		for gone in previous.iter().filter(|r| !current.contains(&r.to_ascii_lowercase())) {
			// Earlier builds could record client replays in the manifest. Leave server recordings alone.
			let path = gone.to_ascii_lowercase();
			if path != "game/citadel/replays" && !path.starts_with("game/citadel/replays/") {
				let _ = std::fs::remove_file(tree.join(gone));
			}
		}
		crate::fsx::write_atomic(&state, &serde_json::to_vec(game).unwrap()).map_err(|e| e.to_string())
	}

	/// Every file under `root`, relative and with forward slashes. Symlinked directories aren't followed.
	fn walk(root: &Path, skip_dir: Option<&str>) -> Vec<String> {
		let mut out = vec![];
		let mut stack = vec![PathBuf::new()];
		while let Some(rel) = stack.pop() {
			let Ok(rd) = std::fs::read_dir(root.join(&rel)) else { continue };
			for e in rd.flatten() {
				let r = rel.join(e.file_name());
				let name = r.to_string_lossy().replace('\\', "/");
				if skip_dir.is_some_and(|skip| name.eq_ignore_ascii_case(skip)) {
					continue;
				}
				// Directory junctions and other reparse points are not regular game files.
				#[cfg(windows)]
				{
					use std::os::windows::fs::MetadataExt;
					use windows_sys::Win32::Storage::FileSystem::FILE_ATTRIBUTE_REPARSE_POINT;
					if !e.metadata().is_ok_and(|m| m.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT == 0) {
						continue;
					}
				}
				match e.file_type() {
					Ok(t) if t.is_dir() => stack.push(r),
					Ok(_) => out.push(name),
					Err(_) => {}
				}
			}
		}
		out
	}
}

#[cfg(test)]
mod tests {
	use super::*;

	#[cfg(windows)]
	#[tokio::test]
	#[ignore = "requires local Deadlock install and a Windows .NET runtime"]
	async fn generate_brawl_overlay() {
		let source = PathBuf::from(std::env::var_os("BRAWL_TEST_GAME").unwrap());
		let runtime = PathBuf::from(std::env::var_os("BRAWL_TEST_DOTNET").unwrap());
		let tree = std::env::temp_dir().join(format!("cl-brawl-{}", crate::fsx::random_hex(8)));
		let base = tree.join("game/citadel");
		std::fs::create_dir_all(&base).unwrap();
		// Dedicated test tree, links to read-only files on the same volume.
		for entry in std::fs::read_dir(source.join("game/citadel")).unwrap().flatten() {
			let name = entry.file_name();
			if name.to_string_lossy().starts_with("pak01_") && entry.path().extension().is_some_and(|e| e == "vpk") {
				std::fs::hard_link(entry.path(), base.join(name)).unwrap();
			}
		}
		let standard = serde_json::json!({"Standard":true,"BrokerWeights":{"upgrade_secret_santa":75}});
		let first = prepare_brawl(&runner::Runner, &tree, &runtime, &standard).await;
		let standard_only = tree.join("game/chaoslock_brawl/pak01_dir.vpk").is_file() &&
			!tree.join("game/bin/win64/configs/Chaoslock/brawl-pool.json").exists();
		let bonus = serde_json::json!({"Chances":{"BonusOne.0":30,"BonusTwo.0":40}});
		let bonus_only = prepare_brawl(&runner::Runner, &tree, &runtime, &bonus).await;
		let pool_path = tree.join("game/bin/win64/configs/Chaoslock/brawl-pool.json");
		let bonus_pool = std::fs::read_to_string(&pool_path);
		if bonus_pool.is_ok() { std::fs::remove_file(&pool_path).unwrap(); }
		let options = serde_json::json!({"Hands":5,"Picks":1,"Rerolls":1,
			"ItemBudgets":{"0":4000,"1":8000,"custom.2":4000,"custom.3":4000},
			"Weights":{"Rare.0.2":15},"Chances":{"Legendary.0":25,"Enhanced.3":10},
			"BrokerWeights":{"upgrade_snow_day":200}});
		let outcome = prepare_brawl(&runner::Runner, &tree, &runtime, &options).await;
		let generated = tree.join("game/chaoslock_brawl/pak01_dir.vpk").is_file() &&
			tree.join("game/bin/win64/configs/Chaoslock/brawl-pool.json").is_file();
		let pool = std::fs::read_to_string(tree.join("game/bin/win64/configs/Chaoslock/brawl-pool.json"));
		std::fs::remove_dir_all(&tree).unwrap();
		first.unwrap();
		assert!(standard_only);
		bonus_only.unwrap();
		let cards: serde_json::Value = serde_json::from_str(&bonus_pool.unwrap()).unwrap();
		assert!(!cards["Bonus"].as_array().unwrap().is_empty());
		for name in cards["Bonus"].as_array().unwrap() {
			assert!(matches!(cards["Items"][name.as_str().unwrap()].as_u64(), Some(1..=4)));
		}
		outcome.unwrap();
		assert!(generated);
		let pool = pool.unwrap();
		let generated: serde_json::Value = serde_json::from_str(&pool).unwrap();
		assert_eq!(generated["Tiers"][0], serde_json::json!([1,2,3,3,3])); // custom weights, no target
		assert_eq!(generated["Tiers"][1], serde_json::json!([2,2,2,2,2]));
		assert_eq!(generated["Tiers"][2], serde_json::json!([2,3,4,4,4])); // inactive custom target
		assert_eq!(generated["Tiers"][3], serde_json::json!([1,1,1,1,1])); // explicit target after editing odds
		assert!(!pool.contains("upgrade_snow_day") && !pool.contains("upgrade_secret_santa"));
	}

	struct TestInstall {
		host: Arc<Host>,
		game: PathBuf,
		base: PathBuf,
	}

	impl TestInstall {
		fn new() -> Self {
			let base = std::env::temp_dir().join(format!("chaoslock-test-{}", crate::fsx::random_hex(8)));
			let game = base.join("game-install");
			std::fs::create_dir_all(game.join("game/citadel")).unwrap();
			std::fs::create_dir_all(game.join("game/bin/win64")).unwrap();
			std::fs::write(game.join("game/citadel/gameinfo.gi"), "fixture").unwrap();
			let host = Host::new(base.join("host"), tokio::sync::mpsc::unbounded_channel().0);
			host.settings.lock().unwrap().deadlock_dir = Some(game.display().to_string());
			Self { host, game, base }
		}
	}

	impl Drop for TestInstall {
		fn drop(&mut self) {
			let _ = std::fs::remove_dir_all(&self.base);
		}
	}

	#[test]
	fn directory_leases_exclude_competing_writers_and_release_on_exit() {
		let f = TestInstall::new();
		let root = f.base.join("shared");
		let a = crate::lock_directory(&root, ".app.lock").unwrap();
		assert!(crate::lock_directory(&root, ".app.lock").is_err());
		drop(a);
		assert!(crate::lock_directory(&root, ".app.lock").is_ok());
		let other = Host::new(f.base.join("other"), tokio::sync::mpsc::unbounded_channel().0);
		other.claim_server(&root).unwrap();
		other.claim_server(&root).unwrap();
		assert!(f.host.claim_server(&root).is_err());
		drop(other);
		f.host.claim_server(&root).unwrap();
	}

	#[test]
	fn failed_settings_commit_keeps_live_values() {
		let f = TestInstall::new();
		let file = f.host.paths.settings();
		std::fs::create_dir_all(&file).unwrap();
		let before = f.host.settings.lock().unwrap().replay_days;
		assert!(f.host.update_settings(|next| next.replay_days = 29).is_err());
		assert_eq!(f.host.settings.lock().unwrap().replay_days, before);
	}

	#[cfg(unix)]
	#[test]
	fn changing_game_install_retargets_only_managed_links() {
		let f = TestInstall::new();
		let tree = f.base.join("mirror");
		let release = f.base.join("release");
		let second = f.base.join("second");
		std::fs::create_dir_all(second.join("game/citadel")).unwrap();
		let rel = "game/citadel/test.vpk";
		std::fs::write(f.game.join(rel), "old").unwrap();
		std::fs::write(second.join(rel), "new").unwrap();
		tree::build(&f.game, &tree, &release).unwrap();
		let personal = tree.join("game/citadel/personal.cfg");
		std::os::unix::fs::symlink(f.game.join(rel), &personal).unwrap();
		tree::build(&second, &tree, &release).unwrap();
		assert_eq!(std::fs::read_to_string(tree.join(rel)).unwrap(), "new");
		assert_eq!(std::fs::read_to_string(personal).unwrap(), "old");
	}

	#[cfg(windows)]
	#[test]
	fn sync_preserves_server_replays_and_skips_client_junctions() {
		let f = TestInstall::new();
		let server = f.base.join("server");
		let release = f.base.join("release");
		let game = f.game.join("game/citadel");
		let recordings = server.join("game/citadel/replays");
		let outside = f.base.join("recordings");
		std::fs::create_dir_all(&recordings).unwrap();
		std::fs::create_dir_all(&outside).unwrap();
		std::fs::write(outside.join("client.dem"), b"client").unwrap();
		std::fs::write(recordings.join("server.dem"), b"server").unwrap();
		std::fs::write(server.join("game/citadel/gone.txt"), b"stale").unwrap();
		std::fs::write(server.join(".chaos-tree.json"), br#"{"game":["game\\citadel\\replays\\server.dem","game\\citadel\\gone.txt"]}"#).unwrap();
		std::fs::write(game.join("normal.txt"), b"normal").unwrap();
		for name in ["replays", "other-junction"] {
			assert!(std::process::Command::new("cmd").current_dir(&game)
				.args(["/D", "/C", "mklink", "/J", name]).arg(&outside).status().unwrap().success());
		}
		for _ in 0..2 {
			tree::build(&f.game, &server, &release).unwrap();
			assert_eq!(std::fs::read(server.join("game/citadel/normal.txt")).unwrap(), b"normal");
			assert_eq!(std::fs::read(recordings.join("server.dem")).unwrap(), b"server");
			assert!(!recordings.join("client.dem").exists());
			assert!(!server.join("game/citadel/gone.txt").exists());
			assert!(!server.join("game/citadel/other-junction").exists());
		}
		std::fs::remove_dir(game.join("replays")).unwrap();
		std::fs::create_dir(game.join("replays")).unwrap();
		std::fs::write(game.join("replays/local.dem"), b"keep").unwrap();
		tree::build(&f.game, &server, &release).unwrap();
		assert!(!recordings.join("local.dem").exists());
		assert_eq!(std::fs::read(outside.join("client.dem")).unwrap(), b"client");
	}

	#[cfg(windows)]
	#[test]
	fn migrates_legacy_windows_data_and_keeps_edited_config() {
		let f = TestInstall::new();
		let old = f.base.join("DeadlockChaos");
		std::fs::create_dir(&old).unwrap();
		std::fs::write(old.join("settings.json"), br#"{"maxPlayers":8,"devMode":true}"#).unwrap();
		std::fs::write(old.join("modes.json"), br#"{"selected":"old","custom":[{"id":"old"}]}"#).unwrap();
		let new = crate::windows_data_dir(&f.base);
		assert_eq!(new, f.base.join("Chaoslock"));
		assert_eq!(Settings::load(&new.join("settings.json")).max_players, 8);
		let modes = crate::modes::ModeStore::load(new.join("modes.json"));
		assert_eq!(modes.selected.as_deref(), Some("old"));
		assert_eq!(modes.custom[0]["id"], "old");
		let win64 = new.join("server/game/bin/win64");
		let legacy = win64.join("configs/ChaosEventsPlugin/ChaosEventsPlugin.jsonc");
		let cfg = win64.join("configs/Chaoslock/Chaoslock.jsonc");
		let dll = win64.join("managed/plugins/ChaosEventsPlugin.dll");
		crate::fsx::put_file(&legacy, b"original").unwrap();
		crate::fsx::put_file(&dll, b"legacy").unwrap();
		f.host.ensure_plugin_config(&win64).unwrap();
		assert_eq!(std::fs::read(&cfg).unwrap(), b"original");
		assert!(!dll.exists());
		std::fs::write(&cfg, b"edited").unwrap();
		f.host.ensure_plugin_config(&win64).unwrap();
		assert_eq!(std::fs::read(&cfg).unwrap(), b"edited");
	}

	#[test]
	fn paths_before_first_prepare() {
		let fixture = TestInstall::new();
		let host = fixture.host.clone();
		let root = host.paths.server_root(&fixture.game).join("server");
		let (tx, rx) = std::sync::mpsc::channel();
		std::thread::spawn(move || tx.send((host.server_dir(), host.plugin_config())).unwrap());
		let (server, config) = rx.recv_timeout(std::time::Duration::from_secs(2)).expect("path lookup must release the ready lock");
		assert_eq!(server, Some(root.clone()));
		assert_eq!(config, Some(root.join("game/bin/win64/configs/Chaoslock/Chaoslock.jsonc")));
	}

	#[tokio::test]
	async fn recent_prepare_is_shared_and_room_settings_stay_current() {
		let fixture = TestInstall::new();
		let host = &fixture.host;
		let root = host.paths.server_root(&fixture.game);
		let server = root.join("server");
		let release = root.join("deadworks/test");
		let runtime = root.join("dotnet/test");
		for file in [release.join(".complete"), runtime.join(".complete"), server.join("game/bin/win64/deadworks.exe")] {
			std::fs::create_dir_all(file.parent().unwrap()).unwrap();
			std::fs::write(file, []).unwrap();
		}
		*host.ready.lock().unwrap() = Ready {
			root: Some(root.clone()), client: Some(fixture.game.clone()), dotnet: Some(runtime),
			warm: Some(Preflight { stamp: GameStamp::read(&fixture.game).unwrap(), completed: std::time::Instant::now(), release }),
		};
		let mut settings = host.settings.lock().unwrap().clone();
		settings.password = "new-room-password".into();
		let (first, second) = tokio::join!(host.prepare(&settings), host.prepare(&settings));
		first.unwrap();
		second.unwrap();
		assert!(host.plugin_config().unwrap().is_file());
		host.write_server_cfg(&server, &settings).unwrap();
		let cfg = std::fs::read_to_string(server.join("game/citadel/cfg").join(SERVER_CFG)).unwrap();
		assert!(cfg.contains("sv_password \"new-room-password\""));
		// A Steam build manifest appearing after preflight invalidates the game stamp.
		std::fs::write(fixture.game.join("appmanifest_1422450.acf"), "new build").unwrap();
		assert!(GameStamp::read(&fixture.game).as_ref() != host.ready.lock().unwrap().warm.as_ref().map(|p| &p.stamp));
	}

	#[test]
	fn only_current_instance_can_announce_and_only_join_contains_password() {
		let fixture = TestInstall::new();
		let (tx, mut rx) = tokio::sync::mpsc::unbounded_channel();
		let host = Host::new(fixture.base.join("session"), tx);
		let make = |id| Running { id, pid: 0, settings: Settings { password: "friends-only".into(), ..Settings::default() },
			stopped: AtomicBool::new(false), announced: AtomicBool::new(false) };
		let current = Arc::new(make(2));
		*host.running.lock().unwrap() = Some(current.clone());
		host.announce(&make(1), "old address".into());
		host.announce(&current, "connect test".into());
		host.announce(&current, "duplicate address".into());
		match rx.try_recv().unwrap() {
			Event::Connect { run, address, join } => {
				assert_eq!(run, 2);
				assert_eq!(address, "connect test");
				assert_eq!(join, "password friends-only; connect test");
			}
			_ => panic!("expected a connect event"),
		}
		assert!(rx.try_recv().is_err());
	}

	#[test]
	fn startup_always_waits_in_hideout() {
		for map in ["dl_midtown", "dl_hideout", "dl_streetbrawl"] {
			let settings = crate::settings::Settings { map: map.into(), ..Default::default() };
			let args = super::server_args(&settings);
			assert_eq!(&args[args.len()-2..], ["+map", "dl_hideout"]);
		}
	}

	#[test]
	fn relay_arguments() {
		let mut settings = crate::settings::Settings::default();
		assert!(!super::server_args(&settings).contains(&"+net_option".to_string()));
		settings.relay = "hkg".into();
		assert!(super::server_args(&settings).join(" ").contains("+net_option SDRClient_ForceRelayCluster hkg"));
		settings.sdr = false;
		assert!(!super::server_args(&settings).contains(&"+net_option".to_string()));
		settings.sdr = true;
		settings.relay = "tyo;quit".into();
		assert!(!super::server_args(&settings).contains(&"+net_option".to_string()));
	}

	#[test]
	fn sdr_id() {
		assert_eq!(super::sdr_id("SV:  ServerSteamID=[A:1:570253314:51555] (90293420156608514)."), Some("[A:1:570253314:51555]"));
		assert_eq!(super::sdr_id("nothing [A:1:x:1]"), None);
	}
}
