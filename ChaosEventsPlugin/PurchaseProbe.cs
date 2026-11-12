using DeadworksManaged.Api;

namespace ChaosEventsPlugin;

/// <summary>
/// Diagnostics for working out how the shop talks to the server, ahead of the
/// "buy duplicate items" event. Off unless <see cref="ChaosConfig.DebugPurchases"/> is set
/// or an admin runs <c>chaos_debug on</c>. Everything goes to the server console and to
/// <c>game/bin/win64/chaos_probe.log</c>.
/// </summary>
public partial class ChaosEventsPlugin {
	private const int ItemPurchaseNotificationId = 360; // k_EUserMsg_ItemPurchaseNotification

	private bool _probe;
	private IHandle? _purchaseHook;
	private string? _probeLogPath;

	// Commands every client sends constantly; logging them would bury the interesting ones.
	private static readonly HashSet<string> _noisyCommands = new(StringComparer.OrdinalIgnoreCase) {
		"vmodenable", "vban", "cl_spec_mode", "spec_mode", "+showscores", "-showscores",
	};

	private void InitProbe() {
		_probe = Config.DebugPurchases;
		// Deadworks loads plugins from a byte stream (for hot reload), so Assembly.Location is
		// empty. AppContext.BaseDirectory is the host's managed\ folder; the log goes next to it.
		try {
			_probeLogPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "chaos_probe.log"));
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] probe: no log file ({ex.Message}), console only");
		}

		try {
			if (NetMessageRegistry.GetMessageId<CCitadelUserMessage_ItemPurchaseNotification>() < 0)
				NetMessageRegistry.RegisterManual<CCitadelUserMessage_ItemPurchaseNotification>(ItemPurchaseNotificationId);
			_purchaseHook = NetMessages.HookOutgoing<CCitadelUserMessage_ItemPurchaseNotification>(OnPurchaseNotification);
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] probe: could not hook ItemPurchaseNotification: {ex.Message}");
		}
	}

	private void ShutdownProbe() {
		_purchaseHook?.Cancel();
		_purchaseHook = null;
	}

	private void Probe(string line) {
		if (!_probe) return;
		var stamped = $"[{DateTime.Now:HH:mm:ss}] {line}";
		Console.WriteLine($"[Chaos/probe] {line}");
		try {
			if (_probeLogPath != null) File.AppendAllText(_probeLogPath, stamped + Environment.NewLine);
		} catch {
			// Logging must never break the game.
		}
	}

	private static string Who(CCitadelPlayerController? c) => c == null ? "?" : $"{c.PlayerName}#{c.Slot}";

	private static string Inventory(CCitadelPlayerPawn pawn) => string.Join(", ",
		pawn.AbilityComponent.Abilities
			.Where(a => a.IsValid && a.IsItem)
			.Select(a => $"{a.AbilityName}[{a.AbilitySlot},bits=0x{a.UpgradeBits:X}]"));

	public override HookResult OnClientConCommand(ClientConCommandEvent e) {
		if (_probe && !_noisyCommands.Contains(e.Command))
			Probe($"concommand {Who(e.Controller)}: {e.Command} {string.Join(' ', e.Args)}");
		return ForwardClientCommand(e);
	}

	public override HookResult OnModifyCurrency(ModifyCurrencyEvent e) {
		if (_probe && e.Source is ECurrencySource.EItemPurchase or ECurrencySource.EItemUpgrade or ECurrencySource.EItemSale)
			Probe($"currency {Who(e.Pawn.Controller)}: {e.CurrencyType} {e.Amount:+#;-#;0} source={e.Source} spendOnly={e.SpendOnly}");
		return ForwardCurrency(e);
	}

	private HookResult OnPurchaseNotification(OutgoingMessageContext<CCitadelUserMessage_ItemPurchaseNotification> ctx) {
		if (!_probe) return HookResult.Continue;
		var m = ctx.Message;
		Probe($"purchase-notify userid={m.Userid} ability_id={m.AbilityId} sell={m.Sell} quickbuy={m.Quickbuy}");
		// userid is expected to be the player slot; log their inventory to tie ability_id to a name.
		var pawn = Players.FromSlot(m.Userid)?.GetHeroPawn();
		if (pawn != null) Probe($"  inventory of {Who(pawn.Controller)}: {Inventory(pawn)}");
		return HookResult.Continue;
	}

	[Command("chaos_debug", ConsoleOnly = true, Description = "Purchase diagnostics: chaos_debug on|off", Permission = "chaos.admin")]
	public void CmdDebug(Caller caller, params string[] args) {
		_probe = args.Length == 0 ? !_probe : args[0] is "on" or "1" or "true";
		caller.Reply($"[Chaos] purchase probe {(_probe ? "ON" : "OFF")} — log: {_probeLogPath}");
	}

	[Command("chaos_items", ConsoleOnly = true, Description = "List your items with slot and upgrade bits")]
	public void CmdItems(Caller caller) {
		var pawn = caller.Player?.GetHeroPawn() ?? throw new CommandException("Run this from your game console (F7) while you have a hero.");
		foreach (var a in pawn.AbilityComponent.Abilities.Where(a => a.IsValid))
			caller.Reply($"{a.AbilityName} slot={a.AbilitySlot} bits=0x{a.UpgradeBits:X} item={a.IsItem}");
	}

	/// <summary>
	/// Gives the caller a second copy of an item they own and reports whether the game took it.
	/// This answers whether duplicate items are possible through AddItem at all.
	/// </summary>
	[Command("chaos_dupetest", ConsoleOnly = true, Description = "Try to give yourself a duplicate: chaos_dupetest <item>", Permission = "chaos.admin")]
	public void CmdDupeTest(Caller caller, string item) {
		var pawn = caller.Player?.GetHeroPawn() ?? throw new CommandException("Run this from your game console (F7) while you have a hero.");
		int Count() => pawn.AbilityComponent.Abilities.Count(a => a.IsValid && a.AbilityName == item);

		int before = Count();
		if (before == 0) {
			pawn.AddItem(item);
			caller.Reply($"[dupetest] you didn't own {item}; gave one first ({Count()} now). Run again for the duplicate.");
			return;
		}
		var result = pawn.AddItem(item);
		int after = Count();
		var line = $"dupetest {Who(caller.Player)} {item}: before={before} after={after} AddItem={(result == null ? "null" : $"entity slot={result.AbilitySlot}")}";
		caller.Reply($"[{line}]");
		var was = _probe;
		_probe = true;
		Probe(line);
		Probe($"  inventory: {Inventory(pawn)}");
		_probe = was;
	}
}
