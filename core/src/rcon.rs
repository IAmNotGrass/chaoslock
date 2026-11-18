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

pub struct Rcon {
	stream: TcpStream,
	next_id: i32,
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
		let mut r = Rcon { stream, next_id: 10 };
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
				return Ok(out);
			}
			if rid == id {
				out.push_str(&body);
			}
		}
	}

	async fn send(&mut self, id: i32, kind: i32, body: &str) -> Result<(), String> {
		timeout(WAIT, self.stream.write_all(&packet(id, kind, body))).await.map_err(|_| "发送超时".to_string())?.map_err(|e| e.to_string())
	}

	async fn read(&mut self) -> Result<(i32, i32, String), String> {
		let read = async {
			let len = self.stream.read_i32_le().await? as usize;
			if !(10..=1 << 20).contains(&len) {
				return Err(std::io::Error::other("bad packet"));
			}
			let mut b = vec![0u8; len];
			self.stream.read_exact(&mut b).await?;
			let id = i32::from_le_bytes(b[0..4].try_into().unwrap());
			let kind = i32::from_le_bytes(b[4..8].try_into().unwrap());
			Ok((id, kind, String::from_utf8_lossy(&b[8..len - 2]).into_owned()))
		};
		timeout(WAIT, read).await.map_err(|_| "等待回复超时".to_string())?.map_err(|e: std::io::Error| e.to_string())
	}
}
