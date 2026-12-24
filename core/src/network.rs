//! Read only the current end-to-end section of each Steam socket. Lifetime histograms,
//! per-relay transport stats and inactive backup routes are not player measurements.
use serde_json::{Value, json};

const REGIONS: [&str; 4] = ["hkg", "sgp", "tyo", "seo"];
pub fn valid_region(region: &str) -> bool {
	region.is_empty() || REGIONS.contains(&region)
}

pub fn region_command(region: &str) -> String {
	assert!(valid_region(region));
	format!("net_option SDRClient_ForceRelayCluster {}", if region.is_empty() { "\"\"" } else { region })
}

pub fn region_value(output: &str) -> Option<&str> {
	output.lines().find_map(|s| s.trim().strip_prefix("net_option SDRClient_ForceRelayCluster =").map(str::trim))
}

fn ms(s: &str) -> Option<u32> {
	s.trim().split_once("ms")?.0.parse().ok()
}

pub fn relays(output: &str) -> Result<Value, String> {
	let mut results = json!({});
	let mut ready = false;
	for line in output.lines().map(str::trim) {
		if let Some(status) = line.strip_prefix("SDR relay network status: ") {
			if status.contains("(-") || status.contains("Failed") {
				return Err("Steam 中继暂不可用，请稍后重试".into());
			}
			ready = status.starts_with("OK");
		}
		let Some((pop, rest)) = line.split_once(": ") else { continue };
		if !REGIONS.contains(&pop) { continue; }
		let Some(time) = ms(rest) else { continue };
		if let Some((_, via)) = rest.split_once("ms via ") {
			let via = via.split_whitespace().next().unwrap_or("");
			results[pop]["best"] = json!(time);
			results[pop]["via"] = json!(via);
			if via == "direct" {
				results[pop]["direct"] = json!(time);
			} else if let Some((_, raw)) = rest.split_once("direct ping of ") {
				results[pop]["direct"] = json!(ms(raw));
			}
		} else if rest.ends_with("ms") {
			results[pop]["direct"] = json!(time);
		}
	}
	// The first call can return stale rows while Steam starts a fresh measurement.
	if !ready { return Ok(Value::Null); }
	if results.as_object().unwrap().is_empty() { return Err("没有取得可用的地区延迟".into()); }
	Ok(results)
}

fn number(s: &str) -> Option<f64> {
	let n: f64 = s.trim_start().split(|c: char| !c.is_ascii_digit() && c != '.').next()?.parse().ok()?;
	n.is_finite().then_some(n)
}

fn peer_id(header: &str) -> Option<&str> {
	let id = header.split_once("steamid:")?.1.split(|c: char| !c.is_ascii_digit()).next()?;
	(id.len() == 17 && id.parse::<u64>().is_ok()).then_some(id)
}

fn pop_name(s: &str) -> Option<&str> {
	let code = s.trim_start_matches('\'').split(['#', ' ', '\'']).next()?;
	((3..=5).contains(&code.len()) && code.bytes().all(|c| c.is_ascii_lowercase() || c.is_ascii_digit())).then_some(code)
}

pub fn connections(output: &str, state: &Value) -> Value {
	let mut rows = json!([]);
	let mut upload = None;
	let mut download = None;
	let mut current = None;
	let mut rates = "";
	for line in output.lines().map(str::trim) {
		if let Some(s) = line.strip_prefix("- Data:") {
			if let Some((out, incoming)) = s.trim().strip_prefix("net total out").and_then(|v| v.split_once(", in")) {
				upload = number(out);
				download = number(incoming);
			}
		}
		if line.starts_with("Socket '") || line.starts_with("Extra connection [") || line.starts_with("[#") {
			current = None;
			rates = "";
			if !line.contains("[#") || !line.ends_with("]:") { continue; }
			let Some(id) = peer_id(line) else { continue };
			let Some(player) = state["players"].as_array().and_then(|ps| ps.iter().find(|p|
				p["peer"].as_str() == Some(id) && p["bot"] != true)) else { continue };
			let kind = if line.contains(" ICE ") || line.contains(" UDP ") { "direct" }
				else if line.contains(" SDR ") { "relay" } else { "" };
			let list = rows.as_array_mut().unwrap();
			current = Some(list.len());
			list.push(json!({"slot":player["slot"], "name":player["name"], "kind":kind}));
			continue;
		}
		let Some(index) = current else { continue };
		let row = &mut rows[index];
		if let Some(route) = line.strip_prefix("Primary router: ").or_else(|| line.strip_prefix("Communicating via relay in ")) {
			if row["kind"] != "direct" {
				row["kind"] = json!("relay");
				row["pop"] = json!(pop_name(route));
			}
		}
		if line == "Current rates:" { rates = "local"; continue; }
		if let Some(age) = line.strip_prefix("Rate stats received from remote host ") {
			rates = if number(age).is_some_and(|s| s <= 15.) { "remote" } else { "" };
			continue;
		}
		if line.starts_with("Lifetime stats") || line.starts_with("No lifetime stats") { rates = ""; }
		if rates.is_empty() { continue; }
		if let Some((_, loss)) = line.split_once("Dropped:") {
			row[if rates == "remote" { "toPlayer" } else { "toServer" }] = json!(number(loss).filter(|n| *n <= 100.));
		}
		if rates != "local" { continue; }
		if let Some(ping) = line.strip_prefix("Ping:") { row["ping"] = json!(ms(ping)); }
		if let Some((_, jitter)) = line.split_once("Max latency variance:") { row["jitter"] = json!(number(jitter)); }
	}
	let players: Vec<_> = state["players"].as_array().into_iter().flatten()
		.filter(|p| p["bot"] != true)
		.map(|p| json!({"slot":p["slot"], "name":p["name"]})).collect();
	json!({"players":players, "rows":rows, "upload":upload, "download":download, "cpu":state["serverCpu"]})
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn native_ping_output() {
		let text = "SDR relay network status: OK.  Relays: 24 valid (100 100 100)
  hkg: 37ms via direct route
  seo: 74ms via hkg (front=37ms, back=37ms) 46ms faster than direct ping of 120ms
  tyo: 86ms via hkg (front=37ms, back=49ms)
  sgp: 62ms via direct route
Obtained direct RTT measurements to relays in 29 POPs. Closest 15 are:
  hkg: 37ms
  sgp: 61ms";
		let result = relays(text).unwrap();
		assert_eq!(result["hkg"]["direct"], 37);
		assert_eq!(result["seo"], json!({"direct":120,"best":74,"via":"hkg"}));
		assert_eq!(result["sgp"]["direct"], 61);
		assert_eq!(result["sgp"]["best"], 62);
		assert!(result["tyo"]["direct"].is_null());
		assert!(relays(&text.replace("OK.", "Performing ping measurement")).unwrap().is_null());
		assert!(relays("SDR relay network status: No response from server (-101 -101 -102)").is_err());
	}

	#[test]
	fn connect_only_by_id_not_display_name() {
		let sample = connections("Net status for host 127.0.0.1:
- Data:    net total out  149.2, in 30.1 kB/s
Socket 'server' listening for SDR connect on port 0:
    [#12 P2P SDR steamid:76561198111111111 'same']:
    End-to-end connection: connected
        Current rates:
            Ping:43ms    Max latency variance: 2.6ms
            Quality:  100%  (Dropped:0.04%  WeirdSeq:0.00%)
        Lifetime stats:
            Dropped   :          0 pkts   0.00%
        Rate stats received from remote host 0.3s ago:
            Ping:42ms    Max latency variance: 1.2ms
            Quality:  92%  (Dropped:8.11%  WeirdSeq:0.00%)
        Primary router: hkg#12
        Backup router: tyo#61
    [#13 UDP steamid:76561198222222222@127.0.0.1:27015 'same']:
        Current rates:
            Ping:0ms    Max latency variance: 0.2ms
        Rate stats received from remote host 98.4s ago:
            Quality:  90%  (Dropped:10.00%  WeirdSeq:0.00%)
    [#14 P2P ICE steamid:76561198333333333 'same']:
        Current rates:
            Ping:999ms", &json!({"players":[
			{"peer":"76561198222222222","slot":3,"name":"same"},
			{"peer":"76561198111111111","slot":7,"name":"same"}
		]}));
		assert_eq!(sample["rows"][0], json!({"slot":7,"name":"same","ping":43,"jitter":2.6,"toServer":0.04,"toPlayer":8.11,"kind":"relay","pop":"hkg"}));
		assert_eq!(sample["rows"][1]["ping"],0);
		assert!(sample["rows"][1]["toPlayer"].is_null());
		assert_eq!(sample["rows"].as_array().unwrap().len(),2);
		assert_eq!(sample["upload"],149.2);
		assert_eq!(sample["players"],json!([{"slot":3,"name":"same"},{"slot":7,"name":"same"}]));
		let pending = connections("", &json!({"networkOnly":true,"players":[{"slot":2,"peer":"secret","name":"new"},{"slot":4,"bot":true}]}));
		assert_eq!(pending["players"],json!([{"slot":2,"name":"new"}]));
		assert!(!pending.to_string().contains("secret"));
		assert!(!sample.to_string().contains("76561198"));
	}
}
