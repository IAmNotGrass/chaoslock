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
		_diagLines = 0;
		_loggedRemovals = 0;
		_loggedSpawns = 0;
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (++_tick % ScanEveryTicks != 0) return;
		CapPieceCooldowns();
		CapAbilities(pawns);
		if (_tick % 64 == 0 && _diagLines < 8) ReportChessCooldowns(pawns);
		if (_tick % 1024 == 0) _abilities.Clear();
	}

	private int _diagLines;
	private static readonly SchemaAccessor<float> _chargeEnd = new("CCitadelBaseAbility"u8, "m_flChargeRechargeEnd"u8);

	/// <summary>
	/// For the test log, once a second while Solomon is around (up to 8 lines): how many pieces
	/// the lookup finds, every modifier on him with time left (whatever it's tied to), every one of
	/// his abilities with a cooldown or recharge running, and each piece's timers. Moving pieces
	/// kept a cooldown through four fixes, and the narrower report found nothing at all.
	/// </summary>
	private void ReportChessCooldowns(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var pawn in pawns) {
			if (!pawn.AbilityComponent.Abilities.Any(a => a.IsValid && a.AbilityName.StartsWith("ability_chessmaster_", StringComparison.Ordinal))) continue;
			var found = new List<string>();
			foreach (var m in pawn.ModifierProp?.Modifiers ?? []) {
				float left = _modDuration.Get(m.Handle) - (now - _modCreated.Get(m.Handle));
				if (left <= 0.05f || left > 600f) continue;
				var source = CBaseEntity.FromHandle(_modAbility.Get(m.Handle));
				found.Add($"mod {m.SubclassVData?.Name} from {source?.As<CCitadelBaseAbility>()?.AbilityName ?? source?.DesignerName ?? "-"} {left:F1}s");
			}
			foreach (var a in pawn.AbilityComponent.Abilities) {
				if (!a.IsValid) continue;
				if (a.CooldownEnd - now > 0.05f) found.Add($"{a.AbilityName} cd {a.CooldownEnd - now:F1}s");
				if (_chargeEnd.Get(a.Handle) - now > 0.05f) found.Add($"{a.AbilityName} recharge {_chargeEnd.Get(a.Handle) - now:F1}s");
			}
			var pieces = Kits.ChessPieces();
			foreach (var piece in pieces) {
				float left = _pieceCooldownEnd.Get(piece.Handle) - now;
				if (left > 0.05f) found.Add($"{piece.DesignerName} piece cd {left:F1}s");
				foreach (var m in piece.ModifierProp?.Modifiers ?? []) {
					float ml = _modDuration.Get(m.Handle) - (now - _modCreated.Get(m.Handle));
					if (ml > 0.05f && ml < 600f) found.Add($"{piece.DesignerName} mod {m.SubclassVData?.Name} {ml:F1}s");
				}
			}
			if (found.Count == 0 && pieces.Length == 0) continue;
			_diagLines++;
			Console.WriteLine($"[Chaos] no_cooldown: Solomon {pawn.Controller?.PlayerName}: {pieces.Length} piece(s) found; {(found.Count == 0 ? "nothing running" : string.Join("; ", found))}");
		}
	}

	private int _loggedSpawns;

	/// <summary>Names of pieces as they appear, to check the lookup's names against the real ones.</summary>
	public override void OnEntitySpawned(EntitySpawnedEvent args) {
		var e = args.Entity;
		if (_loggedSpawns >= 6 || !(e.DesignerName.Contains("chess", StringComparison.OrdinalIgnoreCase) || (e.SubclassVData?.Name?.Contains("chess", StringComparison.OrdinalIgnoreCase) ?? false))) return;
		_loggedSpawns++;
		Console.WriteLine($"[Chaos] no_cooldown: spawned {e.DesignerName} (subclass {e.SubclassVData?.Name}, class {e.Classname})");
	}

	// Cache by full entity handle, including its serial. A hero may borrow a
	// different kit or replace an item while the event is running.
	private readonly Dictionary<uint, (bool Fast, bool Chess, bool Channel)> _abilities = new();

	private void CapAbilities(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var pawn in pawns) {
			if (!pawn.IsValid || !pawn.IsAlive) continue;
			bool chess = false;
			foreach (var a in pawn.AbilityComponent.Abilities) {
				if (!a.IsValid) continue;
				if (!_abilities.TryGetValue(a.EntityHandle, out var rule)) {
					var name = a.AbilityName;
					bool piece = name.StartsWith("ability_chessmaster_", StringComparison.Ordinal);
					rule = (piece || ((a.IsSignature || a.IsActiveItem) && !UnlimitedPolicy.KeepCooldown(name)), piece, UnlimitedPolicy.Channel(name));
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
			if (chess) ExpireMoveCooldowns(pawn, now);
		}
	}

	private static readonly SchemaAccessor<float> _modDuration = new("CBaseModifier"u8, "m_flDuration"u8);
	private static readonly SchemaAccessor<float> _modCreated = new("CBaseModifier"u8, "m_flCreationTime"u8);
	private static readonly SchemaAccessor<uint> _modAbility = new("CBaseModifier"u8, "m_hAbility"u8);

	private static int _loggedRemovals;

	/// <summary>
	/// Moving a piece puts modifier_movechesspiececooldown on the piece ("cooldown") and on
	/// Solomon ("cooldownplayer"), lasting the ability's MoveCooldown (3 s bishop, 5 s queen).
	/// Those are removed. Shortening their duration in place wasn't enough: the server's timers
	/// ran out (the test log showed nothing left running) but the client, which predicts the move
	/// cooldown with its own copy and never got the new duration, still blocked the next move.
	/// A removal is sent to clients.
	/// </summary>
	private static void ExpireMoveCooldowns(CBaseEntity e, float now) {
		foreach (var m in (e.ModifierProp?.Modifiers ?? []).ToList()) {
			// Full subclass names: "ability_chessmaster_movechesspiece/cooldown" (seen in the test log)
			// and ".../cooldownplayer". Matching the bare "cooldown" found nothing.
			// The name alone: the piece's cooldown modifier doesn't point back to a chess ability
			// (m_hAbility), so requiring one skipped it every time.
			if (m.SubclassVData?.Name is not { } name || !name.StartsWith("ability_chessmaster_", StringComparison.Ordinal)
				|| !(name.EndsWith("/cooldown", StringComparison.Ordinal) || name.EndsWith("/cooldownplayer", StringComparison.Ordinal))) continue;
			float left = _modDuration.Get(m.Handle) - (now - _modCreated.Get(m.Handle));
			e.RemoveModifier(m);
			if (_loggedRemovals++ < 5)
				Console.WriteLine($"[Chaos] no_cooldown: removed {name} from {e.DesignerName}, {left:F1}s left");
		}
	}

	private static void CapPieceCooldowns() {
		float now = GlobalVars.CurTime;
		foreach (var piece in Kits.ChessPieces()) {
			ExpireMoveCooldowns(piece, now);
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
