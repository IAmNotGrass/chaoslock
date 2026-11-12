using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Every player receives one random Street Brawl legendary item. Taken back when the event
/// ends unless <see cref="ChaosConfig.LegendaryKeepAfterEvent"/> is set.
/// </summary>
public sealed class LegendaryItemEvent : ChaosEvent {
	public LegendaryItemEvent(ChaosConfig config) : base(config) { }

	public override string Id => "legendary_item";

	private static readonly Random _rng = new();

	// slot -> item name given this event
	private readonly Dictionary<int, string> _given = new();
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
			_given[slot] = Give(pawn) ?? "";
		}
	}

	private string? Give(CCitadelPlayerPawn pawn) {
		// Shuffled candidates the player doesn't already own.
		var candidates = Items()
			.Where(i => pawn.AbilityComponent.FindAbilityByName(i) == null)
			.OrderBy(_ => _rng.Next())
			.ToList();

		foreach (var item in candidates) {
			string? imbuedInto = null;
			bool ok;
			if (ItemInfo.CanBeImbued(item)) {
				// The game's picker is client-side UI the server can't open, so the plugin picks.
				var slot = ImbueOrder(pawn, item).FirstOrDefault(s => pawn.AddItem(item, s, Config.LegendaryEnhanced) != null, EAbilitySlot.Invalid);
				ok = slot != EAbilitySlot.Invalid;
				if (ok) imbuedInto = $"，已镶嵌到第 {(int)slot + 1} 个技能";
			} else {
				ok = pawn.AddItem(item, Config.LegendaryEnhanced) != null;
			}
			if (ok) {
				Hud.Announce("你获得了传说物品", Config.LegendaryItems.GetValueOrDefault(item, item) + imbuedInto, RecipientFilter.Single(SlotOf(pawn)));
				return item;
			}
		}
		Console.WriteLine($"[Chaos] legendary_item: could not give any item to {pawn.Controller?.PlayerName}");
		return null;
	}

	/// <summary>
	/// Abilities the game lets this item go into (an item may refuse the ultimate, or passives),
	/// those with charges first, then the most upgraded; ties broken at random.
	/// </summary>
	private static IEnumerable<EAbilitySlot> ImbueOrder(CCitadelPlayerPawn pawn, string item) =>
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
			foreach (var (slot, item) in _given) {
				if (item.Length == 0) continue;
				var pawn = PawnOf(slot);
				if (pawn != null && pawn.IsValid)
					RemoveItemAndEffects(pawn, item);
			}
		}
		_given.Clear();
	}
}
