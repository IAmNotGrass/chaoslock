//! JSON with comments and trailing commas (the plugin's and Deadworks' .jsonc files).

use serde_json::Value;

/// Parses JSONC: `//` and `/* */` comments and trailing commas are allowed.
pub fn parse(text: &str) -> Result<Value, String> {
	serde_json::from_str(&strip(text)).map_err(|e| e.to_string())
}

fn strip(text: &str) -> String {
	let b = text.as_bytes();
	let mut out = String::with_capacity(text.len());
	let mut i = 0;
	let mut start = 0; // start of the pending plain run
	while i < b.len() {
		match b[i] {
			b'"' => {
				i += 1;
				while i < b.len() && b[i] != b'"' {
					i += if b[i] == b'\\' { 2 } else { 1 };
				}
				i += 1;
			}
			b'/' if b.get(i + 1) == Some(&b'/') => {
				out.push_str(&text[start..i]);
				while i < b.len() && b[i] != b'\n' {
					i += 1;
				}
				start = i;
			}
			b'/' if b.get(i + 1) == Some(&b'*') => {
				out.push_str(&text[start..i]);
				i += 2;
				while i + 1 < b.len() && !(b[i] == b'*' && b[i + 1] == b'/') {
					i += 1;
				}
				i += 2;
				start = i.min(b.len());
			}
			b',' => {
				// A comma followed only by whitespace before } or ] goes.
				let mut j = i + 1;
				while j < b.len() && (b[j] as char).is_ascii_whitespace() {
					j += 1;
				}
				if j < b.len() && (b[j] == b'}' || b[j] == b']') {
					out.push_str(&text[start..i]);
					start = i + 1;
				}
				i += 1;
			}
			_ => i += 1,
		}
	}
	out.push_str(&text[start.min(text.len())..]);
	out
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn comments_and_trailing_commas() {
		let v = parse("// head\n{ \"a\": \"x // not a comment\", /* c */ \"b\": [1, 2,], }\n").unwrap();
		assert_eq!(v["a"], "x // not a comment");
		assert_eq!(v["b"][1], 2);
	}

	#[test]
	fn escaped_quotes() {
		let v = parse(r#"{ "a": "say \"hi\" // still text" }"#).unwrap();
		assert_eq!(v["a"], "say \"hi\" // still text");
	}
}
