using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Unlimited power: every cooldown is a fixed 0.1 s, and the buffs abilities put on you and your
/// team don't run out (<see cref="InfiniteDurationEvent"/>) until the event ends.
/// </summary>
/// <remarks>
/// Cooldowns use the game's own cap, <c>citadel_ability_cooldown_max</c> (the switch behind fast
/// cooldowns in custom lobbies), restored when the event ends. Solomon's pieces keep their own
/// move cooldown (CNPC_ChessPiece m_tCooldownEndTime), which the cap doesn't reach; those are
/// cut to the same 0.1 s here.
/// </remarks>
public sealed class NoCooldownEvent : ChaosEvent {
	public NoCooldownEvent(ChaosConfig config) : base(config) => _durations = new InfiniteDurationEvent(config);

	public override string Id => "no_cooldown";

	private const string CapConVar = "citadel_ability_cooldown_max";
	private const float CooldownSeconds = 0.1f;
	// Buffs last seconds; looking for new ones every few ticks is plenty.
	private const int DurationScanEveryTicks = 4;

	private readonly InfiniteDurationEvent _durations;
	private float? _previousCap;
	private int _tick;
	private static readonly SchemaAccessor<float> _pieceCooldownStart = new("CNPC_ChessPiece"u8, "m_tCooldownStartTime"u8);
	private static readonly SchemaAccessor<float> _pieceCooldownEnd = new("CNPC_ChessPiece"u8, "m_tCooldownEndTime"u8);
	private const int PieceScanEveryTicks = 4;

	public override bool WantsFrameTick => true;

	public override bool CanStart() {
		if (ConVar.Find(CapConVar) != null) return true;
		Console.WriteLine($"[Chaos] no_cooldown: {CapConVar} not found");
		return false;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_tick = 0;
		_isChess.Clear();
		Kits.FindExistingPieces();
		_diagLines = 0;
		_loggedRemovals = 0;
		_loggedSpawns = 0;
		if (ConVar.Find(CapConVar) is { } cap) {
			_previousCap = cap.GetFloat();
			cap.SetFloat(CooldownSeconds);
		}
		_durations.Start(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (++_tick % DurationScanEveryTicks == 0)
			_durations.FrameTick(pawns);
		if (_tick % PieceScanEveryTicks == 0) {
			CapPieceCooldowns();
			CapChessAbilities(pawns);
		}
		if (_tick % 64 == 0 && _diagLines < 8) ReportChessCooldowns(pawns);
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

	/// <summary>
	/// Solomon's moves (moving a piece with ability 1 or the queen) still went on cooldown under the
	/// cap: they're timed on his chess abilities, the hidden move/trigger ones included, by a path
	/// the cap doesn't see. Cut those directly.
	/// </summary>
	private void CapChessAbilities(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var pawn in pawns) {
			bool chess = false;
			foreach (var a in pawn.AbilityComponent.Abilities) {
				if (!a.IsValid || !IsChess(a)) continue;
				chess = true;
				if (a.CooldownEnd > now + CooldownSeconds)
					a.CooldownEnd = Math.Max(now, Math.Min(a.CooldownStart, now) + CooldownSeconds);
			}
			// Only a player with Solomon's kit carries his move cooldown.
			if (chess) ExpireMoveCooldowns(pawn, now);
		}
	}

	// Whether an ability (by handle) is one of Solomon's. Names are read once per ability:
	// reading every name of every player 16 times a second was most of this event's cost.
	private readonly Dictionary<uint, bool> _isChess = new();

	private bool IsChess(CCitadelBaseAbility a) {
		if (!_isChess.TryGetValue(a.EntityHandle, out bool chess))
			_isChess[a.EntityHandle] = chess = a.AbilityName.StartsWith("ability_chessmaster_", StringComparison.Ordinal);
		return chess;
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

	public override void OnPlayerLeft(int slot) => _durations.OnPlayerLeft(slot);

	// Cooldowns started during the event run out on their own afterwards; stretched buffs get
	// their original durations back.
	public override void End() {
		if (_previousCap is { } prev) ConVar.Find(CapConVar)?.SetFloat(prev);
		_previousCap = null;
		_isChess.Clear();
		_durations.End();
	}
}
