using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone gets Silver's werewolf form until the next event.
/// </summary>
/// <remarks>
/// The modifier is given a duration slightly longer than the event so it still wears off
/// if the plugin is unloaded mid-event without a clean End().
/// </remarks>
public sealed class WerewolfEvent : PerPawnEffectEvent {
	public WerewolfEvent(ChaosConfig config) : base(config) { }

	public override string Id => "werewolf";

	private readonly Dictionary<int, CBaseModifier> _modifiers = new();

	protected override void Apply(CCitadelPlayerPawn pawn) {
		using var kv = new KeyValues3();
		kv.SetFloat("duration", Config.IntervalSeconds + 5f);
		var mod = pawn.AddModifier(Config.WerewolfModifier, kv, caster: pawn);
		if (mod == null) {
			Console.WriteLine($"[Chaos] werewolf: AddModifier(\"{Config.WerewolfModifier}\") failed on {pawn.Controller?.PlayerName}");
			return;
		}
		_modifiers[SlotOf(pawn)] = mod;
	}

	protected override void Remove(CCitadelPlayerPawn pawn) {
		if (!_modifiers.Remove(SlotOf(pawn), out var mod)) return;
		// The stored pointer is stale if the modifier already went away (death, cleanse),
		// so only remove it while the pawn still lists it.
		var live = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle);
		if (live != null)
			pawn.RemoveModifier(live);
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_modifiers.Remove(slot);
	}

	public override void End() {
		base.End();
		_modifiers.Clear();
	}
}
