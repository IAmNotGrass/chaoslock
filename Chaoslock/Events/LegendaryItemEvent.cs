using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Every player receives one random Street Brawl legendary item, or several as a match rule. Taken back when the event
/// ends unless <see cref="ChaosConfig.LegendaryKeepAfterEvent"/> is set.
/// </summary>
public sealed class LegendaryItemEvent : ChaosEvent {
	public LegendaryItemEvent(ChaosConfig config) : base(config) { }

	public override string Id => "legendary_item";

	private static readonly Random _rng = new();

	// slot -> successfully granted items, never pre-existing ones
	private readonly Dictionary<int, List<string>> _given = new();
	// Names already reported as unknown, so the log says it once.
	private readonly HashSet<string> _reported = new();

	/// <summary>
	/// Configured names the game knows. Checked when the event is about to run, not at plugin
	/// load: item data isn't there until a map has loaded, and then everything looks unknown.
	/// </summary>
	private List<string> Items() {
		var known = new List<string>();
		foreach (var name in Config.LegendaryItems.Keys) {
			if (ItemInfo.Exists(name)) known.Add(name);
			else if (_reported.Add(name)) Console.WriteLine($"[Chaos] legendary_item: unknown item \"{name}\", skipped");
		}
		// If the lookup itself is broken nothing checks out; try them all and let AddItem decide.
		return known.Count > 0 ? known : Config.LegendaryItems.Keys.ToList();
	}

	public override bool CanStart() => Items().Count > 0;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_given.Clear();
		Tick(pawns);
	}

	// Late joiners get their item on the next tick.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || _given.ContainsKey(slot)) continue;
			// Mark even on failure so a full inventory isn't retried every second.
			var given = _given[slot] = new();
			string? TryGive(string item, bool enhanced) {
				if (pawn.AbilityComponent.FindAbilityByName(item) != null) return null;
				var label = Config.LegendaryItems.GetValueOrDefault(item, item);
				if (!ItemInfo.CanBeImbued(item))
					return pawn.AddItem(item, enhanced) != null ? label : null;
				var target = ImbueOrder(pawn, item).FirstOrDefault(s => pawn.AddItem(item, s, enhanced) != null, EAbilitySlot.Invalid);
				return target == EAbilitySlot.Invalid ? null : $"{label}（技能 {(int)target + 1}）";
			}
			var names = Draw(pawn.TeamNum, Items().OrderBy(_ => _rng.Next()), given, TryGive);
			if (given.Count > 0) {
				string detail = names.Count <= 3 ? string.Join("、", names) : $"共 {names.Count} 件";
				Hud.Announce("你获得了传说物品", detail, RecipientFilter.Single(slot));
			}
			if (given.Count < DrawCount)
				Console.WriteLine($"[Chaos] legendary_item: granted {given.Count}/{DrawCount} to {pawn.Controller?.PlayerName}");
		}
	}

	private int DrawCount => WholeMatch ? Config.WholeMatchLegendaryCount : 1;

	// A shuffled pool of unique IDs is traversed once. Failed grants (full active slots,
	// no valid imbue target, already owned) don't consume a draw or enter the cleanup list.
	internal List<string> Draw(int team, IEnumerable<string> candidates, List<string> given, Func<string, bool, string?> tryGive) {
		bool enhanced = WholeMatch ? Config.WholeMatchLegendaryEnhanced ?? Config.LegendaryEnhanced : Config.LegendaryEnhanced;
		var names = new List<string>();
		var reserved = Config.ItemEffects.Where(e => e.Give && (e.Team == 0 || e.Team == team))
			.Select(e => e.Item).ToHashSet();
		foreach (var item in candidates) {
			if (!reserved.Add(item) || tryGive(item, enhanced) is not { } name) continue;
			given.Add(item);
			names.Add(name);
			if (given.Count == DrawCount) break;
		}
		return names;
	}

	/// <summary>
	/// Abilities the game lets this item go into (an item may refuse the ultimate, or passives),
	/// those with charges first, then the most upgraded; ties broken at random.
	/// </summary>
	internal static IEnumerable<EAbilitySlot> ImbueOrder(CCitadelPlayerPawn pawn, string item) =>
		Kits.Slots
			.Where(s => pawn.CanImbue(item, s))
			.Select(s => pawn.AbilityComponent.GetAbilityBySlot(s) is { IsValid: true } a
				? (Slot: s, Charges: a.MaxCharges > 1 ? 1 : 0, Points: System.Numerics.BitOperations.PopCount((uint)a.UpgradeBits))
				: (Slot: s, Charges: 0, Points: -1))
			.OrderByDescending(x => x.Charges).ThenByDescending(x => x.Points).ThenBy(_ => _rng.Next())
			.Select(x => x.Slot);

	public override void OnPlayerLeft(int slot) => _given.Remove(slot);

	public override void End() {
		if (!Config.LegendaryKeepAfterEvent) {
			foreach (var (slot, items) in _given) {
				var pawn = PawnOf(slot);
				if (pawn != null && pawn.IsValid)
					foreach (var item in items) RemoveItemAndEffects(pawn, item);
			}
		}
		_given.Clear();
	}
}
