using System.Text.Json.Nodes;

namespace ChaoslockServer;

/// <summary>What the host chose; kept in settings.json under the server folder.</summary>
sealed class Settings {
	public string Name = "Chaoslock";
	public string Password = "";
	public string Map = "dl_midtown";
	public int Port = 27015;
	public int MaxPlayers = 12;
	/// <summary>true: players connect through Steam's relay (no port forwarding). false: direct IP, needs an open UDP port.</summary>
	public bool Sdr = true;
	/// <summary>Deadlock folder if auto-detection fails.</summary>
	public string? DeadlockDir;
	/// <summary>Folder URL of the update server (latest.json + files); empty: no updates. The default is the project's own server.</summary>
	public string UpdateUrl = DefaultUpdateUrl;
	public const string DefaultUpdateUrl = "http://74.82.198.36/chaos/";
	/// <summary>Shows the 高级 page (log console, event tests, tools, files).</summary>
	public bool DevMode;

	public static Settings Load(string file) {
		var s = new Settings();
		if (!File.Exists(file)) return s;
		try {
			var j = JsonNode.Parse(File.ReadAllText(file))!;
			s.Name = (string?)j["name"] ?? s.Name;
			if (s.Name == "Deadlock 混沌服务器") s.Name = "Chaoslock"; // the old default name
			s.Password = (string?)j["password"] ?? s.Password;
			s.Map = (string?)j["map"] ?? s.Map;
			s.Port = (int?)j["port"] ?? s.Port;
			s.MaxPlayers = (int?)j["maxPlayers"] ?? s.MaxPlayers;
			s.Sdr = (bool?)j["sdr"] ?? s.Sdr;
			s.DeadlockDir = (string?)j["deadlockDir"];
			// Missing (older settings.json): the default; an empty string means the host turned updates off.
			s.UpdateUrl = (string?)j["updateUrl"] ?? s.UpdateUrl;
			s.DevMode = (bool?)j["devMode"] ?? s.DevMode;
		} catch (Exception ex) {
			Log.Warn($"settings.json 读取失败（{ex.Message}），使用默认设置");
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
			["updateUrl"] = UpdateUrl,
			["devMode"] = DevMode,
		};
		File.WriteAllText(file, j.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
	}

	public static bool CfgSafe(string s) => !s.Contains('"') && !s.Contains('\n') && !s.Contains('\r');
}
