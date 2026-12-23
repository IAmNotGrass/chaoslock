using System.Numerics;
using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Sinner's Sacrifices (迷失者抉择) all over the map, every one fully charged: a heavy melee takes
/// its souls and the heavy-hit buffs, a light melee one buff. Unbroken vaults stay on the map until collected or the map resets.
/// </summary>
/// <remarks>
/// In server.dll the vault's "charge" is its health: its think sets it Critical (lights flashing)
/// while its health is 2-100 and Active above that, and a melee hit only succeeds when it lands
/// in Critical and would kill it. So each spawned vault is set to 2 health (kept there): it
/// flashes from the start and the first light or heavy melee is a success. Forcing the state
/// field at full health did nothing, the think set it straight back.
///
/// How many souls that one hit pays is logged (the first few payouts), to compare with a vault
/// broken the normal way; <see cref="ChaosConfig.SinnersBonusSouls"/> tops it up.
/// </remarks>
public sealed class SinnersSacrificeEvent : ChaosEvent {
	private readonly Action<CAI_BaseNPC> _onSpawn;
	public SinnersSacrificeEvent(ChaosConfig config, Action<CAI_BaseNPC> onSpawn) : base(config) => _onSpawn = onSpawn;

	public override string Id => "sinners_sacrifice";

	private const string Subclass = "neutral_sinners_sacrifice";
	private const int Charged = 2; // lowest health that still counts as Critical
	private const int NeutralTeam = 4;
	private static readonly SchemaAccessor<int> _goldOnDamage = new("CNPC_Neutral_SinnersSacrifice"u8, "m_nGoldToGiveOnDamage"u8);

	private readonly List<CAI_BaseNPC> _spawned = new();
	// slot -> when they last hit one of these vaults, to tie a soul payout to it
	private readonly Dictionary<int, float> _lastHit = new();
	private int _payoutsLogged;
	private float _nextCheck, _reportAt;
	private bool _loggedHit;
	private static readonly SchemaAccessor<int> _vaultState = new("CNPC_Neutral_SinnersSacrifice"u8, "m_iVaultState"u8);
	private const int Idle = 0, Active = 1, Critical = 2;

	// How many buffs a light / heavy success drops: VData shared by every vault, so set for the
	// event and put back after.
	private static readonly SchemaAccessor<int> _lightBuffs = new("CNPC_NeutralSinnerSacrificeVData"u8, "m_iVaultSuccessLightBuffDropCount"u8);
	private static readonly SchemaAccessor<int> _heavyBuffs = new("CNPC_NeutralSinnerSacrificeVData"u8, "m_iVaultSuccessHeavyBuffDropCount"u8);
	private nint _vdata;
	private (int Light, int Heavy) _originalBuffs;

	internal override bool FrameDue() => GlobalVars.CurTime >= _nextCheck;
	public override bool WantsFrameTick => true;
	internal override bool NeedsFramePawns => false;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_spawned.Clear();
		_lastHit.Clear();
		_payoutsLogged = 0;
		_loggedHit = false;
		_reportAt = GlobalVars.CurTime + 2f;
		var points = NavPoints.Pick(pawns, Config.SinnersCount, Config.SinnersMinSpacing);
		foreach (var point in points) {
			// Team 4 like the map's neutral camps; left at 0 (unassigned) players' melee didn't touch them.
			var vault = CAI_BaseNPC.Create(Subclass, point, team: NeutralTeam, angles: new Vector3(0f, Random.Shared.Next(360), 0f));
			if (vault == null) {
				Console.WriteLine($"[Chaos] {Id}: could not create {Subclass}");
				break;
			}
			vault.Health = Charged;
			_vaultState.Set(vault.Handle, Critical);
			// A camp sets the souls when it spawns one; spawned by hand it would pay nothing.
			_goldOnDamage.Set(vault.Handle, Gold());
			_spawned.Add(vault);
			_onSpawn(vault);
		}
		if (_vdata == 0 && _spawned.FirstOrDefault()?.SubclassVData is { } vdata) {
			_vdata = vdata.Handle;
			_originalBuffs = (_lightBuffs.Get(_vdata), _heavyBuffs.Get(_vdata));
			_lightBuffs.Set(_vdata, Config.SinnersLightBuffs);
			_heavyBuffs.Set(_vdata, Config.SinnersHeavyBuffs);
			Console.WriteLine($"[Chaos] {Id}: buffs per success light {_originalBuffs.Light} -> {Config.SinnersLightBuffs}, heavy {_originalBuffs.Heavy} -> {Config.SinnersHeavyBuffs}");
		}
		Console.WriteLine($"[Chaos] {Id}: spawned {_spawned.Count}/{Config.SinnersCount}" +
			(points.Count < Config.SinnersCount ? " (not enough spread-out navmesh points; lower SinnersMinSpacing?)" : "") +
			(_spawned.Count > 0 ? $", gold on damage {_goldOnDamage.Get(_spawned[0].Handle)}" : ""));
	}

	/// <summary>
	/// Souls one vault pays: <see cref="ChaosConfig.SinnersGold"/>, or when that's 0 the vault's own
	/// reward from npc_units (155, +1.08% per minute of match time) times
	/// <see cref="ChaosConfig.SinnersGoldScale"/> (2 by default).
	/// </summary>
	private int Gold() {
		if (Config.SinnersGold > 0) return Config.SinnersGold;
		float minutes = Math.Max(0f, (GlobalVars.CurTime - GameRules.GameStartTime) / 60f);
		return (int)Math.Round(155f * (1f + 0.0108f * minutes) * Config.SinnersGoldScale);
	}

	/// <summary>Keeps every vault at charged health (nothing should heal it, but cheap to check every 0.1 s).</summary>
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (now < _nextCheck) return;
		_nextCheck = now + 0.1f;
		_spawned.RemoveAll(v => !v.IsValid);
		foreach (var vault in _spawned) {
			if (vault.Health > Charged) vault.Health = Charged;
			// Untouched ones wait idle with their lights running; hold them in the flashing state.
			if (_vaultState.Get(vault.Handle) is Idle or Active) _vaultState.Set(vault.Handle, Critical);
			if (_goldOnDamage.Get(vault.Handle) <= 0) _goldOnDamage.Set(vault.Handle, Gold());
		}
		if (_reportAt > 0 && now >= _reportAt && _spawned.Count > 0) {
			// One look at the first vault after it has settled, for the test log.
			_reportAt = 0;
			var v = _spawned[0];
			Console.WriteLine($"[Chaos] {Id}: first vault health {v.Health}/{v.MaxHealth}, state {_vaultState.Get(v.Handle)} (1 active, 2 flashing), gold {_goldOnDamage.Get(v.Handle)}, " +
				$"life {v.LifeState}, team {v.TeamNum}, modifiers: {string.Join(", ", v.ModifierProp?.Modifiers.Select(m => m.SubclassVData?.Name ?? "?") ?? [])}");
		}
	}

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		if (!_spawned.Any(v => v.Handle == args.Entity.Handle)) return HookResult.Continue;
		if (!_loggedHit) {
			_loggedHit = true;
			Console.WriteLine($"[Chaos] {Id}: a vault took {args.Info.Damage} {args.Info.CitadelDamageType} damage from {args.Info.Attacker?.DesignerName}, " +
				$"health {args.Entity.Health}, state {_vaultState.Get(args.Entity.Handle)}");
		}
		if (args.Info.Attacker?.As<CCitadelPlayerPawn>() is not { } pawn) return HookResult.Continue;
		int slot = SlotOf(pawn);
		_lastHit[slot] = GlobalVars.CurTime;
		if (Config.SinnersBonusSouls > 0 && args.Info.Damage >= args.Entity.Health)
			pawn.ModifyCurrency(ECurrencyType.EGold, Config.SinnersBonusSouls, ECurrencySource.ENeutralTrooperKill);
		return HookResult.Continue;
	}

	public override HookResult OnModifyCurrency(ModifyCurrencyEvent args) {
		if (_payoutsLogged >= 3 || args.CurrencyType != ECurrencyType.EGold || args.Amount <= 0) return HookResult.Continue;
		if (_lastHit.TryGetValue(SlotOf(args.Pawn), out var at) && GlobalVars.CurTime - at < 1f) {
			_payoutsLogged++;
			Console.WriteLine($"[Chaos] {Id}: {args.Pawn.Controller?.PlayerName} got {args.Amount} souls ({args.Source}) from a vault hit");
		}
		return HookResult.Continue;
	}

	public override void End() {
		// Release only this event’s tracking. The map keeps the entities and their markers.
		_spawned.Clear();
		if (_vdata != 0) {
			_lightBuffs.Set(_vdata, _originalBuffs.Light);
			_heavyBuffs.Set(_vdata, _originalBuffs.Heavy);
			_vdata = 0;
		}
	}
}
