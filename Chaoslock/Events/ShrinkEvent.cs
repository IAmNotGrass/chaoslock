using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>Everyone shrinks until the event ends.</summary>
/// <remarks>
/// Uses Shrink Ray's own modifier, so it looks and plays like the item: smaller model, hitbox and
/// a lower camera. Should the game refuse it, falls back to scaling the model only.
/// </remarks>
public sealed class ShrinkEvent : PerPawnEffectEvent {
	public ShrinkEvent(ChaosConfig config) : base(config) { }

	public override string Id => "shrink";

	private const string Modifier = "upgrade_shrink_ray/modifier_shrink_ray";

	private readonly Dictionary<int, CBaseModifier> _modifiers = new();
	private readonly HashSet<int> _scaled = new();
	private bool _warned;

	protected override void Apply(CCitadelPlayerPawn pawn) {
		int slot = SlotOf(pawn);
		// Long enough for either a timed or a bonus event; End removes it early.
		float duration = EffectSeconds;
		using var kv = new KeyValues3();
		kv.SetFloat("duration", duration);
		var values = new Dictionary<string, float> { ["ShrinkDuration"] = duration };
		float scale = Config.ShrinkScale;
		if (WholeMatch && Config.WholeMatchShrinkScale > 0)
			values["ModelScaleGrowth"] = scale = Math.Clamp(Config.WholeMatchShrinkScale, 0.1f, 1f);
		var mod = pawn.AddModifier(Modifier, values, kv, caster: pawn);
		if (mod != null) {
			_modifiers[slot] = mod;
			return;
		}
		if (!_warned) {
			_warned = true;
			Console.WriteLine($"[Chaos] shrink: AddModifier(\"{Modifier}\") failed, scaling models instead (camera stays at normal height)");
		}
		pawn.SetScale(scale);
		_scaled.Add(slot);
	}

	protected override void Remove(CCitadelPlayerPawn pawn) {
		int slot = SlotOf(pawn);
		if (_modifiers.Remove(slot, out var mod)) {
			// Only while the pawn still lists it: death clears modifiers and leaves the pointer stale.
			var live = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle);
			if (live != null) pawn.RemoveModifier(live);
		}
		if (_scaled.Remove(slot)) pawn.SetScale(1f);
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_modifiers.Remove(slot);
		_scaled.Remove(slot);
	}

	public override void End() {
		base.End();
		_modifiers.Clear();
		_scaled.Clear();
	}
}
