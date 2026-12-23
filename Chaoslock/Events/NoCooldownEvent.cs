using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>Shorten repeatable casts individually, so lasting effects retain native cooldowns.</summary>
public sealed class NoCooldownEvent : ChaosEvent {
	private readonly UnlimitedEffects _effects;
	internal NoCooldownEvent(ChaosConfig config, UnlimitedEffects effects) : base(config) => _effects = effects;
	public override string Id => "no_cooldown";
	private const float CooldownSeconds = 0.1f;
	private float _started;
	private int _tick;
	private static readonly SchemaAccessor<float> _chargeStart = new("CCitadelBaseAbility"u8, "m_flChargeRechargeStart"u8);
	private static readonly SchemaAccessor<float> _pieceCooldownStart = new("CNPC_ChessPiece"u8, "m_tCooldownStartTime"u8);
	private static readonly SchemaAccessor<float> _pieceCooldownEnd = new("CNPC_ChessPiece"u8, "m_tCooldownEndTime"u8);
	private const int ScanEveryTicks = 4;

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_tick = 0;
		_abilities.Clear();
		_started = GlobalVars.CurTime;
		Kits.FindExistingPieces();
	}

	internal override bool FrameDue() => ++_tick % ScanEveryTicks == 0;

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		CapPieceCooldowns();
		CapAbilities(pawns);
		if (_tick % 1024 == 0) _abilities.Clear();
	}

	private static readonly SchemaAccessor<float> _chargeEnd = new("CCitadelBaseAbility"u8, "m_flChargeRechargeEnd"u8);

	public override void OnEntitySpawned(EntitySpawnedEvent args) =>
		Kits.TrackSpawn(args.Entity, args.Entity.DesignerName);

	// Cache by full entity handle, including its serial. A hero may borrow a
	// different kit or replace an item while the event is running.
	private readonly Dictionary<uint, (bool Fast, bool Chess, bool Channel, EAbilitySlot Slot)> _abilities = new();

	private void CapAbilities(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var pawn in pawns) {
			if (!pawn.IsValid || !pawn.IsAlive) continue;
			bool chess = false;
			foreach (var a in pawn.AbilityComponent.Abilities) {
				if (!a.IsValid) continue;
				var slot = a.AbilitySlot;
				if (!_abilities.TryGetValue(a.EntityHandle, out var rule) || rule.Slot != slot) {
					var name = a.AbilityName;
					bool piece = name.StartsWith("ability_chessmaster_", StringComparison.Ordinal);
					rule = (piece || ((a.IsSignature || ItemSlots.IsActive(slot)) && !UnlimitedPolicy.KeepCooldown(name)), piece, UnlimitedPolicy.Channel(name), slot);
					_abilities[a.EntityHandle] = rule;
				}
				if (rule.Channel && a.IsChanneling) _effects.MaintainChannel(pawn, a);
				if (!rule.Fast) continue;
				chess |= rule.Chess;
				float end = a.CooldownEnd;
				float capped = UnlimitedPolicy.Cap(a.CooldownStart, end, _started, now);
				if (capped < end) a.CooldownEnd = capped;
				float recharge = _chargeEnd.Get(a.Handle);
				if (recharge <= now) continue;
				float next = UnlimitedPolicy.Cap(_chargeStart.Get(a.Handle), recharge, _started, now);
				if (next < recharge) _chargeEnd.Set(a.Handle, next);
			}
			if (chess) ExpireMoveCooldowns(pawn);
		}
	}

	/// <summary>
	/// Moving a piece puts modifier_movechesspiececooldown on the piece ("cooldown") and on
	/// Solomon ("cooldownplayer"), lasting the ability's MoveCooldown (3 s bishop, 5 s queen).
	/// Those are removed. Shortening their duration in place wasn't enough: the server's timers
	/// ran out (the test log showed nothing left running) but the client, which predicts the move
	/// cooldown with its own copy and never got the new duration, still blocked the next move.
	/// A removal is sent to clients.
	/// </summary>
	private static void ExpireMoveCooldowns(CBaseEntity e) {
		foreach (var m in (e.ModifierProp?.Modifiers ?? []).ToList()) {
			// Full subclass names: "ability_chessmaster_movechesspiece/cooldown" (seen in the test log)
			// and ".../cooldownplayer". Matching the bare "cooldown" found nothing.
			// The name alone: the piece's cooldown modifier doesn't point back to a chess ability
			// (m_hAbility), so requiring one skipped it every time.
			if (m.SubclassVData?.Name is not { } name || !name.StartsWith("ability_chessmaster_", StringComparison.Ordinal)
				|| !(name.EndsWith("/cooldown", StringComparison.Ordinal) || name.EndsWith("/cooldownplayer", StringComparison.Ordinal))) continue;
			e.RemoveModifier(m);
		}
	}

	private static void CapPieceCooldowns() {
		float now = GlobalVars.CurTime;
		foreach (var piece in Kits.ChessPieces()) {
			ExpireMoveCooldowns(piece);
			float end = _pieceCooldownEnd.Get(piece.Handle);
			if (end <= now + CooldownSeconds) continue;
			float start = Math.Min(_pieceCooldownStart.Get(piece.Handle), now);
			_pieceCooldownEnd.Set(piece.Handle, Math.Max(now, start + CooldownSeconds));
		}
	}

	public override void End() {
		_abilities.Clear();
		_effects.EndWindow();
	}
}
