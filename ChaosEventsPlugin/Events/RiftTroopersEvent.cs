using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Every lane trooper on both teams fights like a rift (KOTH) trooper: bigger, tougher, harder hitting.
/// </summary>
/// <remarks>
/// The game's own rift buff (CCitadel_Modifier_KothTrooperBuff) lives inline in the rift's VData
/// with no name AddModifier can find, so this recreates its three effects (model scale, health,
/// damage) directly. Troopers that spawn during the event are buffed on the next tick; survivors
/// go back to normal when the event ends.
///
/// Like real rift troopers they're worth no souls. Troopers carry no bounty of their own (the
/// game pays from global rules, partly as orbs), so a buffed trooper never gets to die: its
/// killing blow is cancelled and it is removed from the map on the next tick instead, which
/// pays nothing and drops nothing.
/// </remarks>
public sealed class RiftTroopersEvent : ChaosEvent {
	public RiftTroopersEvent(ChaosConfig config) : base(config) { }

	public override string Id => "rift_troopers";

	// entity handle -> (trooper, original max health)
	private readonly Dictionary<uint, (CNPC_Trooper Trooper, int MaxHealth)> _buffed = new();

	// Buffed troopers that took a killing blow, waiting to be removed next tick.
	private readonly Dictionary<uint, CNPC_Trooper> _doomed = new();

	private bool _starting;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_buffed.Clear();
		_doomed.Clear();
		_landing.Clear();
		_spawned.Clear();
		_starting = true;
		Tick(pawns);
		_starting = false;
	}

	// Troopers spawned since the last tick; scanning all entities every second cost a frame spike.
	private readonly List<CBaseEntity> _spawned = new();

	public override void OnEntitySpawned(EntitySpawnedEvent args) {
		if (args.Entity.DesignerName.StartsWith("trooper_", StringComparison.Ordinal)) _spawned.Add(args.Entity);
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		// The whole map once when the event starts, afterwards only what spawned meanwhile.
		IEnumerable<CNPC_Trooper> candidates = _starting
			? Entities.ByClass<CNPC_Trooper>()
			: _spawned.Where(e => e.IsValid).Select(e => e.As<CNPC_Trooper>()).OfType<CNPC_Trooper>();
		var batch = candidates.ToList();
		_spawned.Clear();
		foreach (var trooper in batch) {
			if (!trooper.IsAlive || _buffed.ContainsKey(trooper.EntityHandle)) continue;
			int max = trooper.MaxHealth;
			if (max <= 0) continue;
			_buffed[trooper.EntityHandle] = (trooper, max);
			SetMaxHealth(trooper, (int)(max * Config.RiftHealthMult));
			trooper.Health = (int)(trooper.Health * Config.RiftHealthMult);
			// Troopers already in lane grow now; new ones once they've landed (see ScaleLanded).
			if (_starting) trooper.SetScale(Config.RiftScale);
			else if (Config.RiftScaleNewTroopers) _landing[trooper.EntityHandle] = GlobalVars.CurTime;
		}
		ScaleLanded();
		// Forget the dead so the map doesn't grow all match.
		foreach (var h in _buffed.Where(kv => !kv.Value.Trooper.IsValid).Select(kv => kv.Key).ToList())
			_buffed.Remove(h);
	}

	// New troopers waiting to be scaled: entity handle -> when first seen.
	private readonly Dictionary<uint, float> _landing = new();
	private const float LandedAfterSeconds = 3f;

	/// <summary>
	/// Scales new troopers once they're off the zipline (no riding-zipline modifier) and have been
	/// around a few seconds. Growing while spawning or riding out dropped them through the world.
	/// </summary>
	private void ScaleLanded() {
		float now = GlobalVars.CurTime;
		foreach (var (handle, since) in _landing.ToList()) {
			if (!_buffed.TryGetValue(handle, out var entry) || !entry.Trooper.IsValid || !entry.Trooper.IsAlive) {
				_landing.Remove(handle);
				continue;
			}
			if (now - since < LandedAfterSeconds) continue;
			bool riding = entry.Trooper.ModifierProp?.Modifiers.Any(m => m.SubclassVData?.Name?.Contains("riding_zipline", StringComparison.OrdinalIgnoreCase) == true) ?? false;
			if (riding) continue;
			entry.Trooper.SetScale(Config.RiftScale);
			_landing.Remove(handle);
		}
	}

	public override bool WantsFrameTick => true;

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		var attacker = args.Info.Attacker;
		if (attacker != null && _buffed.ContainsKey(attacker.EntityHandle))
			args.Info.Damage *= Config.RiftDamageMult;

		var victim = args.Entity;
		uint handle = victim.EntityHandle;
		if (_doomed.ContainsKey(handle)) return HookResult.Stop;
		if (_buffed.TryGetValue(handle, out var entry) && victim.IsAlive && args.Info.Damage >= victim.Health) {
			_doomed[handle] = entry.Trooper;
			return HookResult.Stop;
		}
		return HookResult.Continue;
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (_doomed.Count == 0) return;
		foreach (var (handle, trooper) in _doomed) {
			_buffed.Remove(handle);
			if (trooper.IsValid) trooper.Remove();
		}
		_doomed.Clear();
	}

	public override void End() {
		_landing.Clear();
		_spawned.Clear();
		FrameTick([]); // finish off anyone already doomed
		foreach (var (trooper, max) in _buffed.Values) {
			if (!trooper.IsValid || !trooper.IsAlive) continue;
			SetMaxHealth(trooper, max);
			trooper.Health = Math.Clamp((int)(trooper.Health / Config.RiftHealthMult), 1, max);
			trooper.SetScale(1f);
		}
		_buffed.Clear();
	}

	private static void SetMaxHealth(CBaseEntity e, int value) => e.SetField("CBaseEntity"u8, "m_iMaxHealth"u8, value);
}
