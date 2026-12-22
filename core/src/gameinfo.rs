//! The server's gameinfo.gi. For Steam Datagram Relay (players connect through Steam, no port
//! forwarding) the server's copy needs `CreateListenSocketP2P 2` in NetworkSystem and
//! `"net_p2p_listen_dedicated" "1"` in ConVars. Clients need nothing. Same edits the official
//! Deadworks launcher makes.

pub fn render(vanilla: &str, sdr: bool) -> Result<String, String> {
	if !sdr {
		return Ok(vanilla.to_string());
	}
	let s = set_entry(vanilla, "NetworkSystem", "CreateListenSocketP2P", "CreateListenSocketP2P\t2")?;
	set_entry(&s, "ConVars", "net_p2p_listen_dedicated", "\"net_p2p_listen_dedicated\"\t\"1\"")
}

pub fn with_brawl(content: &str) -> Result<String, String> {
	set_entry(content, "SearchPaths", "chaoslock_brawl", "Game\tchaoslock_brawl")
}

/// Makes `line` the first entry of the first `block`, replacing any `key` entry in it.
fn set_entry(content: &str, block: &str, key: &str, line: &str) -> Result<String, String> {
	let nl = if content.contains("\r\n") { "\r\n" } else { "\n" };
	let mut lines: Vec<String> = content.split('\n').map(|l| l.trim_end_matches('\r').to_string()).collect();

	let header = lines
		.iter()
		.position(|l| l.trim().trim_matches('"').eq_ignore_ascii_case(block))
		.filter(|&h| lines.get(h + 1).is_some_and(|l| l.trim() == "{"))
		.ok_or_else(|| format!("gameinfo.gi 里找不到 {block} 段，游戏文件可能不完整（用 SteamCMD 的 validate 重新校验后重试）"))?;
	let open = header + 1;

	let mut depth = 0i32;
	let mut close = None;
	for (i, l) in lines.iter().enumerate().skip(open) {
		depth += l.matches('{').count() as i32 - l.matches('}').count() as i32;
		if depth == 0 {
			close = Some(i);
			break;
		}
	}
	let mut close = close.ok_or_else(|| format!("gameinfo.gi 的 {block} 段没有闭合"))?;

	let first_token = |l: &str| l.trim().split(['\t', ' ']).next().unwrap_or("").trim_matches('"').to_string();
	let mut i = close - 1;
	while i > open {
		if first_token(&lines[i]).eq_ignore_ascii_case(key) {
			lines.remove(i);
			close -= 1;
		}
		i -= 1;
	}
	let _ = close;

	let indent: String = lines[open].chars().take_while(|c| c.is_whitespace()).collect();
	lines.insert(open + 1, format!("{indent}\t{line}"));
	Ok(lines.join(nl))
}

#[cfg(test)]
mod tests {
	#[test]
	fn only_brawl_mounts_the_overlay() {
		let game = "SearchPaths\n{\n Game citadel\n Game core\n}\n";
		let result = super::with_brawl(game).unwrap();
		assert!(result.find("Game\tchaoslock_brawl").unwrap() < result.find("Game citadel").unwrap());
		assert!(result.contains("Game core"));
		assert_eq!(super::render(game, false).unwrap(), game);
	}

	#[test]
	fn sdr_edits() {
		let g = "\"GameInfo\"\n{\n\tNetworkSystem\n\t{\n\t\tCreateListenSocketP2P\t0\n\t\tOther 1\n\t}\n\tConVars\n\t{\n\t\t\"a\" \"b\"\n\t}\n}\n";
		let r = super::render(g, true).unwrap();
		assert!(r.contains("\t{\n\t\tCreateListenSocketP2P\t2\n\t\tOther 1"));
		assert!(!r.contains("CreateListenSocketP2P\t0"));
		assert!(r.contains("\t{\n\t\t\"net_p2p_listen_dedicated\"\t\"1\"\n\t\t\"a\" \"b\""));
		assert_eq!(super::render(g, false).unwrap(), g);
	}
}
