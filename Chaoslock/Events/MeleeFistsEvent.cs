using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Fists only: everyone's items are put away for the event and replaced by every melee item,
/// enhanced (<see cref="ChaosConfig.MeleeItems"/>), and everyone is silenced and disarmed, so
/// melee is all that's left. The original items come back when it ends.
/// </summary>
/// <remarks>
/// Each stashed item keeps whether it was enhanced or corrupted, which ability it was imbued
/// into, and the stacks its modifiers had. Shops are closed for the event: the buy and sell
/// commands a client sends are refused (base shop included). Removing items never refunds
/// souls, and nothing is charged for giving them back.
/// </remarks>
public sealed class MeleeFistsEvent : PerPawnEffectEvent {
	public MeleeFistsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "melee_fists";

	private const string Disarm = "modifier_citadel_disarmed";
	// Client commands that buy or sell (the shop UI sends these to the server).
	private static readonly HashSet<string> ShopCommands =
		["buyitem", "buyactiveitem", "buydependentitem", "quickbuy", "sellitem", "enhanceitem", "corruptitem"];
	private bool _loggedRefusal, _loggedModifiers;

	private sealed record StashedItem(string Name, bool Enhanced, bool Corrupted, EAbilitySlot ImbuedInto, Stacks.Snapshot Stacks);

	// slot -> the items put away, and the melee items handed out
	private readonly Dictionary<int, (List<StashedItem> Stash, List<string> Given)> _inventories = new();
	// slot -> the silence and disarm we applied
	private static readonly SchemaAccessor<int> Serial = new("CBaseModifier"u8, "m_nSerialNumber"u8);
	private readonly Dictionary<int, List<(nint Handle, int Serial)>> _applied = new();
	private string? _silence; // first configured silence modifier the game accepts
	private bool _silenceWarned;
	private readonly Dictionary<string, (string Original, string Applied)> _botOverrides = new();
	private bool _checkedBots;

	// Guns are disabled. Let the native brain move closer to the wave and check
	// for punches more often. Don't force inputs or change damage or vision.
	private void TuneBots() {
		_checkedBots = true;
		void Adjust(string name, int standard, int melee) {
			if (ConVar.Find(name) is not { } cv) return;
			string before = cv.GetString();
			if (!double.TryParse(before, System.Globalization.CultureInfo.InvariantCulture, out var value)
				|| value != standard || !cv.SetString(melee.ToString(System.Globalization.CultureInfo.InvariantCulture))) return;
			_botOverrides[name] = (before, cv.GetString());
		}
		Adjust("citadel_bot_safety_distance_behind_ally_creeps", 5, 1);
		Adjust("citadel_bot_safety_distance_behind_enemy_creeps", 10, 2);
		Adjust("citadel_bot_brain_melee_tick_frequency", 30, 10);
	}

	public override bool CanStart() => Config.MeleeItems.Count > 0;

	/// <summary>No shopping anywhere: refuse the purchase and sale itself and close the shop on their screen.</summary>
	public override HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) {
		if (!ShopCommands.Contains(command)) return HookResult.Continue;
		NetMessages.Send(new CCitadelUserMsg_ForceShopClosed(), RecipientFilter.Single(player.Slot));
		if (!_loggedRefusal) {
			_loggedRefusal = true;
			Console.WriteLine($"[Chaos] melee_fists: refused {command} from {player.PlayerName}");
		}
		return HookResult.Stop;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_loggedRefusal = false;
		_inventories.Clear();
		_applied.Clear();
		base.Start(pawns); // calls Tick
	}

	// Inventories are swapped once per player (late joiners included); silence and disarm are
	// re-applied after each respawn by the base class.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			if (!_checkedBots && pawn.Controller is { IsBot: true }) TuneBots();
			int slot = SlotOf(pawn);
			if (slot < 0 || _inventories.ContainsKey(slot)) continue;
			_inventories[slot] = (Stash(pawn), Equip(pawn));
		}
		base.Tick(pawns);
	}

	private static List<StashedItem> Stash(CCitadelPlayerPawn pawn) {
		var stash = new List<StashedItem>();
		foreach (var item in pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).ToList()) {
			int bits = item.UpgradeBits;
			var imbued = item.ImbuedAbilities.FirstOrDefault() is { } target
				? Kits.Slots.FirstOrDefault(s => pawn.AbilityComponent.GetAbilityBySlot(s)?.AbilityName == target, EAbilitySlot.Invalid)
				: EAbilitySlot.Invalid;
			stash.Add(new StashedItem(item.AbilityName,
				(bits & (int)UpgradeFlags.Enhanced) != 0,
				(bits & (int)UpgradeFlags.Corrupted) != 0,
				imbued, Stacks.Capture(pawn, item)));
			RemoveItemAndEffects(pawn, item.AbilityName);
		}
		return stash;
	}

	private List<string> Equip(CCitadelPlayerPawn pawn) {
		var given = new List<string>();
		foreach (var item in Config.MeleeItems.Distinct()) {
			if (pawn.AbilityComponent.FindAbilityByName(item) != null) continue;
			if (pawn.AddItem(item, Config.MeleeItemsEnhanced) != null) given.Add(item);
			else Console.WriteLine($"[Chaos] melee_fists: could not give {item} to {pawn.Controller?.PlayerName}");
		}
		return given;
	}

	private static void Unstash(CCitadelPlayerPawn pawn, List<StashedItem> stash) {
		foreach (var s in stash) {
			if (pawn.AbilityComponent.FindAbilityByName(s.Name) != null) continue; // bought again meanwhile
			var item = s.ImbuedInto != EAbilitySlot.Invalid
				? pawn.AddItem(s.Name, s.ImbuedInto, s.Enhanced, s.Corrupted) ?? pawn.AddItem(s.Name, s.Enhanced, s.Corrupted)
				: pawn.AddItem(s.Name, s.Enhanced, s.Corrupted);
			if (item == null) {
				Console.WriteLine($"[Chaos] melee_fists: could not give {pawn.Controller?.PlayerName} back {s.Name}");
				continue;
			}
			Stacks.Restore(pawn, item, s.Stacks);
		}
	}

	protected override void Apply(CCitadelPlayerPawn pawn) {
		float duration = EffectSeconds;
		var mods = new List<(nint Handle, int Serial)>();
		if (Config.MeleeDisarm && Add(pawn, Disarm, duration) is { } disarm) mods.Add((disarm.Handle, Serial.Get(disarm.Handle)));
		if (Config.MeleeSilence && AddSilence(pawn, duration) is { } silence) mods.Add((silence.Handle, Serial.Get(silence.Handle)));
		// Added to, not replaced: a respawn applies again, and the earlier ones must still go at the end.
		if (_applied.TryGetValue(SlotOf(pawn), out var earlier)) mods.AddRange(earlier);
		_applied[SlotOf(pawn)] = mods;
		if (!_loggedModifiers) {
			// Everything on the first player afterwards, to spot effects that came along.
			_loggedModifiers = true;
			Console.WriteLine($"[Chaos] melee_fists: {pawn.Controller?.PlayerName} now has " +
				string.Join(", ", pawn.ModifierProp?.Modifiers.Select(m => m.SubclassVData?.Name ?? "?") ?? []));
		}
	}

	/// <summary>The game has no stand-alone silence modifier; try the configured ones in order.</summary>
	private CBaseModifier? AddSilence(CCitadelPlayerPawn pawn, float duration) {
		if (_silence != null) return Add(pawn, _silence, duration);
		foreach (var name in Config.SilenceModifiers) {
			if (Add(pawn, name, duration) is not { } mod) continue;
			_silence = name;
			Console.WriteLine($"[Chaos] melee_fists: silencing with {name}");
			return mod;
		}
		if (!_silenceWarned) {
			_silenceWarned = true;
			Console.WriteLine("[Chaos] melee_fists: none of SilenceModifiers worked; players keep their abilities");
		}
		return null;
	}

	private static CBaseModifier? Add(CCitadelPlayerPawn pawn, string name, float duration) {
		using var kv = new KeyValues3();
		kv.SetFloat("duration", duration);
		return pawn.AddModifier(name, kv, caster: pawn);
	}

	private static readonly SchemaAccessor<float> _duration = new("CBaseModifier"u8, "m_flDuration"u8);
	private static readonly SchemaAccessor<float> _created = new("CBaseModifier"u8, "m_flCreationTime"u8);

	/// <summary>
	/// Lets the silence and disarm run out a moment from now instead of removing them: removed
	/// outright, the disarm's status icon stayed on the player's screen after the event.
	/// </summary>
	protected override void Remove(CCitadelPlayerPawn pawn) {
		if (!_applied.Remove(SlotOf(pawn), out var mods)) return;
		var live = pawn.ModifierProp?.Modifiers.Select(m => m.Handle).ToHashSet() ?? [];
		float now = GlobalVars.CurTime;
		foreach (var mod in mods)
			if (live.Contains(mod.Handle) && Serial.Get(mod.Handle) == mod.Serial)
				_duration.Set(mod.Handle, Math.Max(0.05f, now - _created.Get(mod.Handle) + 0.05f));
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_inventories.Remove(slot);
		_applied.Remove(slot);
	}

	public override void End() {
		foreach (var (name, values) in _botOverrides) {
			// A host override made during the event wins.
			if (ConVar.Find(name) is { } cv && cv.GetString() == values.Applied) cv.SetString(values.Original);
		}
		_botOverrides.Clear();
		_checkedBots = false;
		base.End();
		foreach (var (slot, (stash, given)) in _inventories) {
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			foreach (var item in given) RemoveItemAndEffects(pawn, item);
			Unstash(pawn, stash);
		}
		_inventories.Clear();
		_applied.Clear();
	}
}
