using System.Numerics;
using System.Reflection;
using DeadworksManaged.Api;
using DeadworksManaged.Game;

// Install on a dedicated test server alongside Chaoslock. Only the bot created
// by the explicit console command is used for purchases and removals.
public sealed class ItemPassives : DeadworksPluginBase {
	public override string Name => "ItemPassives";
	private static readonly SchemaAccessor<uint> Source = new("CBaseModifier"u8, "m_hAbility"u8);
	private const string Trophy = "upgrade_trophy_collector/modifier_trophy_collector_passive_stacking_bonuses";
	private CCitadelPlayerPawn? _bot;
	private Queue<string> _items = new();
	private int _total, _failed;
	private MethodInfo _buy = null!, _sync = null!;

	[Command("audit_item_passives", ConsoleOnly = true)]
	public void Start(Caller caller, params string[] args) {
		if (!caller.IsConsole || _bot != null) return;
		string catalog = Path.Combine(Path.GetDirectoryName(typeof(DeadworksPluginBase).Assembly.Location)!, "plugins", "shop-items.txt");
		if (!File.Exists(catalog)) { caller.Reply($"Missing {catalog}"); return; }
		var names = File.ReadAllLines(catalog).Where(n => n.Length > 0).ToArray();
		if (names.Length == 0 || names.Any(n => !ItemInfo.Exists(n)) || names.Distinct().Count() != names.Length) {
			caller.Reply("Invalid shop catalog");
			return;
		}
		var production = AppDomain.CurrentDomain.GetAssemblies().Last(a => a.GetName().Name == "Chaoslock")
			.GetType("Chaoslock.Events.DuplicateItemPassives", throwOnError: true)!;
		_buy = production.GetMethod("Buy")!;
		_sync = production.GetMethod("Sync")!;
		_bot = Bots.Add(Heroes.Necro, 2, Vector3.Zero);
		if (_bot == null) { caller.Reply("Could not spawn the audit bot"); return; }
		_items = new(names);
		_total = names.Length;
		_failed = 0;
		caller.Reply($"Auditing {_total} items");
		Timer.Once(3.Seconds(), Next);
	}

	private static Dictionary<string, int> Effects(CCitadelPlayerPawn pawn, uint source) =>
		(pawn.ModifierProp?.Modifiers ?? []).Where(m => Source.Get(m.Handle) == source && m.SubclassVData != null)
			.GroupBy(m => m.SubclassVData!.Name).ToDictionary(g => g.Key, g => g.Count());

	private void Next() {
		if (_bot is not { IsValid: true, IsAlive: true } pawn) {
			Console.WriteLine("[ItemPassives] INCOMPLETE: audit bot lost");
			Cleanup();
			return;
		}
		if (!_items.TryDequeue(out var name)) {
			Console.WriteLine($"[ItemPassives] DONE {_total - _failed}/{_total} passed");
			Cleanup();
			return;
		}
		// Any exception aborts the run. A missing DONE line means the run is incomplete.
		var target = ItemInfo.CanBeImbued(name) ? EAbilitySlot.Signature2 : EAbilitySlot.Invalid;
		var first = target == EAbilitySlot.Invalid ? pawn.AddItem(name, true) : pawn.AddItem(name, target, true);
		if (first == null) { Record(name, ["first grant failed"]); return; }
		var second = (CCitadelBaseAbility?)_buy.Invoke(null, [pawn, first, target, true, false]);
		if (second == null) { pawn.RemoveAbility(first); Record(name, ["duplicate grant failed"]); return; }
		uint a = first.EntityHandle, b = second.EntityHandle;
		var data = SchemaObject.At<Schema.CitadelItemVData>(first.SubclassVData!.Handle);
		var roots = data.m_AutoIntrinsicModifiers.OfType<Schema.CModifierVData>().Select(m => m.EntryName).ToHashSet();
		if (name == "upgrade_trophy_collector") roots.Add(Trophy);
		string? recipient = name switch {
			"upgrade_dps_aura" => "upgrade_dps_aura/heroic_armor_aura/heroric_armor_buff",
			"upgrade_patrons_blessing" => "upgrade_patrons_blessing/modifier_patrons_blessing_aura/modifier_patrons_blessing_target_buffs",
			_ => null,
		};
		var findings = new List<string>();
		void Verify(string phase, uint source, bool equipped) {
			var effects = Effects(pawn, source);
			foreach (var id in roots)
				if (effects.GetValueOrDefault(id) != (equipped ? 1 : 0))
					findings.Add($"{phase} {id} x{effects.GetValueOrDefault(id)}");
			foreach (var id in effects.Keys.Except(roots))
				if (id != recipient) findings.Add($"{phase} unclassified {id}");
		}
		_sync.Invoke(null, [pawn]);
		Verify("original", a, true);
		Verify("copy", b, true);
		pawn.RemoveAbility(second);
		Timer.Once(3.Ticks(), () => {
			_sync.Invoke(null, [pawn]);
			Timer.Once(1.Ticks(), AfterCopyRemoved);
		});
		void AfterCopyRemoved() {
			Verify("after removing copy", a, true);
			Verify("removed copy", b, false);
			pawn.RemoveAbility(first);
			Timer.Once(3.Ticks(), () => {
				_sync.Invoke(null, [pawn]);
				Timer.Once(1.Ticks(), () => {
					Verify("empty", a, false);
					Verify("empty", b, false);
					if (recipient == null) { Record(name, findings); return; }
					// A recipient can outlive its provider until the next aura refresh.
					Timer.Once(2.Seconds(), () => {
						if (pawn.ModifierProp?.Modifiers.Any(m => m.SubclassVData?.Name == recipient) == true)
							findings.Add($"lingering aura {recipient}");
						Record(name, findings);
					});
				});
			});
		}
	}

	private void Record(string name, List<string> findings) {
		if (findings.Count > 0) _failed++;
		Console.WriteLine($"[ItemPassives] {name} {(findings.Count == 0 ? "PASS" : string.Join(", ", findings))}");
		Timer.Once(2.Ticks(), Next);
	}

	private void Cleanup() {
		if (_bot is { IsValid: true, Controller: { IsBot: true } player }) Server.Kick(player.Slot);
		_bot = null;
	}

	public override void OnUnload() => Cleanup();
}
