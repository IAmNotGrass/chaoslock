using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock.Events;

internal static class DuplicateItemPassives {
	private const Schema.ModifierAttribute_t Multiple = Schema.ModifierAttribute_t.MODIFIER_ATTRIBUTE_MULTIPLE;
	private static readonly SchemaAccessor<uint> Source = new("CBaseModifier"u8, "m_hAbility"u8);
	private readonly record struct Effect(uint Source, string Name);
	private static readonly Dictionary<uint, Dictionary<nint, Effect>> Repairs = new();
	private static readonly Dictionary<uint, HashSet<Effect>> Previous = new();
	private const string TrophyCounter = "upgrade_trophy_collector/modifier_trophy_collector_passive_stacking_bonuses";
	private const string MysticShot = "upgrade_crackshot/modifier_mystic_shot";
	// Mystic Shot shares its pre-rolled bullet flag across copies. During staggered
	// cooldowns, register only the listeners whose own ability is eligible to proc.
	private static readonly Dictionary<uint, HashSet<uint>> StaggeredShots = new();

	public static void UpdateShots() {
		if (StaggeredShots.Count == 0) return;
		foreach (var holder in StaggeredShots.Keys.ToArray()) {
			var pawn = CBaseEntity.FromHandle<CCitadelPlayerPawn>(holder);
			if (pawn == null) { StaggeredShots.Remove(holder); continue; }
			UpdateShots(pawn, StaggeredShots[holder]);
		}
	}

	private static void UpdateShots(CCitadelPlayerPawn pawn, HashSet<uint> suspended, bool unloading = false) {
		var copies = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.AbilityName == "upgrade_crackshot").ToArray();
		bool staggered = !unloading && copies.Length > 1 && copies.Any(a => a.IsOnCooldown)
			&& copies.Any(a => a.CooldownEnd != copies[0].CooldownEnd);
		bool anyReady = copies.Any(a => !a.IsOnCooldown);
		foreach (var item in copies) {
			uint source = item.EntityHandle;
			// Keep the listener for a shot in flight until another copy can fire.
			bool block = staggered && item.IsOnCooldown && (suspended.Contains(source) || anyReady);
			if (!block && !suspended.Contains(source)) continue;
			var mod = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => Source.Get(m.Handle) == source && m.SubclassVData?.Name == MysticShot);
			if (block) {
				if (mod != null) pawn.RemoveModifier(mod);
				suspended.Add(source);
			} else {
				if (mod == null && pawn.IsAlive && Intrinsics(item).FirstOrDefault(d => d.EntryName == MysticShot) is { } data)
					WithCopies([data], () => pawn.AddModifier(MysticShot, caster: pawn, ability: item));
				suspended.Remove(source);
			}
		}
		if (!staggered) StaggeredShots.Remove(pawn.EntityHandle);
	}

	internal static IEnumerable<Schema.CModifierVData> Intrinsics(CCitadelBaseAbility item) {
		if (item.SubclassVData is not { } data) yield break;
		foreach (var effect in SchemaObject.At<Schema.CitadelItemVData>(data.Handle).m_AutoIntrinsicModifiers)
			if (effect != null) yield return effect;
		// Trophy Collector also installs its stack counter from its own VData field.
		if (item.AbilityName == "upgrade_trophy_collector" &&
			SchemaObject.At<Schema.CCitadel_Item_TrophyCollectorVData>(data.Handle).m_TrophyStacksModifier is { } counter)
			yield return counter;
	}

	// Let the engine instantiate each item's own passives (including the native imbue path).
	// Only the synchronous grant sees the shared definitions changed.
	internal static T WithCopies<T>(IEnumerable<Schema.CModifierVData> definitions, Func<T> grant) {
		var changed = new List<(Schema.CModifierVData Data, Schema.ModifierAttribute_t Original)>();
		try {
			foreach (var data in definitions) {
				var original = data.m_nAttributes;
				if ((original & Multiple) != 0) continue;
				changed.Add((data, original));
				data.m_nAttributes = original | Multiple;
			}
			return grant();
		} finally {
			foreach (var (data, original) in changed) data.m_nAttributes = original;
		}
	}

	public static CCitadelBaseAbility? Buy(CCitadelPlayerPawn pawn, CCitadelBaseAbility owned, EAbilitySlot target, bool enhanced, bool corrupted) {
		var copy = WithCopies(Intrinsics(owned), () => target == EAbilitySlot.Invalid
			? pawn.AddItem(owned.AbilityName, enhanced, corrupted)
			: pawn.AddItem(owned.AbilityName, target, enhanced, corrupted));
		if (copy != null) {
			Sync(pawn);
			if (StaggeredShots.TryGetValue(pawn.EntityHandle, out var suspended)) UpdateShots(pawn, suspended);
		}
		return copy;
	}

	// Removing one modifier can synchronously destroy another (e.g. an aura's recipient).
	// Resolve each removal against the current list before using its native pointer.
	private static void RemoveEffects(CBaseEntity pawn, Dictionary<nint, Effect> effects) {
		foreach (var (handle, effect) in effects) {
			var mod = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == handle);
			if (mod != null && Source.Get(mod.Handle) == effect.Source && mod.SubclassVData?.Name == effect.Name)
				pawn.RemoveModifier(mod);
		}
	}

	internal static bool HasWork => Repairs.Count != 0 || Previous.Count != 0 || StaggeredShots.Count != 0 || DuplicateAuras.HasWork;

	public static bool Sync(CCitadelPlayerPawn pawn) {
		if (!pawn.IsValid) return false;
		var groups = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).GroupBy(a => a.AbilityName).ToArray();
		DuplicateAuras.Track(pawn, groups.Any(g => DuplicateAuras.IsAura(g.Key) && g.Count() > 1));
		if (!StaggeredShots.ContainsKey(pawn.EntityHandle) && groups.Any(g => g.Key == "upgrade_crackshot" &&
			g.Any(a => a.IsOnCooldown) && g.Any(a => a.CooldownEnd != g.First().CooldownEnd)))
			StaggeredShots.Add(pawn.EntityHandle, new());
		Repairs.TryGetValue(pawn.EntityHandle, out var repairs);
		Previous.TryGetValue(pawn.EntityHandle, out var previous);
		bool duplicates = groups.Any(g => g.Count() > 1);
		if (repairs == null && previous == null && !duplicates) return false;
		var desired = new Dictionary<Effect, (CCitadelBaseAbility Item, Schema.CModifierVData Data)>();
		foreach (var group in groups) {
			if (group.Count() == 1 && previous?.Any(e => e.Source == group.First().EntityHandle) != true) continue;
			foreach (var data in Intrinsics(group.First())) {
				string name = data.EntryName;
				foreach (var item in group) desired[new(item.EntityHandle, name)] = (item, data);
			}
		}

		// A restored inventory may already have one native instance. Prefer that instance
		// if it replaces a repair after a respawn. Never remove an effect owned by other code.
		var live = pawn.ModifierProp?.Modifiers ?? [];
		var present = new HashSet<Effect>();
		var own = new HashSet<nint>();
		var remove = new Dictionary<nint, Effect>();
		foreach (var mod in live) {
			if (mod.SubclassVData is not { } data) continue;
			var effect = new Effect(Source.Get(mod.Handle), data.Name);
			if (effect.Name == TrophyCounter && desired.TryGetValue(effect, out var trophy)) {
				int earned = trophy.Item.GetField<int>("CCitadel_Item_TrophyCollector"u8, "m_iTrophyCount"u8);
				var counter = SchemaObject.At<Schema.CBaseModifier>(mod.Handle);
				if (counter.m_iStackCount != earned) counter.m_iStackCount = (short)Math.Clamp(earned, 0, short.MaxValue);
			}
			if (previous?.Contains(effect) == true && !desired.ContainsKey(effect)) {
				remove[mod.Handle] = effect;
				continue;
			}
			if (repairs != null && repairs.TryGetValue(mod.Handle, out var original) && original == effect)
				own.Add(mod.Handle);
			else present.Add(effect);
		}
		if (repairs != null) {
			foreach (var (handle, effect) in repairs.ToArray()) {
				if (own.Contains(handle)) {
					if (desired.ContainsKey(effect) && present.Add(effect)) continue;
					remove[handle] = effect;
				}
				repairs.Remove(handle);
			}
		}
		RemoveEffects(pawn, remove);
		if (pawn.IsAlive) {
			foreach (var (effect, entry) in desired) {
				if (present.Contains(effect)) continue;
				if (effect.Name == MysticShot && StaggeredShots.TryGetValue(pawn.EntityHandle, out var suspended) && suspended.Contains(effect.Source)) continue;
				var mod = WithCopies([entry.Data], () => pawn.AddModifier(effect.Name, caster: pawn, ability: entry.Item));
				if (mod != null) (repairs ??= Repairs[pawn.EntityHandle] = new())[mod.Handle] = effect;
			}
		}
		if (repairs?.Count == 0) Repairs.Remove(pawn.EntityHandle);
		if (desired.Count == 0) Previous.Remove(pawn.EntityHandle);
		else Previous[pawn.EntityHandle] = desired.Keys.ToHashSet();
		return duplicates;
	}

	public static void ForgetDespawned() {
		foreach (var handle in Repairs.Keys.Where(h => CBaseEntity.FromHandle(h) == null).ToArray()) Repairs.Remove(handle);
		foreach (var handle in Previous.Keys.Where(h => CBaseEntity.FromHandle(h) == null).ToArray()) Previous.Remove(handle);
	}

	// Map changes invalidate native handles. Do not try to remove old repairs from
	// entities on the new map, even if the engine reuses a handle.
	internal static void ResetMap() {
		StaggeredShots.Clear();
		Repairs.Clear();
		Previous.Clear();
		DuplicateAuras.ResetMap();
	}

	public static void Unload() {
		foreach (var holder in StaggeredShots.Keys.ToArray())
			if (CBaseEntity.FromHandle<CCitadelPlayerPawn>(holder) is { } pawn) UpdateShots(pawn, StaggeredShots[holder], unloading: true);
		StaggeredShots.Clear();
		DuplicateAuras.Unload();
		foreach (var (handle, repairs) in Repairs) {
			if (CBaseEntity.FromHandle(handle) is not { } pawn) continue;
			RemoveEffects(pawn, repairs);
		}
		Repairs.Clear();
		Previous.Clear();
	}
}
