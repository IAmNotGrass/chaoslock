using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Buffs that heroes' abilities put on themselves or teammates don't run out until the event ends.
/// </summary>
/// <remarks>
/// Works on the modifier's own duration, so it covers effects timed by a modifier (most self
/// buffs, ultimates like transformations). Effects the ability ends by itself (channels, toggles)
/// are unaffected. Debuffs on enemies are left alone on purpose: an endless stun ends the game.
/// When the event ends every stretched modifier gets its original duration back, so anything
/// older than that expires straight away.
/// </remarks>
public sealed class InfiniteDurationEvent : ChaosEvent {
	public InfiniteDurationEvent(ChaosConfig config) : base(config) { }

	public override string Id => "infinite_duration";

	private const float Endless = 99999f;
	private static readonly SchemaAccessor<float> _duration = new("CBaseModifier"u8, "m_flDuration"u8);
	private static readonly SchemaAccessor<uint> _caster = new("CBaseModifier"u8, "m_hCaster"u8);
	private static readonly SchemaAccessor<uint> _ability = new("CBaseModifier"u8, "m_hAbility"u8);
	private static readonly SchemaAccessor<int> _serial = new("CBaseModifier"u8, "m_nSerialNumber"u8);

	// modifier pointer -> (owner slot, serial, original duration). The serial tells a modifier
	// apart from a newer one that was allocated at the same address.
	private readonly Dictionary<nint, (int Slot, int Serial, float Duration)> _stretched = new();

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_stretched.Clear();
		FrameTick(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			if (!pawn.IsAlive || pawn.ModifierProp is not { } prop) continue;
			foreach (var mod in prop.Modifiers) {
				int serial = _serial.Get(mod.Handle);
				if (_stretched.TryGetValue(mod.Handle, out var seen) && seen.Serial == serial) continue;
				float duration = _duration.Get(mod.Handle);
				if (duration <= 0f || duration >= Endless) continue; // permanent/intrinsic, or already ours

				if (CBaseEntity.FromHandle(_caster.Get(mod.Handle))?.As<CCitadelPlayerPawn>() is not { } caster) continue;
				if (caster.TeamNum != pawn.TeamNum) continue;
				if (CBaseEntity.FromHandle(_ability.Get(mod.Handle))?.As<CCitadelBaseAbility>() is not { IsSignature: true } ability) continue;
				// Solomon's pieces run on short state timers (the window to redirect a rook, ...);
				// stretched, those never ended and the rook couldn't be turned.
				if (ability.AbilityName.StartsWith("ability_chessmaster_", StringComparison.Ordinal)) continue;

				_stretched[mod.Handle] = (SlotOf(pawn), serial, duration);
				_duration.Set(mod.Handle, Endless);
			}
		}
	}

	public override void OnPlayerLeft(int slot) {
		foreach (var key in _stretched.Where(kv => kv.Value.Slot == slot).Select(kv => kv.Key).ToList())
			_stretched.Remove(key);
	}

	public override void End() {
		// Only touch modifiers still on their owner; the rest are gone and their pointers stale.
		foreach (var group in _stretched.GroupBy(kv => kv.Value.Slot)) {
			var live = PawnOf(group.Key)?.ModifierProp?.Modifiers.Select(m => m.Handle).ToHashSet();
			if (live == null) continue;
			foreach (var (handle, (_, serial, original)) in group)
				if (live.Contains(handle) && _serial.Get(handle) == serial)
					_duration.Set(handle, original);
		}
		_stretched.Clear();
	}
}
