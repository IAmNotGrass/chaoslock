using DeadworksManaged.Api;

namespace Chaoslock.Events;

// Native shop recipes consume at most one of each distinct component, but the engine
// removes every matching ability entity. Keep the native purchase and its price.
internal static class DuplicateItemUpgrades {
	private sealed record Copy(uint Handle, string Name, int Bits, float CooldownStart, float CooldownEnd,
		int Charges, EAbilitySlot[] Imbues);
	private sealed record Purchase(CCitadelPlayerController Player, CCitadelPlayerPawn Pawn,
		HashSet<uint> OriginalItems, Copy[][] Stacks);
	private static readonly Dictionary<int, Purchase> Pending = new();

	internal static void ResetMap() => Pending.Clear();

	public static void BeforePurchase(CCitadelPlayerController player, Action<Action> nextTick) {
		if (player.GetHeroPawn() is not { IsValid: true } pawn) return;
		var items = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).ToArray();
		var stacks = items.GroupBy(a => a.AbilityName)
			.Where(g => g.Count() > 1).Select(g => g.Select(a => {
				var imbues = a.ImbuedAbilities;
				var slots = imbues.Count == 0 ? [] : Kits.Slots.Where(slot =>
					imbues.Contains(pawn.AbilityComponent.GetAbilityBySlot(slot)?.AbilityName ?? "")).ToArray();
				return new Copy(a.EntityHandle, g.Key, a.UpgradeBits, a.CooldownStart, a.CooldownEnd, a.RemainingCharges, slots);
			}).ToArray()).ToArray();
		if (stacks.Length == 0) return;
		int slot = player.Slot;
		var purchase = new Purchase(player, pawn, items.Select(a => a.EntityHandle).ToHashSet(), stacks);
		Pending[slot] = purchase;
		nextTick(() => {
			if (Pending.TryGetValue(slot, out var current) && ReferenceEquals(current, purchase)) Finish(slot);
		});
	}

	public static void Finish(int slot) {
		if (!Pending.Remove(slot, out var purchase)) return;
		var pawn = purchase.Pawn;
		if (!pawn.IsValid || !purchase.Player.IsValid || purchase.Player.GetHeroPawn()?.EntityHandle != pawn.EntityHandle) return;
		var items = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).ToArray();
		var gained = items.Where(a => !purchase.OriginalItems.Contains(a.EntityHandle)).ToArray();
		if (gained.Length != 1) return;
		var remaining = items.Select(a => a.EntityHandle).ToHashSet();
		foreach (var stack in purchase.Stacks) {
			if (stack[0].Name == gained[0].AbilityName) continue;
			foreach (var copy in stack.Where(c => !remaining.Contains(c.Handle)).Skip(1)) {
				var restored = pawn.AddItem(copy.Name, (copy.Bits & (int)UpgradeFlags.Enhanced) != 0,
					(copy.Bits & (int)UpgradeFlags.Corrupted) != 0);
				if (restored == null) {
					Console.WriteLine($"[Chaos] Could not restore spare {copy.Name} after buying {gained[0].AbilityName}");
					continue;
				}
				restored.UpgradeBits = copy.Bits;
				foreach (var abilitySlot in copy.Imbues) pawn.ImbueItem(restored, abilitySlot);
				restored.CooldownStart = copy.CooldownStart;
				restored.CooldownEnd = copy.CooldownEnd;
				restored.SetField("CCitadelBaseAbility"u8, "m_iRemainingCharges"u8, copy.Charges);
			}
		}
	}
}
