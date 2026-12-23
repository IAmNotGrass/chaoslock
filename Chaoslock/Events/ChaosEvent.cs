using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// One random event. Lives from <see cref="Start"/> until the next event replaces it (<see cref="End"/>).
/// <see cref="Tick"/> runs once a second in between, so events can catch late joiners and respawns.
/// </summary>
public abstract class ChaosEvent {
	protected ChaosEvent(ChaosConfig config) => Config = config;

	protected ChaosConfig Config { get; }

	/// <summary>Stable id, used as the key in the config's Events map and by chaos_next.</summary>
	public abstract string Id { get; }

	/// <summary>
	/// Running as a whole-match rule (<see cref="ChaosConfig.Rules"/>) rather than a timed or bonus
	/// event; set before <see cref="Start"/>.
	/// </summary>
	public bool WholeMatch { get; set; }

	// Player HUD timers and the scheduler share a match-clock deadline. A late
	// join, reapplication or respawn gets only the remaining part of the event.
	internal float? Deadline { get; set; }
	protected internal float EffectSeconds => Deadline is float end
		? EventClock.Remaining(end, GameRules.GameClock) : 6 * 3600f;

	/// <summary>Built-in settings used when the config has no entry for this event.</summary>
	public EventSettings Settings => Config.SettingsFor(Id);

	/// <summary>Replaces {hero} in the announcement's description, once the event has started.</summary>
	public virtual string? AnnounceDetail => null;

	/// <summary>False when the event can't run right now (e.g. nothing valid to hand out).</summary>
	public virtual bool CanStart() => true;

	public abstract void Start(IReadOnlyList<CCitadelPlayerPawn> pawns);
	public virtual void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) { }
	public abstract void End();

	/// <summary>True to also get <see cref="FrameTick"/> every server tick while active. Keep that work cheap.</summary>
	public virtual bool WantsFrameTick => false;
	// Check cadence before paying for a native player enumeration.
	internal virtual bool FrameDue() => WantsFrameTick;
	internal virtual bool NeedsFramePawns => true;
	public virtual void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) { }

	/// <summary>Damage hook while the event is active. Return Stop to cancel the damage.</summary>
	public virtual HookResult OnTakeDamage(TakeDamageEvent args) => HookResult.Continue;

	/// <summary>Currency changes while the event is active. Return Stop to cancel one.</summary>
	public virtual HookResult OnModifyCurrency(ModifyCurrencyEvent args) => HookResult.Continue;

	/// <summary>Two entities started touching (one is often a trigger) while the event is active.</summary>
	public virtual void OnStartTouch(EntityTouchEvent args) { }

	/// <summary>Any entity spawning while the event is active.</summary>
	public virtual void OnEntitySpawned(EntitySpawnedEvent args) { }

	/// <summary>A console command a player's client sent (buyitem, sellitem, ...). Return Stop to refuse it.</summary>
	/// <remarks><paramref name="args"/> starts with the command itself: "buyitem upgrade_clip_size" is ["buyitem", "upgrade_clip_size"].</remarks>
	public virtual HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) => HookResult.Continue;

	/// <summary>Every think tick with each player's held buttons, while the event is active.</summary>
	public virtual void OnAbilityAttempt(AbilityAttemptEvent args) { }

	/// <summary>The match ended or the cycle was stopped: drop anything kept across events.</summary>
	public virtual void Shutdown() { }

	/// <summary>Forget a slot whose player disconnected, so a new player in that slot isn't touched.</summary>
	public virtual void OnPlayerLeft(int slot) { }

	protected static int SlotOf(CCitadelPlayerPawn pawn) => pawn.Controller?.Slot ?? -1;

	/// <summary>The ability (or item) a modifier came from, as an entity handle.</summary>
	protected static readonly SchemaAccessor<uint> ModifierAbility = new("CBaseModifier"u8, "m_hAbility"u8);

	/// <summary>
	/// Takes an item back together with every effect it put on the player. Removing the item
	/// alone left some behind (Seraphim's wing particles stayed after legendary_item ended).
	/// </summary>
	protected static void RemoveItemAndEffects(CCitadelPlayerPawn pawn, string item) {
		if (pawn.AbilityComponent.FindAbilityByName(item) is { IsValid: true } ability && pawn.ModifierProp is { } mp) {
			uint handle = ability.EntityHandle;
			foreach (var mod in mp.Modifiers.Where(m => ModifierAbility.Get(m.Handle) == handle).ToList())
				pawn.RemoveModifier(mod);
		}
		pawn.RemoveItem(item);
	}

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
