using DeadworksManaged.Api;

namespace Chaoslock.Events;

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
	public static CBaseEntity[] ChessPieces() {
		_pieces.RemoveWhere(e => !e.IsValid);
		return _pieces.ToArray();
	}

	// Deadworks wrappers use the serialised handle for equality and validity.
	private static readonly HashSet<CBaseEntity> _pieces = new();

	public static void ResetMap() {
		_pieces.Clear();
		_granted.Clear();
	}

	private static bool IsPiece(string name) =>
		name is "citadel_chesspiece_bishop" or "citadel_chesspiece_queen" or "citadel_chesspiece_entity";

	// Catch pieces already on the board after a hot reload or before a kit swap.
	// Each ByDesignerName call would otherwise walk all 32,768 entity slots.
	public static void FindExistingPieces() {
		foreach (var e in Entities.All)
			if (e.IsValid && (IsPiece(e.DesignerName) || e.Classname.StartsWith("citadel_chesspiece", StringComparison.Ordinal))) _pieces.Add(e);
	}

	public static void TrackSpawn(CBaseEntity e, string designerName) {
		if (IsPiece(designerName) || (e.SubclassVData?.Name?.StartsWith("citadel_chesspiece", StringComparison.Ordinal) ?? false)
			|| e.Classname.StartsWith("citadel_chesspiece", StringComparison.Ordinal))
			_pieces.Add(e);
	}
	private static readonly SchemaAccessor<uint> _pieceAbility = new("CNPC_ChessPiece"u8, "m_hAbility"u8);

	/// <summary>
	/// Removes every chess piece this player's abilities have on the board. A piece whose ability
	/// was swapped away was left without an owner (pieces vanished, and the server crashed once),
	/// so they go before Solomon's kit is swapped, and before borrowed chess abilities are taken back.
	/// </summary>
	public static int ClearChessPieces(CCitadelPlayerPawn pawn) {
		FindExistingPieces();
		var mine = pawn.AbilityComponent.Abilities.Where(a => a.IsValid).Select(a => a.EntityHandle).ToHashSet();
		int removed = 0;
		foreach (var piece in ChessPieces()) {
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
					current.UpgradeBits = bits[i];
					continue;
				}
				pawn.RemoveAbility(current);
			}

			if (pawn.AddAbility(name, (ushort)Slots[i]) == null) {
				Console.WriteLine($"[Chaos] {who}: AddAbility(\"{name}\", {Slots[i]}) failed on {pawn.Controller?.PlayerName}");
				continue;
			}
			if (pawn.AbilityComponent.GetAbilityBySlot(Slots[i]) is { IsValid: true } added) {
				added.UpgradeBits = bits[i];
				if (stacks?[i] is { } snap) Events.Stacks.Restore(pawn, added, snap);
			}
			GrantDependents(pawn, name, who);
		}
		DropUnneededDependents(pawn);
	}

	/// <summary>Tells the player's HUD they bought an item, as the game's own purchase does.</summary>
	public static void ShowPurchase(CCitadelPlayerPawn pawn, string item) {
		if (pawn.Controller?.Slot is not { } slot || slot < 0) return;
		NetMessages.Send(new CCitadelUserMsg_AbilitiesChanged {
			PurchaserPlayerSlot = slot,
			AbilityId = MurmurHash2.HashLowerCase(item, 0x31415926),
			Change = CCitadelUserMsg_AbilitiesChanged.Types.Change.Epurchased,
		}, RecipientFilter.Single(slot));
	}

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
			if (pawn.AddAbility(dep, ItemSlots.Unassigned) == null) {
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
		if (set.Count == 0) _granted.Remove(pawn.EntityHandle);
	}
}
