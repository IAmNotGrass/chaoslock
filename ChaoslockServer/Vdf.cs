using System.Text;

namespace ChaoslockServer;

/// <summary>Minimal reader for Valve's text KeyValues (libraryfolders.vdf, loginusers.vdf, *.acf).</summary>
sealed class VdfNode {
	public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
	public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

	public VdfNode? this[string key] => Children.GetValueOrDefault(key);
	public string? Value(string key) => Values.GetValueOrDefault(key);

	public static VdfNode Parse(string text) {
		var tokens = Tokenize(text).GetEnumerator();
		var root = new VdfNode();
		ParseInto(root, tokens);
		return root;
	}

	private static void ParseInto(VdfNode node, IEnumerator<string> tokens) {
		while (tokens.MoveNext()) {
			var key = tokens.Current;
			if (key == "}") return;
			if (!tokens.MoveNext()) return;
			if (tokens.Current == "{") {
				var child = new VdfNode();
				ParseInto(child, tokens);
				node.Children[key] = child;
			} else {
				node.Values[key] = tokens.Current;
			}
		}
	}

	private static IEnumerable<string> Tokenize(string text) {
		int i = 0;
		while (i < text.Length) {
			char c = text[i];
			if (char.IsWhiteSpace(c)) { i++; continue; }
			if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') {
				while (i < text.Length && text[i] != '\n') i++;
				continue;
			}
			if (c is '{' or '}') { i++; yield return c.ToString(); continue; }
			if (c == '"') {
				var sb = new StringBuilder();
				i++;
				while (i < text.Length && text[i] != '"') {
					if (text[i] == '\\' && i + 1 < text.Length) {
						i++;
						sb.Append(text[i] switch { 'n' => '\n', 't' => '\t', _ => text[i] });
					} else {
						sb.Append(text[i]);
					}
					i++;
				}
				i++;
				yield return sb.ToString();
				continue;
			}
			int start = i;
			while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}' or '"')) i++;
			yield return text[start..i];
		}
	}
}
