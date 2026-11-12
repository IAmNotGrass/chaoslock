using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone gets a fixed set of items for the event. Items a player already owned are left
/// alone; only what the event handed out is taken back at the end.
/// </summary>
public sealed class GiveItemsEvent : ChaosEvent {
	private readonly string _id;
	private readonly Func<ChaosConfig, List<string>> _items;

	public GiveItemsEvent(ChaosConfig config, string id, Func<ChaosConfig, List<string>> items, Func<ChaosConfig, bool>? enhanced = null) : base(config) {
		_id = id;
		_items = items;
		_enhanced = enhanced ?? (_ => false);
	}

	private readonly Func<ChaosConfig, bool> _enhanced;

	public override string Id => _id;

	// slot -> items this event gave them
	private readonly Dictionary<int, List<string>> _given = new();

	public override bool CanStart() {
		foreach (var name in _items(Config).Where(i => !ItemInfo.Exists(i)))
			Console.WriteLine($"[Chaos] {_id}: \"{name}\" not found in item data; will try to give it anyway");
		return _items(Config).Count > 0;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_given.Clear();
		Tick(pawns);
	}

	// Late joiners are equipped on the next tick.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || _given.ContainsKey(slot)) continue;
			var given = new List<string>();
			foreach (var item in _items(Config)) {
				if (pawn.AbilityComponent.FindAbilityByName(item) != null) continue;
				if (pawn.AddItem(item, _enhanced(Config)) != null) given.Add(item);
				else Console.WriteLine($"[Chaos] {_id}: could not give {item} to {pawn.Controller?.PlayerName} (inventory full?)");
			}
			_given[slot] = given;
		}
	}

	public override void OnPlayerLeft(int slot) => _given.Remove(slot);

	public override void End() {
		foreach (var (slot, items) in _given) {
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			foreach (var item in items) RemoveItemAndEffects(pawn, item);
		}
		_given.Clear();
	}
}
