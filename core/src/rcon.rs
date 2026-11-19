//! Source RCON: how commands reach a server running under Wine. There the server's stdin is never a
//! console, so the engine ignores it; the Deadworks docker image uses RCON for the same reason.
//! A command's output comes back only in the reply (not on stdout), so the caller logs it.

use std::net::SocketAddr;
use std::time::Duration;
use tokio::io::{AsyncReadExt, AsyncWriteExt};
use tokio::net::TcpStream;
use tokio::time::timeout;

const AUTH: i32 = 3;
const EXEC: i32 = 2;
const AUTH_RESPONSE: i32 = 2;
const RESPONSE: i32 = 0;
const WAIT: Duration = Duration::from_secs(10);
/// The gap after a reply that ends it (late output from a plugin still belongs to it).
const QUIET: Duration = Duration::from_millis(250);
const LATE_MAX: Duration = Duration::from_secs(2);

pub struct Rcon {
	stream: TcpStream,
	next_id: i32,
	/// Bytes received but not yet taken as a packet: reading through this buffer makes a read safe
	/// to cut short (a partial packet stays here for the next one).
	pending: Vec<u8>,
}

fn packet(id: i32, kind: i32, body: &str) -> Vec<u8> {
	let mut b = Vec::with_capacity(body.len() + 14);
	b.extend(((body.len() + 10) as i32).to_le_bytes());
	b.extend(id.to_le_bytes());
	b.extend(kind.to_le_bytes());
	b.extend(body.as_bytes());
	b.extend([0, 0]);
	b
}

impl Rcon {
	pub async fn connect(addr: SocketAddr, password: &str) -> Result<Rcon, String> {
		let stream = timeout(WAIT, TcpStream::connect(addr)).await.map_err(|_| "连接超时".to_string())?.map_err(|e| e.to_string())?;
		let mut r = Rcon { stream, next_id: 10, pending: Vec::new() };
		r.send(1, AUTH, password).await?;
		loop {
			let (id, kind, _) = r.read().await?;
			if kind == AUTH_RESPONSE {
				return if id == -1 { Err("RCON 密码不对".into()) } else { Ok(r) };
			}
		}
	}

	/// Runs `command` and returns what it printed.
	pub async fn exec(&mut self, command: &str) -> Result<String, String> {
		let id = self.next_id;
		self.next_id = self.next_id.wrapping_add(2).max(10);
		self.send(id, EXEC, command).await?;
		// The server answers packets in order and mirrors an empty RESPONSE back: its echo marks
		// the end of a reply that came in several packets.
		self.send(id + 1, RESPONSE, "").await?;
		let mut out = String::new();
		loop {
			let (rid, _, body) = self.read().await?;
			if rid == id + 1 {
				break;
			}
			if rid == id {
				out.push_str(&body);
			}
		}
		// Deadworks' plugins print through the engine a moment later, and on a busy server that can
		// be after the marker: keep what still comes for this command until it goes quiet.
		// Other packets keep coming (the server mirrors its console), so only this command's own
		// output extends the wait, and never past LATE_MAX.
		let cap = tokio::time::Instant::now() + LATE_MAX;
		let mut until = (tokio::time::Instant::now() + QUIET).min(cap);
		loop {
			let left = until.saturating_duration_since(tokio::time::Instant::now());
			let Ok(packet) = timeout(left, self.next_packet()).await else { break };
			let (rid, _, body) = packet?;
			if rid == id {
				out.push_str(&body);
				until = (tokio::time::Instant::now() + QUIET).min(cap);
			}
		}
		Ok(out)
	}

	async fn send(&mut self, id: i32, kind: i32, body: &str) -> Result<(), String> {
		timeout(WAIT, self.stream.write_all(&packet(id, kind, body))).await.map_err(|_| "发送超时".to_string())?.map_err(|e| e.to_string())
	}

	async fn read(&mut self) -> Result<(i32, i32, String), String> {
		timeout(WAIT, self.next_packet()).await.map_err(|_| "等待回复超时".to_string())?
	}

	/// The next whole packet. Cancel-safe: only `read` touches the socket, and what it got is kept.
	async fn next_packet(&mut self) -> Result<(i32, i32, String), String> {
		let mut chunk = [0u8; 8192];
		loop {
			if self.pending.len() >= 4 {
				let len = i32::from_le_bytes(self.pending[0..4].try_into().unwrap()) as usize;
				if !(10..=1 << 20).contains(&len) {
					return Err("bad packet".into());
				}
				if self.pending.len() >= 4 + len {
					let b: Vec<u8> = self.pending.drain(..4 + len).skip(4).collect();
					let id = i32::from_le_bytes(b[0..4].try_into().unwrap());
					let kind = i32::from_le_bytes(b[4..8].try_into().unwrap());
					return Ok((id, kind, String::from_utf8_lossy(&b[8..len - 2]).into_owned()));
				}
			}
			let n = self.stream.read(&mut chunk).await.map_err(|e| e.to_string())?;
			if n == 0 {
				return Err("连接已关闭".into());
			}
			self.pending.extend_from_slice(&chunk[..n]);
		}
	}
}

#[cfg(test)]
mod tests {
	use super::*;
	use tokio::net::TcpListener;

	async fn read_packet(s: &mut TcpStream) -> (i32, i32, String) {
		let len = s.read_i32_le().await.unwrap() as usize;
		let mut b = vec![0u8; len];
		s.read_exact(&mut b).await.unwrap();
		(i32::from_le_bytes(b[0..4].try_into().unwrap()), i32::from_le_bytes(b[4..8].try_into().unwrap()), String::from_utf8_lossy(&b[8..len - 2]).into_owned())
	}

	/// Like the game server: the end marker comes back before a plugin's output, console output
	/// for nobody in particular keeps coming, and packets can arrive in pieces.
	#[tokio::test]
	async fn late_plugin_output_and_noise() {
		let listener = TcpListener::bind("127.0.0.1:0").await.unwrap();
		let addr = listener.local_addr().unwrap();
		tokio::spawn(async move {
			let (mut s, _) = listener.accept().await.unwrap();
			let (auth_id, _, _) = read_packet(&mut s).await;
			s.write_all(&packet(auth_id, AUTH_RESPONSE, "")).await.unwrap();
			loop {
				let (id, _, cmd) = read_packet(&mut s).await;
				let (marker, _, _) = read_packet(&mut s).await;
				s.write_all(&packet(id, RESPONSE, "")).await.unwrap();
				s.write_all(&packet(marker, RESPONSE, "")).await.unwrap();
				// Unrelated console output, then the plugin's reply split across two writes.
				for _ in 0..3 {
					tokio::time::sleep(Duration::from_millis(40)).await;
					s.write_all(&packet(0, RESPONSE, "[Chaos/state 1 1/1] {}")).await.unwrap();
				}
				let late = packet(id, RESPONSE, &format!("reply to {cmd}\n"));
				s.write_all(&late[..7]).await.unwrap();
				tokio::time::sleep(Duration::from_millis(30)).await;
				s.write_all(&late[7..]).await.unwrap();
				// The console never goes quiet.
				for _ in 0..40 {
					tokio::time::sleep(Duration::from_millis(100)).await;
					if s.write_all(&packet(0, RESPONSE, "noise")).await.is_err() {
						return;
					}
				}
			}
		});
		let mut r = Rcon::connect(addr, "pw").await.unwrap();
		let started = std::time::Instant::now();
		assert_eq!(r.exec("dw_chaos_npcs").await.unwrap(), "reply to dw_chaos_npcs\n");
		assert!(started.elapsed() <= LATE_MAX + Duration::from_millis(300), "took {:?}", started.elapsed());
		// The connection is still in step for the next command.
		assert_eq!(r.exec("status").await.unwrap(), "reply to status\n");
	}

	/// Against a running server: RCON_TEST=ip:port RCON_PW=… cargo test -- --ignored rcon
	#[tokio::test]
	#[ignore]
	async fn live_server() {
		let addr = std::env::var("RCON_TEST").unwrap().parse().unwrap();
		let mut r = Rcon::connect(addr, &std::env::var("RCON_PW").unwrap()).await.unwrap();
		for cmd in ["dw_chaos_npcs", "status", "dw_chaos_list"] {
			let out = r.exec(cmd).await.unwrap();
			println!("{cmd}: {} bytes: {:?}", out.len(), &out.chars().take(120).collect::<String>());
		}
	}
}
