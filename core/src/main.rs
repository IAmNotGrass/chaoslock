//! Chaoslock without a window: hosts the server and serves the panel to a browser.
//!
//!   chaoslock [--data DIR] [--listen ADDR]   run (default 127.0.0.1:8780, data in ~/.local/share/chaoslock)
//!   chaoslock password [NEW] [--data DIR]    set the panel password (a new random one if NEW is left out)

mod app;
mod auth;
mod downloads;
mod fsx;
mod gameinfo;
mod host;
mod images;
mod jsonc;
mod log;
mod modes;
mod rcon;
mod settings;
mod web;

use std::net::SocketAddr;
use std::path::PathBuf;
use std::sync::Arc;

const HELP: &str = "Chaoslock — Deadlock 自定义服务器（无界面版，用浏览器管理）

用法：
  chaoslock [--listen 地址:端口] [--data 目录]   运行（默认 127.0.0.1:8780）
  chaoslock password [新密码] [--data 目录]      设置面板密码（不填就随机生成一个）

数据目录默认是 ~/.local/share/chaoslock（也可用环境变量 CHAOSLOCK_DATA）。
面板只用 HTTP：在公网上请用 SSH 隧道或 HTTPS 反向代理访问，不要直接对外开放。";

struct Args {
	command: Option<String>,
	value: Option<String>,
	data: PathBuf,
	listen: SocketAddr,
}

fn parse_args() -> Result<Args, String> {
	let home = std::env::var_os("HOME").map(PathBuf::from).unwrap_or_default();
	let default_data = std::env::var_os("CHAOSLOCK_DATA")
		.map(PathBuf::from)
		.or_else(|| std::env::var_os("XDG_DATA_HOME").map(|d| PathBuf::from(d).join("chaoslock")))
		.unwrap_or_else(|| home.join(".local/share/chaoslock"));
	let mut a = Args { command: None, value: None, data: default_data, listen: "127.0.0.1:8780".parse().unwrap() };
	let mut it = std::env::args().skip(1);
	while let Some(x) = it.next() {
		match x.as_str() {
			"-h" | "--help" => return Err(HELP.into()),
			"-V" | "--version" => return Err(format!("chaoslock {}", env!("CARGO_PKG_VERSION"))),
			"--data" => a.data = it.next().ok_or("--data 后面要跟目录")?.into(),
			"--listen" => a.listen = it.next().ok_or("--listen 后面要跟 地址:端口")?.parse().map_err(|_| "--listen 的格式是 地址:端口，比如 0.0.0.0:8780")?,
			_ if a.command.is_none() && !x.starts_with('-') => a.command = Some(x),
			_ if a.command.is_some() && a.value.is_none() && !x.starts_with('-') => a.value = Some(x),
			_ => return Err(format!("不认识的参数：{x}\n\n{HELP}")),
		}
	}
	Ok(a)
}

#[tokio::main]
async fn main() {
	let args = match parse_args() {
		Ok(a) => a,
		Err(text) => {
			println!("{text}");
			return;
		}
	};
	if let Err(e) = std::fs::create_dir_all(&args.data) {
		eprintln!("无法创建数据目录 {}：{e}", args.data.display());
		std::process::exit(1);
	}
	let auth = Arc::new(auth::Auth::load(args.data.join("auth.json")));

	match args.command.as_deref() {
		Some("password") => {
			let (pw, generated) = match args.value {
				Some(p) if p.chars().count() >= 8 => (p, false),
				Some(_) => {
					eprintln!("密码至少要 8 个字符");
					std::process::exit(1);
				}
				None => (auth::generate_password(), true),
			};
			if let Err(e) = auth.set_password(&pw) {
				eprintln!("保存失败：{e}");
				std::process::exit(1);
			}
			if generated {
				println!("新的面板密码：{pw}");
			} else {
				println!("面板密码已更新。");
			}
			return;
		}
		Some(other) => {
			eprintln!("不认识的命令：{other}\n\n{HELP}");
			std::process::exit(1);
		}
		None => {}
	}

	if !auth.has_password() {
		let pw = auth::generate_password();
		if let Err(e) = auth.set_password(&pw) {
			eprintln!("保存面板密码失败：{e}");
			std::process::exit(1);
		}
		println!("────────────────────────────────────────");
		println!("  面板密码（只显示这一次）：{pw}");
		println!("  忘了可以用 chaoslock password 重新设置");
		println!("────────────────────────────────────────");
	}

	let app = app::App::new(args.data.clone());
	let router = web::router(web::Web { app: app.clone(), auth });
	let listener = match tokio::net::TcpListener::bind(args.listen).await {
		Ok(l) => l,
		Err(e) => {
			eprintln!("无法监听 {}：{e}", args.listen);
			std::process::exit(1);
		}
	};
	log::ok(format!("面板：http://{}/", args.listen));
	if !args.listen.ip().is_loopback() {
		log::warn("面板对外开放且只用 HTTP，密码会明文传输。建议改用 SSH 隧道（ssh -L 8780:127.0.0.1:8780 服务器）或 HTTPS 反向代理");
	}

	let shutdown = async move {
		let mut term = tokio::signal::unix::signal(tokio::signal::unix::SignalKind::terminate()).expect("signal");
		tokio::select! {
			_ = tokio::signal::ctrl_c() => {}
			_ = term.recv() => {}
		}
		log::step("正在退出");
		app.host.stop().await;
		// Open pages hold their connections; don't wait for them.
		std::process::exit(0);
	};
	let serve = axum::serve(listener, router.into_make_service_with_connect_info::<SocketAddr>()).with_graceful_shutdown(shutdown);
	if let Err(e) = serve.await {
		eprintln!("{e}");
	}
}
