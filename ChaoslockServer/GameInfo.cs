using System.Text.RegularExpressions;

namespace ChaoslockServer;

/// <summary>
/// The server's gameinfo.gi. For Steam Datagram Relay (players connect through Steam, no port
/// forwarding) the server's copy needs <c>CreateListenSocketP2P 2</c> in NetworkSystem and
/// <c>"net_p2p_listen_dedicated" "1"</c> in ConVars. Clients need nothing.
/// Same edits the official Deadworks launcher makes.
/// </summary>
static class GameInfo {
	public static string Render(string vanilla, bool sdr) {
		if (!sdr) return vanilla;
		var s = SetEntry(vanilla, "NetworkSystem", "CreateListenSocketP2P", "CreateListenSocketP2P\t2");
		return SetEntry(s, "ConVars", "net_p2p_listen_dedicated", "\"net_p2p_listen_dedicated\"\t\"1\"");
	}

	/// <summary>Make <paramref name="line"/> the first entry of the first <paramref name="block"/>, replacing any <paramref name="key"/> entry in it.</summary>
	private static string SetEntry(string content, string block, string key, string line) {
		var nl = content.Contains("\r\n") ? "\r\n" : "\n";
		var lines = content.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

		int header = lines.FindIndex(l => Regex.IsMatch(l, $@"^\s*""?{block}""?\s*$", RegexOptions.IgnoreCase));
		if (header < 0 || header + 1 >= lines.Count || lines[header + 1].Trim() != "{")
			throw new Exception($"gameinfo.gi 里找不到 {block} 段，游戏文件可能不完整（在 Steam 里验证游戏文件完整性后重试）");
		int open = header + 1;

		// Find the matching close brace.
		int depth = 0, close = -1;
		for (int i = open; i < lines.Count; i++) {
			depth += lines[i].Count(c => c == '{') - lines[i].Count(c => c == '}');
			if (depth == 0) { close = i; break; }
		}
		if (close < 0) throw new Exception($"gameinfo.gi 的 {block} 段没有闭合");

		string FirstToken(string l) => l.Trim().Split((char[])['\t', ' '], 2)[0].Trim('"');
		for (int i = close - 1; i > open; i--)
			if (FirstToken(lines[i]).Equals(key, StringComparison.OrdinalIgnoreCase)) {
				lines.RemoveAt(i);
				close--;
			}

		var indent = Regex.Match(lines[open], @"^\s*").Value + "\t";
		lines.Insert(open + 1, indent + line);
		return string.Join(nl, lines);
	}
}
