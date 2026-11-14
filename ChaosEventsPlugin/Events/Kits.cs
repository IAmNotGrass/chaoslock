using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>Reading and replacing a hero's four ability slots, keeping the points spent in each slot.</summary>
static class Kits {
	/// <summary>Upgrade bits of a hero ability with all three upgrades bought (bit 0 = unlocked, bits 1-3 = tiers).</summary>
	public const int FullyUpgraded = 0b1111;

	public static readonly EAbilitySlot[] Slots = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];
	public const int UltSlot = 3;

	/// <summary>Ability names, upgrade bits and stacks in slots 1-4 (null where a slot is empty).</summary>
	public static (string?[] Names, int[] Bits, Stacks.Snapshot?[] Stacks) Snapshot(CCitadelPlayerPawn pawn) {
		var names = new string?[4];
		var bits = new int[4];
		var stacks = new Stacks.Snapshot?[4];
		for (int i = 0; i < 4; i++) {
			var a = pawn.AbilityComponent.GetAbilityBySlot(Slots[i]);
			if (a == null || !a.IsValid) continue;
			names[i] = a.AbilityName;
			bits[i] = a.UpgradeBits;
			stacks[i] = Events.Stacks.Capture(pawn, a);
		}
		return (names, bits, stacks);
	}

	/// <summary>
	/// The kit can't be swapped right now: an ability is channeling, or one is in a passing form
	/// (Solomon's Setup Bishop turns into <c>…_trigger</c> while a piece is out). Removing such an
	/// ability leaves what it created behind without an owner; try again later. Solomon's pieces
	/// are taken off the board here (see <see cref="ClearChessPieces"/>), so he's free next time.
	/// </summary>
	public static bool Busy(CCitadelPlayerPawn pawn) {
		bool chess = Slots.Any(s => pawn.AbilityComponent.GetAbilityBySlot(s)?.AbilityName.StartsWith(ChessPrefix, StringComparison.Ordinal) == true);
		if (chess && ClearChessPieces(pawn) > 0) return true;
		return Slots.Any(s => pawn.AbilityComponent.GetAbilityBySlot(s) is { IsValid: true } a && (a.IsChanneling || a.AbilityName.EndsWith("_trigger")));
	}

	private const string ChessPrefix = "ability_chessmaster_";

	/// <summary>
	/// Solomon's pieces on the map. They're subclasses of citadel_chesspiece_entity, and an
	/// entity's designer name is its subclass name: searching for the base name found nothing.
	/// </summary>
	public static IEnumerable<CBaseEntity> ChessPieces() {
		_pieces.RemoveWhere(h => CBaseEntity.FromHandle(h) is not { IsValid: true });
		var byName = new[] { "citadel_chesspiece_bishop", "citadel_chesspiece_queen", "citadel_chesspiece_entity" }.SelectMany(Entities.ByDesignerName);
		var tracked = _pieces.Select(CBaseEntity.FromHandle).OfType<CBaseEntity>();
		return byName.Concat(tracked).DistinctBy(e => e.EntityHandle).ToList();
	}

	// Pieces seen spawning (whatever their designer name turns out to be).
	private static readonly HashSet<uint> _pieces = new();

	/// <summary>Called for every spawn: remembers Solomon's pieces.</summary>
	public static void TrackSpawn(CBaseEntity e) {
		if ((e.SubclassVData?.Name?.StartsWith("citadel_chesspiece", StringComparison.Ordinal) ?? false)
			|| e.Classname.StartsWith("citadel_chesspiece", StringComparison.Ordinal))
			_pieces.Add(e.EntityHandle);
	}
	private static readonly SchemaAccessor<uint> _pieceAbility = new("CNPC_ChessPiece"u8, "m_hAbility"u8);

	/// <summary>
	/// Removes every chess piece this player's abilities have on the board. A piece whose ability
	/// was swapped away was left without an owner (pieces vanished, and the server crashed once),
	/// so they go before Solomon's kit is swapped, and before borrowed chess abilities are taken back.
	/// </summary>
	public static int ClearChessPieces(CCitadelPlayerPawn pawn) {
		var mine = pawn.AbilityComponent.Abilities.Where(a => a.IsValid).Select(a => a.EntityHandle).ToHashSet();
		int removed = 0;
		foreach (var piece in ChessPieces().ToList()) {
			if (!piece.IsValid || !mine.Contains(_pieceAbility.Get(piece.Handle))) continue;
			piece.Remove();
			removed++;
		}
		return removed;
	}

	/// <summary>Whether this player's own abilities must be left alone (<see cref="ChaosConfig.KitSwapExcludedHeroes"/>).</summary>
	public static bool Excluded(CCitadelPlayerPawn pawn, ChaosConfig config) {
		try {
			return config.KitSwapExcludedHeroes.Contains(pawn.HeroID.ToHeroName());
		} catch (KeyNotFoundException) {
			return false;
		}
	}

	/// <summary>Whether an ability belongs to an excluded hero, and so must not be handed out.</summary>
	public static bool ExcludedAbility(string ability, ChaosConfig config) =>
		config.KitSwapExcludedHeroes.Any(h => HeroKits.All.TryGetValue(h, out var kit) && kit.Abilities.Contains(ability));

	/// <summary>Current upgrade bits per slot, falling back to <paramref name="fallback"/> for empty slots.</summary>
	public static int[] CurrentBits(CCitadelPlayerPawn pawn, int[] fallback) {
		var bits = new int[4];
		for (int i = 0; i < 4; i++)
			bits[i] = pawn.AbilityComponent.GetAbilityBySlot(Slots[i])?.UpgradeBits ?? fallback[i];
		return bits;
	}

	public static bool IsChanneling(CCitadelPlayerPawn pawn) =>
		Slots.Any(s => pawn.AbilityComponent.GetAbilityBySlot(s) is { IsValid: true, IsChanneling: true });

	/// <summary>
	/// Puts <paramref name="names"/> into slots 1-4 (null leaves a slot alone) with the given upgrade
	/// bits, and stacks where a snapshot of that same ability is given.
	/// </summary>
	public static void Replace(CCitadelPlayerPawn pawn, string?[] names, int[] bits, string who, Stacks.Snapshot?[]? stacks = null) {
		// Chess abilities about to be taken away: their pieces go first.
		if (Enumerable.Range(0, 4).Any(i => names[i] != null && pawn.AbilityComponent.GetAbilityBySlot(Slots[i])?.AbilityName.StartsWith(ChessPrefix, StringComparison.Ordinal) == true))
			ClearChessPieces(pawn);
		for (int i = 0; i < 4; i++) {
			var name = names[i];
			if (name == null) continue;

			var current = pawn.AbilityComponent.GetAbilityBySlot(Slots[i]);
			if (current != null && current.IsValid) {
				if (current.AbilityName == name) {
					SetBits(pawn, current, bits[i]);
					continue;
				}
				pawn.RemoveAbility(current);
			}

			if (pawn.AddAbility(name, (ushort)Slots[i]) == null) {
				Console.WriteLine($"[Chaos] {who}: AddAbility(\"{name}\", {Slots[i]}) failed on {pawn.Controller?.PlayerName}");
				continue;
			}
			if (pawn.AbilityComponent.GetAbilityBySlot(Slots[i]) is { IsValid: true } added) {
				SetBits(pawn, added, bits[i]);
				if (stacks?[i] is { } snap) Events.Stacks.Restore(pawn, added, snap);
			}
			GrantDependents(pawn, name, who);
		}
		DropUnneededDependents(pawn);
		if (_loggedLists++ < 6) {
			var infos = Slots.Select(sl => pawn.AbilityComponent.GetAbilityBySlot(sl) is { IsValid: true } a ? $"{a.AbilityName}=0x{UpgradeState.InfoOf(a):x8}" : "-");
			Console.WriteLine($"[Chaos] {who}: {pawn.Controller?.PlayerName} slots {string.Join(", ", infos)}; upgrade list {UpgradeState.Describe(pawn)}");
		}
	}
	private static int _loggedLists;

	/// <summary>
	/// Sets an ability's upgrade bits and shows them on the HUD's upgrade pips. The bits and the
	/// player's upgrade list were right on the server (logged) and the pips stayed empty: the
	/// "upgraded" message goes out at once, ahead of the new values, so the HUD redrew with the
	/// old ones. It's sent again a little later, once they've arrived.
	/// </summary>
	public static void SetBits(CCitadelPlayerPawn pawn, CCitadelBaseAbility ability, int bits) {
		ability.UpgradeBits = bits;
		UpgradeState.Sync(pawn, ability);
		ShowUpgrades(pawn, ability.AbilityName);
		if (pawn.Controller?.Slot is { } slot and >= 0) {
			float now = GlobalVars.CurTime;
			_due.Add((now + 0.25f, slot, ability.AbilityName));
			_due.Add((now + 1f, slot, ability.AbilityName));
		}
	}

	private static readonly List<(float At, int Slot, string Ability)> _due = new();

	/// <summary>Sends the delayed "upgraded" messages that are due; called every tick.</summary>
	public static void SendDueNotices() {
		if (_due.Count == 0) return;
		float now = GlobalVars.CurTime;
		for (int i = _due.Count - 1; i >= 0; i--) {
			var (at, slot, ability) = _due[i];
			if (at > now && at - now < 5f) continue; // (a clock jump back, e.g. a restart: send now)
			_due.RemoveAt(i);
			Send(slot, ability, CCitadelUserMsg_AbilitiesChanged.Types.Change.Eupgraded);
		}
	}

	/// <summary>Tells the player's HUD they bought an item, as the game's own purchase does.</summary>
	public static void ShowPurchase(CCitadelPlayerPawn pawn, string item) =>
		NotifyAbility(pawn, item, CCitadelUserMsg_AbilitiesChanged.Types.Change.Epurchased);

	/// <summary>
	/// Tells the player's HUD an ability was upgraded, as spending a point does. The ability id is
	/// the MurmurHash2 of the lower-case name with seed 0x31415926 (checked against a purchase log).
	/// </summary>
	public static void ShowUpgrades(CCitadelPlayerPawn pawn, string ability) =>
		NotifyAbility(pawn, ability, CCitadelUserMsg_AbilitiesChanged.Types.Change.Eupgraded);

	private static void NotifyAbility(CCitadelPlayerPawn pawn, string ability, CCitadelUserMsg_AbilitiesChanged.Types.Change change) {
		if (pawn.Controller?.Slot is { } slot && slot >= 0) Send(slot, ability, change);
	}

	private static void Send(int slot, string ability, CCitadelUserMsg_AbilitiesChanged.Types.Change change) =>
		NetMessages.Send(new CCitadelUserMsg_AbilitiesChanged {
			PurchaserPlayerSlot = slot,
			AbilityId = MurmurHash2.HashLowerCase(ability, 0x31415926),
			Change = change,
		}, RecipientFilter.Single(slot));

	// pawn entity handle -> helper abilities this plugin added (see GrantDependents)
	private static readonly Dictionary<uint, HashSet<string>> _granted = new();

	/// <summary>
	/// Gives the helper abilities <paramref name="ability"/> needs (<see cref="DependentAbilities"/>,
	/// e.g. Flying Cloak's teleport, Solomon's rook redirect), outside the ability bar. One the
	/// player already has is replaced by a fresh one: a helper left over from an earlier instance
	/// of the ability wasn't tied to the new one (Solomon's rook stopped turning after his kit came
	/// back). Weapons are left out: adding a second weapon isn't safe.
	/// </summary>
	public static void GrantDependents(CCitadelPlayerPawn pawn, string ability, string who) {
		if (!DependentAbilities.All.TryGetValue(ability, out var deps)) return;
		foreach (var dep in deps) {
			if (dep.StartsWith("citadel_weapon_", StringComparison.Ordinal)) continue;
			if (pawn.AbilityComponent.FindAbilityByName(dep) is { IsValid: true } stale) pawn.RemoveAbility(stale);
			if (pawn.AddAbility(dep, (ushort)EAbilitySlot.None) == null) {
				Console.WriteLine($"[Chaos] {who}: could not add {dep} (needed by {ability}) on {pawn.Controller?.PlayerName}");
				continue;
			}
			if (!_granted.TryGetValue(pawn.EntityHandle, out var set)) _granted[pawn.EntityHandle] = set = new();
			set.Add(dep);
		}
	}

	/// <summary>Removes helpers this plugin added once no ability in slots 1-4 needs them any more.</summary>
	public static void DropUnneededDependents(CCitadelPlayerPawn pawn) {
		if (!_granted.TryGetValue(pawn.EntityHandle, out var set) || set.Count == 0) return;
		var needed = Slots
			.Select(s => pawn.AbilityComponent.GetAbilityBySlot(s)?.AbilityName)
			.Where(n => n != null && DependentAbilities.All.ContainsKey(n))
			.SelectMany(n => DependentAbilities.All[n!])
			.ToHashSet();
		foreach (var dep in set.Where(d => !needed.Contains(d)).ToList()) {
			if (pawn.AbilityComponent.FindAbilityByName(dep) is { IsValid: true } a) pawn.RemoveAbility(a);
			set.Remove(dep);
		}
	}
}
