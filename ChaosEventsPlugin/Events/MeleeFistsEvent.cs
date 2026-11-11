using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Fists only: everyone gets Crushing Fists and Runed Gauntlets, and is silenced and disarmed
/// for the event, so melee is all that's left. Re-applied after respawning.
/// </summary>
public sealed class MeleeFistsEvent : PerPawnEffectEvent {
	public MeleeFistsEvent(ChaosConfig config) : base(config) =>
		_items = new GiveItemsEvent(config, Id, c => c.MeleeItems, c => c.MeleeItemsEnhanced);

	public override string Id => "melee_fists";

	private const string Disarm = "modifier_citadel_disarmed";

	private readonly GiveItemsEvent _items;
	// slot -> the silence and disarm we applied
	private readonly Dictionary<int, List<CBaseModifier>> _applied = new();
	private string? _silence; // first configured silence modifier the game accepts
	private bool _silenceWarned;

	public override bool CanStart() => _items.CanStart();

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_applied.Clear();
		_items.Start(pawns);
		base.Start(pawns);
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_items.Tick(pawns);
		base.Tick(pawns);
	}

	protected override void Apply(CCitadelPlayerPawn pawn) {
		float duration = Math.Max(Config.IntervalSeconds, Config.BonusDurationSeconds) + 10f;
		var mods = new List<CBaseModifier>();
		if (Add(pawn, Disarm, duration) is { } disarm) mods.Add(disarm);
		if (AddSilence(pawn, duration) is { } silence) mods.Add(silence);
		_applied[SlotOf(pawn)] = mods;
	}

	/// <summary>The game has no stand-alone silence modifier; try the configured ones in order.</summary>
	private CBaseModifier? AddSilence(CCitadelPlayerPawn pawn, float duration) {
		if (_silence != null) return Add(pawn, _silence, duration);
		foreach (var name in Config.SilenceModifiers) {
			if (Add(pawn, name, duration) is not { } mod) continue;
			_silence = name;
			Console.WriteLine($"[Chaos] melee_fists: silencing with {name}");
			return mod;
		}
		if (!_silenceWarned) {
			_silenceWarned = true;
			Console.WriteLine("[Chaos] melee_fists: none of SilenceModifiers worked; players keep their abilities");
		}
		return null;
	}

	private static CBaseModifier? Add(CCitadelPlayerPawn pawn, string name, float duration) {
		using var kv = new KeyValues3();
		kv.SetFloat("duration", duration);
		return pawn.AddModifier(name, kv, caster: pawn);
	}

	protected override void Remove(CCitadelPlayerPawn pawn) {
		if (!_applied.Remove(SlotOf(pawn), out var mods)) return;
		var live = pawn.ModifierProp?.Modifiers.Select(m => m.Handle).ToHashSet() ?? [];
		foreach (var mod in mods)
			if (live.Contains(mod.Handle)) pawn.RemoveModifier(mod);
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_items.OnPlayerLeft(slot);
		_applied.Remove(slot);
	}

	public override void End() {
		base.End();
		_items.End();
		_applied.Clear();
	}
}
