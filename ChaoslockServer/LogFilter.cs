namespace ChaoslockServer;

static class LogFilter {
	/// <summary>Server lines worth seeing by default. Everything else is engine chatter.</summary>
	public static bool IsKey(string t, LogKind kind, bool forced) {
		if (kind != LogKind.Server || forced) return true;
		if (t.Contains("ERROR_FILEOPEN", StringComparison.Ordinal)) return false; // missing cosmetic assets, harmless
		// Steam networking's STUN probes (port 3478) failing with "network unreachable": repeats
		// all the time where that route is blocked; players still connect through the relay.
		if (t.Contains("WSASendTo", StringComparison.OrdinalIgnoreCase)) return false;
		return t.Contains("[Chaos", StringComparison.Ordinal)
			|| t.Contains("[PluginLoader]", StringComparison.Ordinal)
			|| t.Contains("[WRN]", StringComparison.Ordinal) || t.Contains("[ERR]", StringComparison.Ordinal) || t.Contains("[CRT]", StringComparison.Ordinal)
			|| t.Contains("Assert", StringComparison.Ordinal)
			|| t.Contains("Fatal", StringComparison.OrdinalIgnoreCase)
			|| t.Contains("Exception", StringComparison.Ordinal)
			|| t.Contains("0xC0000", StringComparison.Ordinal)
			|| t.StartsWith("   at ", StringComparison.Ordinal) // .NET stack trace after a crash
			|| t.Contains("ServerSteamID", StringComparison.Ordinal)
			|| t.Contains("Deadworks v", StringComparison.Ordinal)
			|| t.Contains("was not precached", StringComparison.Ordinal) // the usual cause of a crash
			|| t.StartsWith("Client #", StringComparison.Ordinal) || t.StartsWith("Disconnect", StringComparison.Ordinal) // players joining and leaving
			|| t.StartsWith("dw_", StringComparison.Ordinal); // our commands, echoed
	}

	/// <summary>The plugin's state lines for the app (see Chaoslock/State.cs), not for people.</summary>
	public const string StatePrefix = "[Chaos/state] ";
}
