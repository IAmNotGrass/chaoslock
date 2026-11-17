using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ChaoslockServer;

/// <summary>
/// The host's own modes and the last one picked, in modes.json next to settings.json. Built-in
/// modes live in the UI (ui/events.js); a mode reaches this side as the JSON the UI edits.
/// </summary>
static class ModeStore {
	private static string FilePath => Path.Combine(ServerHost.AppDir, "modes.json");
	private static readonly JsonSerializerOptions Write = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	public static string? Selected { get; set; }
	public static JsonArray Custom { get; private set; } = new();

	public static void Load() {
		try {
			if (!File.Exists(FilePath)) return;
			var root = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
			Selected = (string?)root["selected"];
			Custom = root["custom"] as JsonArray ?? new JsonArray();
		} catch (Exception ex) {
			Log.Warn($"modes.json 读取失败（{ex.Message}），自定义玩法没有载入");
		}
	}

	public static void Save() {
		Directory.CreateDirectory(ServerHost.AppDir);
		var root = new JsonObject { ["selected"] = Selected, ["custom"] = Custom.DeepClone() };
		File.WriteAllText(FilePath, root.ToJsonString(Write));
	}

	/// <summary>Adds or replaces a custom mode by its id.</summary>
	public static void Upsert(JsonObject mode) {
		var id = (string?)mode["id"];
		var copy = mode.DeepClone();
		for (int i = 0; i < Custom.Count; i++) {
			if ((string?)Custom[i]?["id"] != id) continue;
			Custom[i] = copy;
			return;
		}
		Custom.Add(copy);
	}

	public static void Delete(string id) {
		for (int i = Custom.Count - 1; i >= 0; i--)
			if ((string?)Custom[i]?["id"] == id) Custom.RemoveAt(i);
	}
}

/// <summary>Writes a mode into the plugin's config file, keeping every setting a mode doesn't cover.</summary>
static class ModeConfig {
	private static readonly JsonSerializerOptions Write = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
	private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

	public static void Apply(string file, JsonObject mode) {
		var root = JsonNode.Parse(File.ReadAllText(file), documentOptions: Read)!.AsObject();
		var random = mode["random"]!;
		var bonus = mode["bonus"]!;
		var match = mode["match"]!;
		root["ModeName"] = (string?)mode["title"] ?? "";
		root["Rules"] = new JsonArray((mode["rules"] as JsonArray ?? new()).Select(r => (JsonNode?)JsonValue.Create((string?)r)).ToArray());
		root["AutoStart"] = random["on"]!.GetValue<bool>();
		root["IntervalSeconds"] = (int)random["interval"]!.GetValue<double>();
		root["FirstEventDelaySeconds"] = (int)random["first"]!.GetValue<double>();
		root["UnseenEventBoost"] = random["boost"]!.GetValue<double>();
		var events = root["Events"] as JsonObject ?? (JsonObject)(root["Events"] = new JsonObject());
		foreach (var (id, p) in random["pool"]!.AsObject()) {
			if (events[id] is not JsonObject e) events[id] = e = new JsonObject();
			e["Enabled"] = p!["enabled"]!.GetValue<bool>();
			e["Weight"] = (int)p["weight"]!.GetValue<double>();
		}
		root["BonusOnBossKill"] = bonus["on"]!.GetValue<bool>();
		root["BonusDurationSeconds"] = (int)bonus["duration"]!.GetValue<double>();
		root["WarmupSeconds"] = (int)match["warmup"]!.GetValue<double>();
		root["LockHeroes"] = match["lockHeroes"]!.GetValue<bool>();
		root["CinematicIntro"] = match["intro"]!.GetValue<bool>();
		// What's written here is the host's choice, so the plugin's old-version migrations mustn't redo it.
		if ((int?)root["ConfigVersion"] is 2 or 3) root["ConfigVersion"] = 4;
		File.WriteAllText(file, "// Configuration for Chaoslock\n" + root.ToJsonString(Write) + "\n");
	}

	public static bool DuplicateHeroes(JsonObject mode) => (bool?)mode["match"]?["duplicateHeroes"] ?? false;
}
