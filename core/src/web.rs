//! The panel over HTTP: a sign-in page, the UI from ChaoslockServer/ui (built into the binary),
//! game pictures, the log download, and the WebSocket the page talks to the app through.
//! Everything but the sign-in page needs a session.

use crate::app::App;
use crate::auth::{self, Auth};
use axum::Router;
use axum::extract::ws::{Message, WebSocket, WebSocketUpgrade};
use axum::extract::{ConnectInfo, Form, Request, State};
use axum::http::{HeaderMap, HeaderValue, StatusCode, header};
use axum::response::{Html, IntoResponse, Redirect, Response};
use axum::routing::get;
use futures_util::{SinkExt, StreamExt};
use rust_embed::RustEmbed;
use std::net::SocketAddr;
use std::sync::Arc;

#[derive(RustEmbed)]
#[folder = "../ChaoslockServer/ui/"]
#[exclude = "mock.js"]
#[exclude = "game-image/*"]
#[exclude = "_preview/*"]
struct Ui;

#[derive(Clone)]
pub struct Web {
	pub app: Arc<App>,
	pub auth: Arc<Auth>,
}

pub fn router(web: Web) -> Router {
	Router::new()
		.route("/login", get(login_page).post(login))
		.route("/logout", get(logout))
		.route("/auth", get(ticket))
		.route("/ws", get(ws))
		.route("/api/log", get(log_download))
		.route("/api/replay", get(replay_download))
		.route("/api/session", get(session_check))
		.fallback(get(static_file))
		.layer(axum::middleware::map_response(security_headers))
		.with_state(web)
}

async fn security_headers(mut r: Response) -> Response {
	let h = r.headers_mut();
	h.insert("x-frame-options", HeaderValue::from_static("DENY"));
	h.insert("x-content-type-options", HeaderValue::from_static("nosniff"));
	h.insert("referrer-policy", HeaderValue::from_static("no-referrer"));
	r
}

fn session(headers: &HeaderMap) -> Option<String> {
	headers.get_all(header::COOKIE).iter().filter_map(|v| v.to_str().ok()).flat_map(|v| v.split(';')).find_map(|c| {
		let (k, v) = c.trim().split_once('=')?;
		(k == auth::COOKIE).then(|| v.to_string())
	})
}

fn signed_in(web: &Web, headers: &HeaderMap) -> bool {
	session(headers).is_some_and(|t| web.auth.valid(&t))
}

// ── Sign-in ───────────────────────────────────────────────────────

fn login_html(error: &str) -> Html<String> {
	let error = if error.is_empty() {
		String::new()
	} else {
		let en = error.split_whitespace().find_map(|s| s.parse::<u64>().ok())
			.map(|s| format!("Too many attempts. Try again in {s}s."))
			.unwrap_or_else(|| "Incorrect password".to_owned());
		format!(r#"<p class="err">{error}<br><span lang="en">{en}</span></p>"#)
	};
	Html(format!(
		r#"<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Chaoslock · 登录 / Sign in</title><link rel="icon" href="emblem.png">
<style>
/* The app's tokens (ChaoslockServer/ui/components.css); the sign-in page can't load files before signing in. */
:root {{ color-scheme: dark; }}
body {{ margin: 0; min-height: 100vh; display: grid; place-items: center; background: #14110d; color: #ece3cf; font: 14px "Segoe UI", "Microsoft YaHei UI", "Noto Sans CJK SC", sans-serif; }}
form {{ width: min(340px, calc(100vw - 32px)); display: grid; gap: 14px; padding: 28px; border: 1px solid #2a241a; border-radius: 3px; background: #1b1712; }}
h1 {{ margin: 0 0 6px; font: 600 20px/1.2 serif; letter-spacing: 4px; text-align: center; color: #e6c77f; }}
input {{ height: 36px; padding: 0 12px; font: inherit; color: inherit; background: #14110d; border: 1px solid #3b3223; border-radius: 3px; outline: none; }}
input:focus {{ border-color: #c9a24f; box-shadow: 0 0 0 3px #c9a24f1f; }}
button {{ height: 36px; font: inherit; font-weight: 600; color: #14110d; background: #c9a24f; border: 0; border-radius: 3px; cursor: pointer; }}
button:hover {{ background: #e6c77f; }}
.err {{ margin: 0; color: #cf6e58; }}
</style></head><body>
<form method="post" action="login">
<h1>CHAOSLOCK</h1>
<input type="password" name="password" placeholder="面板密码 / Panel password" autocomplete="current-password" autofocus required>
{error}
<button type="submit">登录 / Sign in</button>
</form></body></html>"#
	))
}

async fn login_page(State(web): State<Web>, headers: HeaderMap) -> Response {
	if signed_in(&web, &headers) {
		return Redirect::to("./").into_response();
	}
	login_html("").into_response()
}

#[derive(serde::Deserialize)]
struct LoginForm {
	password: String,
}

async fn login(State(web): State<Web>, ConnectInfo(addr): ConnectInfo<SocketAddr>, Form(f): Form<LoginForm>) -> Response {
	// Argon2 takes a moment on purpose; keep it off the async threads.
	let auth = web.auth.clone();
	let r = tokio::task::spawn_blocking(move || auth.sign_in(addr.ip(), &f.password)).await.unwrap();
	match r {
		Ok(token) => {
			let cookie = format!("{}={token}; HttpOnly; SameSite=Strict; Path=/; Max-Age={}", auth::COOKIE, Auth::session_max_age());
			let mut res = Redirect::to("./").into_response();
			res.headers_mut().insert(header::SET_COOKIE, HeaderValue::from_str(&cookie).unwrap());
			res
		}
		Err(e) => (StatusCode::UNAUTHORIZED, login_html(&e)).into_response(),
	}
}

#[derive(serde::Deserialize)]
struct Ticket {
	t: String,
}

/// The Windows app opens its window here with a one-time ticket.
async fn ticket(State(web): State<Web>, axum::extract::Query(q): axum::extract::Query<Ticket>) -> Response {
	let Some(token) = web.auth.redeem(&q.t) else { return Redirect::to("login").into_response() };
	let cookie = format!("{}={token}; HttpOnly; SameSite=Strict; Path=/; Max-Age={}", auth::COOKIE, Auth::session_max_age());
	let mut res = Redirect::to("./").into_response();
	res.headers_mut().insert(header::SET_COOKIE, HeaderValue::from_str(&cookie).unwrap());
	res
}

async fn logout(State(web): State<Web>, headers: HeaderMap) -> Response {
	if let Some(t) = session(&headers) {
		web.auth.sign_out(&t);
	}
	let mut res = Redirect::to("login").into_response();
	let gone = format!("{}=; HttpOnly; SameSite=Strict; Path=/; Max-Age=0", auth::COOKIE);
	res.headers_mut().insert(header::SET_COOKIE, HeaderValue::from_str(&gone).unwrap());
	res
}

// ── Files ─────────────────────────────────────────────────────────

async fn static_file(State(web): State<Web>, req: Request) -> Response {
	let path = req.uri().path().trim_start_matches('/').to_string();
	// The sign-in page's icon is the only file shown before signing in.
	if path != "emblem.png" && !signed_in(&web, req.headers()) {
		return Redirect::to(if path.is_empty() { "login" } else { "/login" }).into_response();
	}
	let path = if path.is_empty() { "index.html".to_string() } else { path };

	if let Some(p) = path.strip_prefix("game-image/") {
		let (app, p) = (web.app.clone(), p.to_string());
		let png = tokio::task::spawn_blocking(move || app.images.png(app.deadlock_dir().as_deref(), &p)).await.unwrap();
		return match png {
			Some(png) => ([(header::CONTENT_TYPE, "image/png"), (header::CACHE_CONTROL, "max-age=86400")], png).into_response(),
			None => StatusCode::NOT_FOUND.into_response(),
		};
	}

	let Some(file) = Ui::get(&path) else { return StatusCode::NOT_FOUND.into_response() };
	let mut body = file.data.into_owned();
	if path == "index.html" {
		// In a browser the page talks to this server (remote.js), not to WebView2 or mock.js.
		let flag = if web.app.desktop() { "<script>window.ChaosDesktop = true;</script>\n" } else { "" };
		let html = String::from_utf8_lossy(&body)
			.replace(r#"<script src="events.js"></script>"#, &format!("{flag}<script src=\"remote.js\"></script>\n<script src=\"events.js\"></script>"));
		body = html.into_bytes();
	}
	let kind = match path.rsplit('.').next().unwrap_or("") {
		"html" => "text/html; charset=utf-8",
		"css" => "text/css; charset=utf-8",
		"js" => "text/javascript; charset=utf-8",
		"woff2" => "font/woff2",
		"png" => "image/png",
		"svg" => "image/svg+xml",
		"txt" => "text/plain; charset=utf-8",
		_ => "application/octet-stream",
	};
	([(header::CONTENT_TYPE, kind), (header::CACHE_CONTROL, "no-store")], body).into_response()
}

async fn log_download(State(web): State<Web>, headers: HeaderMap) -> Response {
	if !signed_in(&web, &headers) {
		return StatusCode::UNAUTHORIZED.into_response();
	}
	let name = format!("attachment; filename=\"chaoslock-{}.log\"", unix_now());
	([(header::CONTENT_TYPE, "text/plain; charset=utf-8".to_string()), (header::CONTENT_DISPOSITION, name)], web.app.log_text()).into_response()
}

#[derive(serde::Deserialize)]
struct ReplayName {
	name: String,
}

/// A recording from the 录像 page, streamed (they run to 100 MB and more).
async fn replay_download(State(web): State<Web>, headers: HeaderMap, axum::extract::Query(q): axum::extract::Query<ReplayName>) -> Response {
	if !signed_in(&web, &headers) {
		return StatusCode::UNAUTHORIZED.into_response();
	}
	let Some(path) = web.app.replay_file(&q.name) else { return StatusCode::NOT_FOUND.into_response() };
	let Ok(file) = tokio::fs::File::open(&path).await else { return StatusCode::NOT_FOUND.into_response() };
	let len = file.metadata().await.map(|m| m.len()).unwrap_or(0);
	let chunks = futures_util::stream::unfold(file, |mut f| async move {
		use tokio::io::AsyncReadExt;
		let mut buf = vec![0u8; 256 * 1024];
		match f.read(&mut buf).await {
			Ok(0) => None,
			Ok(n) => {
				buf.truncate(n);
				Some((Ok::<_, std::io::Error>(axum::body::Bytes::from(buf)), f))
			}
			Err(e) => Some((Err(e), f)),
		}
	});
	// A server name in Chinese ends up in the file name: filename* carries it, filename an ASCII fallback.
	let ascii: String = q.name.chars().map(|c| if c.is_ascii_graphic() && c != '"' && c != '\\' { c } else { '_' }).collect();
	let encoded: String = q.name.bytes().map(|b| if b.is_ascii_alphanumeric() || b"-._~".contains(&b) { (b as char).to_string() } else { format!("%{b:02X}") }).collect();
	let name = format!("attachment; filename=\"{ascii}\"; filename*=UTF-8''{encoded}");
	(
		[(header::CONTENT_TYPE, "application/octet-stream".to_string()), (header::CONTENT_LENGTH, len.to_string()), (header::CONTENT_DISPOSITION, name)],
		axum::body::Body::from_stream(chunks),
	)
		.into_response()
}

/// Lets a page that lost its connection tell "server restarted, sign in again" from "still down".
async fn session_check(State(web): State<Web>, headers: HeaderMap) -> StatusCode {
	if signed_in(&web, &headers) { StatusCode::NO_CONTENT } else { StatusCode::UNAUTHORIZED }
}

fn unix_now() -> u64 {
	std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0)
}

// ── The page's connection ─────────────────────────────────────────

async fn ws(State(web): State<Web>, headers: HeaderMap, upgrade: WebSocketUpgrade) -> Response {
	let Some(token) = session(&headers).filter(|t| web.auth.valid(t)) else {
		return StatusCode::UNAUTHORIZED.into_response();
	};
	// Only accept a browser connection from our own origin.
	let host = headers.get(header::HOST).and_then(|h| h.to_str().ok()).unwrap_or("");
	if let Some(origin) = headers.get(header::ORIGIN).and_then(|h| h.to_str().ok()) {
		if origin.split_once("://").map(|(_, rest)| rest) != Some(host) {
			return StatusCode::FORBIDDEN.into_response();
		}
	}
	upgrade.on_upgrade(move |socket| talk(socket, web, token))
}

async fn talk(socket: WebSocket, web: Web, token: String) {
	let app = web.app;
	let mut expiry = tokio::time::interval(std::time::Duration::from_secs(2));
	let (mut tx, mut rx) = socket.split();
	let mut all = app.subscribe();
	let mut replays = None;
	let mut map: Option<tokio::sync::watch::Receiver<String>> = None;
	let (reply, mut replies) = tokio::sync::mpsc::unbounded_channel::<String>();
	loop {
		let out = tokio::select! {
			_ = expiry.tick() => {
				if !web.auth.valid(&token) { return; }
				continue;
			},
			m = rx.next() => match m {
				Some(Ok(Message::Text(t))) => {
					if !web.auth.valid(&token) { return; }
					if let Ok(v) = serde_json::from_str::<serde_json::Value>(t.as_str()) {
						if v["type"] == "watchReplays" {
							if v["enabled"] == true { replays.get_or_insert_with(|| app.watch_replays()); }
							else { replays.take(); }
						} else if v["type"] == "watchMap" {
							if v["enabled"] == true {
								map.get_or_insert_with(|| app.subscribe_map());
							} else {
								map = None;
							}
						} else {
							app.handle(v, &reply);
						}
					}
					continue;
				}
				Some(Ok(Message::Close(_))) | None | Some(Err(_)) => return,
				_ => continue,
			},
			result = async { map.as_mut().unwrap().changed().await }, if map.is_some() => {
				if result.is_err() { return; }
				map.as_mut().unwrap().borrow_and_update().clone()
			},
			r = replies.recv() => match r { Some(s) => s, None => return },
			b = all.recv() => match b {
				Ok(s) => s,
				// Too slow to keep up: the page reconnects and gets everything again.
				Err(tokio::sync::broadcast::error::RecvError::Lagged(_)) => return,
				Err(_) => return,
			},
		};
		if !web.auth.valid(&token) || tx.send(Message::Text(out.into())).await.is_err() {
			return;
		}
	}
}
