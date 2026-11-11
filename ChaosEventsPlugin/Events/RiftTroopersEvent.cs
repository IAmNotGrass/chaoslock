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
/// </remarks>
public sealed class RiftTroopersEvent : ChaosEvent {
	public RiftTroopersEvent(ChaosConfig config) : base(config) { }

	public override string Id => "rift_troopers";

	// entity handle -> (trooper, original max health)
	private readonly Dictionary<uint, (CNPC_Trooper Trooper, int MaxHealth)> _buffed = new();

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_buffed.Clear();
		Tick(pawns);
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var trooper in Entities.ByClass<CNPC_Trooper>()) {
			if (!trooper.IsAlive || _buffed.ContainsKey(trooper.EntityHandle)) continue;
			int max = trooper.MaxHealth;
			if (max <= 0) continue;
			_buffed[trooper.EntityHandle] = (trooper, max);
			SetMaxHealth(trooper, (int)(max * Config.RiftHealthMult));
			trooper.Health = (int)(trooper.Health * Config.RiftHealthMult);
			trooper.SetScale(Config.RiftScale);
		}
		// Forget the dead so the map doesn't grow all match.
		foreach (var h in _buffed.Where(kv => !kv.Value.Trooper.IsValid).Select(kv => kv.Key).ToList())
			_buffed.Remove(h);
	}

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		var attacker = args.Info.Attacker;
		if (attacker != null && _buffed.ContainsKey(attacker.EntityHandle))
			args.Info.Damage *= Config.RiftDamageMult;
		return HookResult.Continue;
	}

	public override void End() {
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
