using System.Text.Json.Nodes;

namespace ChaosServer;

/// <summary>What the host chose; kept in settings.json under the server folder.</summary>
sealed class Settings {
	public string Name = "Deadlock 混沌服务器";
	public string Password = "";
	public string Map = "dl_midtown";
	public int Port = 27015;
	public int MaxPlayers = 12;
	/// <summary>true: players connect through Steam's relay (no port forwarding). false: direct IP, needs an open UDP port.</summary>
	public bool Sdr = true;
	/// <summary>Deadlock folder if auto-detection fails.</summary>
	public string? DeadlockDir;

	public static Settings Load(string file) {
		var s = new Settings();
		if (!File.Exists(file)) return s;
		try {
			var j = JsonNode.Parse(File.ReadAllText(file))!;
			s.Name = (string?)j["name"] ?? s.Name;
			s.Password = (string?)j["password"] ?? s.Password;
			s.Map = (string?)j["map"] ?? s.Map;
			s.Port = (int?)j["port"] ?? s.Port;
			s.MaxPlayers = (int?)j["maxPlayers"] ?? s.MaxPlayers;
			s.Sdr = (bool?)j["sdr"] ?? s.Sdr;
			s.DeadlockDir = (string?)j["deadlockDir"];
		} catch (Exception ex) {
			Ui.Warn($"settings.json 读取失败（{ex.Message}），使用默认设置");
		}
		return s;
	}

	public void Save(string file) {
		var j = new JsonObject {
			["name"] = Name,
			["password"] = Password,
			["map"] = Map,
			["port"] = Port,
			["maxPlayers"] = MaxPlayers,
			["sdr"] = Sdr,
			["deadlockDir"] = DeadlockDir,
		};
		File.WriteAllText(file, j.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
	}

	public void Edit() {
		Name = Ui.Ask("服务器名称", Name);
		Password = Ui.Ask("服务器密码（留空表示不设密码，输入 - 清除）", Password);
		if (Password == "-") Password = "";
		Map = Ui.Ask("地图", Map);
		if (int.TryParse(Ui.Ask("最大玩家数", MaxPlayers.ToString()), out var m) && m is > 0 and <= 32) MaxPlayers = m;
		var mode = Ui.Ask("连接方式：1 = Steam 中继（推荐，不用端口转发） 2 = 直连 IP（需要开放 UDP 端口）", Sdr ? "1" : "2");
		Sdr = mode != "2";
		if (int.TryParse(Ui.Ask("端口", Port.ToString()), out var p) && p is > 1024 and < 65536) Port = p;
	}

	public static bool CfgSafe(string s) => !s.Contains('"') && !s.Contains('\n') && !s.Contains('\r');
}
