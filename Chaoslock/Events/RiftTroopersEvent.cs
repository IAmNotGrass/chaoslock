using System.Numerics;
using DeadworksManaged.Api;
using DeadworksManaged.Game;
using ITimer = DeadworksManaged.Api.ITimer;

namespace Chaoslock.Events;

/// <summary>
/// Every lane trooper on both teams fights like a rift (KOTH) trooper: bigger, tougher, harder hitting.
/// </summary>
/// <remarks>
/// The game's rift buff is the rift zone's own trooper modifier (citadel_koth_cashin's
/// m_TrooperModifier, modifier_koth_trooper_buff "kothtrooper"): per rift level +100/120/140/160%
/// health and damage, 30-45% spirit resist, 25% melee resist, x1.57-1.66 model scale. It's
/// applied by that name (<see cref="ChaosConfig.RiftUseGameBuff"/>), which brings its look too.
/// Should the game refuse it, the same level-1 numbers are emulated: max health, model scale,
/// and damage dealt / taken scaled in the damage hook.
///
/// A trooper is buffed once it has landed: off the zipline (no zip-line modifier, its schedule not
/// a zip-line one) and at the same height for two checks in a row; growing in the air dropped
/// them through the world. Troopers already walking their lane when the event starts are buffed
/// at once, new ones a few seconds after spawning at the earliest. One that falls anyway right
/// after growing is put back where it stood, at normal size. Survivors go back to normal when
/// the event ends. (The engine's ground-entity flag isn't set for walking troopers, so it can't
/// be used: waiting on it left every new trooper unbuffed.)
///
/// Like real rift troopers they're worth no souls. Troopers carry no bounty of their own (the
/// game pays from global rules, partly as orbs), so a buffed trooper never gets to die: its
/// killing blow is cancelled and it is removed from the map on the next tick instead, which
/// pays nothing and drops nothing. Play the lane death effect independently at the final position.
/// </remarks>
public sealed class RiftTroopersEvent : ChaosEvent {
	private readonly Func<ITimer> _timer;
	public RiftTroopersEvent(ChaosConfig config, ITimer timer) : this(config, () => timer) { }
	internal RiftTroopersEvent(ChaosConfig config, Func<ITimer> timer) : base(config) => _timer = timer;

	internal static bool DeathReady { get; set; }
	internal const string DeathParticle = "particles/trooper/trooper_death_sn.vpcf";
	private bool _loggedDeathFailure;

	public override string Id => "rift_troopers";

	private const string GameBuff = "citadel_koth_cashin/kothtrooper";

	private sealed class Buffed {
		public required CNPC_Trooper Trooper;
		public int MaxHealth;          // before the emulated buff
		public CBaseModifier? Modifier; // the game's buff, when it took
	}

	// entity handle -> buffed trooper
	private readonly Dictionary<uint, Buffed> _buffed = new();
	// Buffed troopers that took a killing blow, waiting to be removed next tick.
	private readonly Dictionary<uint, CNPC_Trooper> _doomed = new();
	// Every lane trooper seen: the map's at the start (dormant ones too) and any spawned since. The
	// game keeps dead troopers dormant and wakes them for later waves instead of spawning new
	// ones, so a spawn hook alone missed nearly every new wave. Checked each tick, cheaper than
	// scanning all entities.
	private readonly Dictionary<uint, CNPC_Trooper> _known = new();
	private readonly List<CBaseEntity> _spawned = new();
	// Troopers waiting to land: entity handle -> (trooper, earliest buff time, last height, checks seen steady).
	private readonly Dictionary<uint, (CNPC_Trooper Trooper, float NotBefore, float LastZ, int Steady)> _landing = new();
	// Recently grown new troopers: entity handle -> (where they stood, when), watched for a fall.
	private readonly Dictionary<uint, (Vector3 Pos, float At)> _watch = new();

	private const float LandedAfterSeconds = 1.5f;
	// Landing is checked this often (two steady checks in a row = landed), so a trooper turns
	// about half a second after it touches down.
	private const float LandingCheckSeconds = 0.25f;
	private float _nextLandingCheck;
	private const float WatchSeconds = 6f, FallDistance = 250f;
	private bool _gameBuffFailed, _loggedBuff, _loggedFall, _loggedWaiting;

	public override bool WantsFrameTick => true;
	internal override bool NeedsFramePawns => false;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_buffed.Clear();
		_doomed.Clear();
		_landing.Clear();
		_watch.Clear();
		_spawned.Clear();
		_known.Clear();
		_loggedFall = false;
		_loggedWaiting = false;
		float now = GlobalVars.CurTime;
		foreach (var trooper in Entities.ByClass<CNPC_Trooper>()) {
			_known[trooper.EntityHandle] = trooper;
			if (!trooper.IsAlive || trooper.IsDormant || trooper.MaxHealth <= 0) continue;
			if (OnZipline(trooper)) _landing[trooper.EntityHandle] = (trooper, now, float.NaN, 0);
			else Buff(trooper);
		}
	}

	/// <summary>
	/// Still up on a zipline (or otherwise in the air): well above the navmesh under it. The
	/// zip-line modifier and schedule turned out not to be reliable (new troopers never counted as
	/// landed), and walking troopers don't set the engine's ground flag.
	/// </summary>
	private static bool OnZipline(CNPC_Trooper t) {
		var pos = t.Position;
		return Nav.GetGroundHeight(pos, 2000f) is not { } ground || pos.Z - ground > AirborneAbove;
	}
	private const float AirborneAbove = 64f;

	public override void OnEntitySpawned(EntitySpawnedEvent args) {
		if (args.Entity.DesignerName == "npc_trooper") _spawned.Add(args.Entity);
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var e in _spawned)
			if (e.IsValid && e.As<CNPC_Trooper>() is { } t) _known[t.EntityHandle] = t;
		_spawned.Clear();

		foreach (var (handle, t) in _known.ToList()) {
			if (!t.IsValid) {
				_known.Remove(handle);
				continue;
			}
			bool active = t.IsAlive && !t.IsDormant && t.MaxHealth > 0;
			if (_buffed.TryGetValue(handle, out var entry)) {
				// Back in the pool without passing through us: undo, so the next wave gets it fresh.
				if (!active) {
					Unbuff(entry);
					_buffed.Remove(handle);
				}
				continue;
			}
			// A trooper woken for a new wave (or a new one): buff it once it has landed.
			if (active) _landing.TryAdd(handle, (t, now + LandedAfterSeconds, float.NaN, 0));
		}

		CatchFalls(now);
		// Forget the dead so the map doesn't grow all match.
		foreach (var h in _buffed.Where(kv => !kv.Value.Trooper.IsValid).Select(kv => kv.Key).ToList())
			_buffed.Remove(h);
	}

	private void BuffLanded(float now) {
		foreach (var (handle, (t, notBefore, lastZ, steady)) in _landing.ToList()) {
			if (!t.IsValid || !t.IsAlive) {
				_landing.Remove(handle);
				continue;
			}
			float z = t.Position.Z;
			int nowSteady = !OnZipline(t) && !float.IsNaN(lastZ) && Math.Abs(z - lastZ) < 12f ? steady + 1 : 0;
			if (now < notBefore || nowSteady < 2 || t.IsDormant || t.MaxHealth <= 0) {
				_landing[handle] = (t, notBefore, z, nowSteady);
				if (!_loggedWaiting && now - notBefore > 20f) {
					// One look at a trooper that never seems to land, for the test log.
					_loggedWaiting = true;
					Console.WriteLine($"[Chaos] rift_troopers: a trooper hasn't landed after 20 s: z {z:F0}, navmesh {Nav.GetGroundHeight(t.Position, 2000f)?.ToString("F0") ?? "none"}, " +
						$"schedule {t.Schedule}, dormant {t.IsDormant}, modifiers {string.Join(", ", t.ModifierProp?.Modifiers.Select(m => m.SubclassVData?.Name ?? "?") ?? [])}");
				}
				continue;
			}
			_landing.Remove(handle);
			Buff(t);
		}
	}

	private void Buff(CNPC_Trooper t) {
		var entry = new Buffed { Trooper = t, MaxHealth = t.MaxHealth };
		var pos = t.Position;
		if (Config.RiftUseGameBuff && !_gameBuffFailed) {
			using var kv = new KeyValues3();
			kv.SetFloat("duration", EffectSeconds);
			entry.Modifier = t.AddModifier(GameBuff, kv, caster: t);
			if (entry.Modifier == null) {
				_gameBuffFailed = true;
				Console.WriteLine($"[Chaos] rift_troopers: the game's rift buff ({GameBuff}) was refused; emulating it");
			} else if (!_loggedBuff) {
				_loggedBuff = true;
				Console.WriteLine($"[Chaos] rift_troopers: using the game's rift buff ({GameBuff})");
			}
		}
		if (entry.Modifier == null) {
			SetMaxHealth(t, (int)(entry.MaxHealth * Config.RiftHealthMult));
			t.Health = (int)(t.Health * Config.RiftHealthMult);
			t.SetScale(Config.RiftScale);
		}
		_buffed[t.EntityHandle] = entry;
		_watch[t.EntityHandle] = (pos, GlobalVars.CurTime);
	}

	/// <summary>A freshly grown trooper that dropped well below where it stood is put back there, at normal size.</summary>
	private void CatchFalls(float now) {
		foreach (var (handle, (pos, at)) in _watch.ToList()) {
			if (now - at > WatchSeconds || !_buffed.TryGetValue(handle, out var entry) || !entry.Trooper.IsValid) {
				_watch.Remove(handle);
				continue;
			}
			var t = entry.Trooper;
			if (t.Position.Z > pos.Z - FallDistance) continue;
			Unbuff(entry);
			t.Teleport(position: pos + Vector3.UnitZ * 16f, velocity: Vector3.Zero);
			_buffed.Remove(handle);
			_watch.Remove(handle);
			if (!_loggedFall) {
				_loggedFall = true;
				Console.WriteLine("[Chaos] rift_troopers: a grown trooper fell through the floor; put back at normal size");
			}
		}
	}

	private static readonly ECitadelDamageType[] Resisted = [ECitadelDamageType.Ability, ECitadelDamageType.Melee];

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		var attacker = args.Info.Attacker;
		if (attacker != null && _buffed.TryGetValue(attacker.EntityHandle, out var hitter) && hitter.Modifier == null)
			args.Info.Damage *= Config.RiftDamageMult;

		var victim = args.Entity;
		uint handle = victim.EntityHandle;
		if (_doomed.ContainsKey(handle)) return HookResult.Stop;
		if (!_buffed.TryGetValue(handle, out var entry)) return HookResult.Continue;
		// Emulated resists (the game's buff has its own).
		if (entry.Modifier == null && Resisted.Contains(args.Info.CitadelDamageType))
			args.Info.Damage *= 1f - (args.Info.CitadelDamageType == ECitadelDamageType.Melee ? Config.RiftMeleeResist : Config.RiftSpiritResist) / 100f;
		if (victim.IsAlive && args.Info.Damage >= victim.Health) {
			_doomed[handle] = entry.Trooper;
			return HookResult.Stop;
		}
		return HookResult.Continue;
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (_landing.Count > 0 && now >= _nextLandingCheck) {
			_nextLandingCheck = now + LandingCheckSeconds;
			BuffLanded(now);
		}
		if (_doomed.Count == 0) return;
		foreach (var (handle, trooper) in _doomed) {
			_buffed.Remove(handle);
			_watch.Remove(handle);
			if (!trooper.IsValid || !trooper.IsAlive || trooper.IsDormant) continue;
			try {
				if (DeathReady) PlayDeath(trooper);
			} catch (Exception ex) {
				if (!_loggedDeathFailure) Console.WriteLine($"[Chaos] rift_troopers: death effect failed: {ex.Message}");
				_loggedDeathFailure = true;
			}
			trooper.Remove();
		}
		_doomed.Clear();
	}

	private void PlayDeath(CNPC_Trooper trooper) {
		// Keep the particle independent of the disappearing trooper. The native
		// effect uses CP0 at the feet, CP1 at chest height and CP3.x for intensity.
		var pos = trooper.Position;
		var fx = CParticleSystem.Create(DeathParticle).AtPosition(pos).StartActive(true).Spawn();
		if (fx == null) return;
		_timer().Once(2.Seconds(), () => { if (fx.IsValid) fx.Destroy(); });
		var particle = SchemaObject.At<Schema.CParticleSystem>(fx.Handle);
		var points = particle.m_vServerControlPoints;
		var slots = particle.m_iServerControlPointAssignments;
		points[0] = pos + Vector3.UnitZ * 60f;
		slots[0] = 1;
		points[1] = Vector3.UnitX;
		slots[1] = 3;
		fx.EmitSound("Damage.Receive.Lethal.NPC");
	}

	private void Unbuff(Buffed entry) {
		var t = entry.Trooper;
		if (!t.IsValid || !t.IsAlive) return;
		if (entry.Modifier is { } mod) {
			if (t.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle) is { } live) t.RemoveModifier(live);
			return;
		}
		SetMaxHealth(t, entry.MaxHealth);
		t.Health = Math.Clamp((int)(t.Health / Config.RiftHealthMult), 1, entry.MaxHealth);
		t.SetScale(1f);
	}

	public override void End() {
		FrameTick([]); // finish off anyone already doomed
		foreach (var entry in _buffed.Values) Unbuff(entry);
		_buffed.Clear();
		_landing.Clear();
		_watch.Clear();
		_spawned.Clear();
		_known.Clear();
	}

	private static void SetMaxHealth(CBaseEntity e, int value) => e.SetField("CBaseEntity"u8, "m_iMaxHealth"u8, value);
}
