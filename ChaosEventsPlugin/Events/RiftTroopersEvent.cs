using System.Numerics;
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
/// game pays from global rules), so a buffed trooper's death is noted when the killing blow
/// lands, and the trooper-kill souls paid right after it and the soul orbs dropped where it
/// fell are taken away.
/// </remarks>
public sealed class RiftTroopersEvent : ChaosEvent {
	public RiftTroopersEvent(ChaosConfig config) : base(config) { }

	public override string Id => "rift_troopers";

	// entity handle -> (trooper, original max health)
	private readonly Dictionary<uint, (CNPC_Trooper Trooper, int MaxHealth)> _buffed = new();

	// Where and when buffed troopers took a killing blow, for withholding their souls.
	private readonly List<(Vector3 Position, float Time)> _deaths = new();
	private readonly List<CBaseEntity> _orbsToRemove = new();
	private const float KillPayWindow = 0.3f, OrbWindow = 1.5f, OrbRadius = 400f;

	private static readonly HashSet<string> TrooperOrbs = new(StringComparer.Ordinal) { "xp_orb_trooper", "xp_orb_siege_trooper" };

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_buffed.Clear();
		_deaths.Clear();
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

	public override bool WantsFrameTick => true;

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		var attacker = args.Info.Attacker;
		if (attacker != null && _buffed.ContainsKey(attacker.EntityHandle))
			args.Info.Damage *= Config.RiftDamageMult;

		var victim = args.Entity;
		if (_buffed.ContainsKey(victim.EntityHandle) && victim.IsAlive && args.Info.Damage >= victim.Health)
			_deaths.Add((victim.Position, GlobalVars.CurTime));
		return HookResult.Continue;
	}

	public override HookResult OnModifyCurrency(ModifyCurrencyEvent args) {
		if (args.Amount <= 0 || args.Source is not (ECurrencySource.ELaneTrooperKill or ECurrencySource.EDeniedFromEnemy))
			return HookResult.Continue;
		float now = GlobalVars.CurTime;
		return _deaths.Any(d => now - d.Time <= KillPayWindow) ? HookResult.Stop : HookResult.Continue;
	}

	public override void OnEntitySpawned(EntitySpawnedEvent args) {
		var e = args.Entity;
		if (!TrooperOrbs.Contains(e.DesignerName)) return;
		float now = GlobalVars.CurTime;
		var pos = e.Position;
		if (_deaths.Any(d => now - d.Time <= OrbWindow && Vector3.Distance(d.Position, pos) <= OrbRadius))
			_orbsToRemove.Add(e); // not from inside its own spawn callback
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var orb in _orbsToRemove)
			if (orb.IsValid) orb.Remove();
		_orbsToRemove.Clear();
		float now = GlobalVars.CurTime;
		_deaths.RemoveAll(d => now - d.Time > OrbWindow);
	}

	public override void End() {
		_deaths.Clear();
		_orbsToRemove.Clear();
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
