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
		_starting = true;
		Tick(pawns);
		_starting = false;
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var trooper in Entities.ByClass<CNPC_Trooper>()) {
			if (!trooper.IsAlive || _buffed.ContainsKey(trooper.EntityHandle)) continue;
			int max = trooper.MaxHealth;
			if (max <= 0) continue;
			_buffed[trooper.EntityHandle] = (trooper, max);
			SetMaxHealth(trooper, (int)(max * Config.RiftHealthMult));
			trooper.Health = (int)(trooper.Health * Config.RiftHealthMult);
			// Troopers already in lane get the size too; ones spawning now would ride the zipline
			// scaled up and can fall out of the world.
			if (_starting || Config.RiftScaleNewTroopers) trooper.SetScale(Config.RiftScale);
		}
		// Forget the dead so the map doesn't grow all match.
		foreach (var h in _buffed.Where(kv => !kv.Value.Trooper.IsValid).Select(kv => kv.Key).ToList())
			_buffed.Remove(h);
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
