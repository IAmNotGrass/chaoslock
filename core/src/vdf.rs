//! Minimal reader for Valve's text KeyValues (libraryfolders.vdf, loginusers.vdf, *.acf).

use std::collections::BTreeMap;

#[derive(Default, Debug)]
pub struct Node {
	/// Keys lower-cased: Valve's files aren't consistent about case.
	pub children: BTreeMap<String, Node>,
	pub values: BTreeMap<String, String>,
	/// Child keys in file order, with their original case.
	pub order: Vec<String>,
}

impl Node {
	pub fn child(&self, key: &str) -> Option<&Node> {
		self.children.get(&key.to_lowercase())
	}

	pub fn value(&self, key: &str) -> Option<&str> {
		self.values.get(&key.to_lowercase()).map(String::as_str)
	}

	/// Child nodes in file order, with their keys.
	pub fn entries(&self) -> impl Iterator<Item = (&str, &Node)> {
		self.order.iter().filter_map(|k| Some((k.as_str(), self.children.get(&k.to_lowercase())?)))
	}
}

pub fn parse(text: &str) -> Node {
	let tokens = tokenize(text);
	let mut it = tokens.into_iter();
	let mut root = Node::default();
	parse_into(&mut root, &mut it);
	root
}

fn parse_into(node: &mut Node, tokens: &mut impl Iterator<Item = String>) {
	while let Some(key) = tokens.next() {
		if key == "}" {
			return;
		}
		let Some(next) = tokens.next() else { return };
		if next == "{" {
			let mut child = Node::default();
			parse_into(&mut child, tokens);
			node.order.push(key.clone());
			node.children.insert(key.to_lowercase(), child);
		} else {
			node.values.insert(key.to_lowercase(), next);
		}
	}
}

fn tokenize(text: &str) -> Vec<String> {
	let c: Vec<char> = text.chars().collect();
	let mut out = vec![];
	let mut i = 0;
	while i < c.len() {
		match c[i] {
			ch if ch.is_whitespace() => i += 1,
			'/' if c.get(i + 1) == Some(&'/') => {
				while i < c.len() && c[i] != '\n' {
					i += 1;
				}
			}
			'{' | '}' => {
				out.push(c[i].to_string());
				i += 1;
			}
			'"' => {
				let mut s = String::new();
				i += 1;
				while i < c.len() && c[i] != '"' {
					if c[i] == '\\' && i + 1 < c.len() {
						i += 1;
						s.push(match c[i] {
							'n' => '\n',
							't' => '\t',
							x => x,
						});
					} else {
						s.push(c[i]);
					}
					i += 1;
				}
				i += 1;
				out.push(s);
			}
			_ => {
				let start = i;
				while i < c.len() && !c[i].is_whitespace() && !matches!(c[i], '{' | '}' | '"') {
					i += 1;
				}
				out.push(c[start..i].iter().collect());
			}
		}
	}
	out
}

#[cfg(test)]
mod tests {
	#[test]
	fn library_folders() {
		let v = super::parse(
			r#""libraryfolders"
{
	"0"
	{
		"path"		"C:\\Program Files (x86)\\Steam"
		"apps" { "228980" "1" }
	}
	"1" { "path" "D:\\SteamLibrary" }
}"#,
		);
		let paths: Vec<&str> = v.child("libraryfolders").unwrap().entries().filter_map(|(_, n)| n.value("path")).collect();
		assert_eq!(paths, ["C:\\Program Files (x86)\\Steam", "D:\\SteamLibrary"]);
	}
}
