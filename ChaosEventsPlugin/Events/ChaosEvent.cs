using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// One random event. Lives from <see cref="Start"/> until the next event replaces it (<see cref="End"/>).
/// <see cref="Tick"/> runs once a second in between, so events can catch late joiners and respawns.
/// </summary>
public abstract class ChaosEvent {
	protected ChaosEvent(ChaosConfig config) => Config = config;

	protected ChaosConfig Config { get; }

	/// <summary>Stable id, used as the key in the config's Events map and by chaos_next.</summary>
	public abstract string Id { get; }

	/// <summary>Built-in settings used when the config has no entry for this event.</summary>
	public EventSettings Settings => Config.GetEvent(Id, ChaosConfig.DefaultEvents().GetValueOrDefault(Id) ?? new() { Title = Id });

	/// <summary>Replaces {hero} in the announcement's description, once the event has started.</summary>
	public virtual string? AnnounceDetail => null;

	/// <summary>False when the event can't run right now (e.g. nothing valid to hand out).</summary>
	public virtual bool CanStart() => true;

	public abstract void Start(IReadOnlyList<CCitadelPlayerPawn> pawns);
	public virtual void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) { }
	public abstract void End();

	/// <summary>True to also get <see cref="FrameTick"/> every server tick while active. Keep that work cheap.</summary>
	public virtual bool WantsFrameTick => false;
	public virtual void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) { }

	/// <summary>Damage hook while the event is active. Return Stop to cancel the damage.</summary>
	public virtual HookResult OnTakeDamage(TakeDamageEvent args) => HookResult.Continue;

	/// <summary>Currency changes while the event is active. Return Stop to cancel one.</summary>
	public virtual HookResult OnModifyCurrency(ModifyCurrencyEvent args) => HookResult.Continue;

	/// <summary>Any entity spawning while the event is active.</summary>
	public virtual void OnEntitySpawned(EntitySpawnedEvent args) { }

	/// <summary>Every think tick with each player's held buttons, while the event is active.</summary>
	public virtual void OnAbilityAttempt(AbilityAttemptEvent args) { }

	/// <summary>The match ended or the cycle was stopped: drop anything kept across events.</summary>
	public virtual void Shutdown() { }

	/// <summary>Forget a slot whose player disconnected, so a new player in that slot isn't touched.</summary>
	public virtual void OnPlayerLeft(int slot) { }

	protected static int SlotOf(CCitadelPlayerPawn pawn) => pawn.Controller?.Slot ?? -1;

	protected static CCitadelPlayerPawn? PawnOf(int slot) => Players.FromSlot(slot)?.GetHeroPawn();
}

/// <summary>
/// An effect applied to every living hero and re-applied after they respawn or join late.
/// </summary>
public abstract class PerPawnEffectEvent : ChaosEvent {
	protected PerPawnEffectEvent(ChaosConfig config) : base(config) { }

	// Slots that currently have the effect while alive. Death clears the entry so the
	// effect is applied again on respawn.
	private readonly HashSet<int> _applied = new();

	protected abstract void Apply(CCitadelPlayerPawn pawn);
	protected abstract void Remove(CCitadelPlayerPawn pawn);

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_applied.Clear();
		Tick(pawns);
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0) continue;
			if (!pawn.IsAlive) {
				_applied.Remove(slot);
				continue;
			}
			if (_applied.Add(slot))
				Apply(pawn);
		}
	}

	public override void OnPlayerLeft(int slot) => _applied.Remove(slot);

	public override void End() {
		foreach (var slot in _applied) {
			var pawn = PawnOf(slot);
			if (pawn != null && pawn.IsValid)
				Remove(pawn);
		}
		_applied.Clear();
	}
}
