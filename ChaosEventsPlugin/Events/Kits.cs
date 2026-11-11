using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>Reading and replacing a hero's four ability slots, keeping the points spent in each slot.</summary>
static class Kits {
	public static readonly EAbilitySlot[] Slots = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];
	public const int UltSlot = 3;

	/// <summary>Ability names and upgrade bits in slots 1-4 (null where a slot is empty).</summary>
	public static (string?[] Names, int[] Bits) Snapshot(CCitadelPlayerPawn pawn) {
		var names = new string?[4];
		var bits = new int[4];
		for (int i = 0; i < 4; i++) {
			var a = pawn.AbilityComponent.GetAbilityBySlot(Slots[i]);
			if (a == null || !a.IsValid) continue;
			names[i] = a.AbilityName;
			bits[i] = a.UpgradeBits;
		}
		return (names, bits);
	}

	/// <summary>Current upgrade bits per slot, falling back to <paramref name="fallback"/> for empty slots.</summary>
	public static int[] CurrentBits(CCitadelPlayerPawn pawn, int[] fallback) {
		var bits = new int[4];
		for (int i = 0; i < 4; i++)
			bits[i] = pawn.AbilityComponent.GetAbilityBySlot(Slots[i])?.UpgradeBits ?? fallback[i];
		return bits;
	}

	public static bool IsChanneling(CCitadelPlayerPawn pawn) =>
		Slots.Any(s => pawn.AbilityComponent.GetAbilityBySlot(s) is { IsValid: true, IsChanneling: true });

	/// <summary>Puts <paramref name="names"/> into slots 1-4 (null leaves a slot alone) with the given upgrade bits.</summary>
	public static void Replace(CCitadelPlayerPawn pawn, string?[] names, int[] bits, string who) {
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
			if (pawn.AbilityComponent.GetAbilityBySlot(Slots[i]) is { IsValid: true } added)
				added.UpgradeBits = bits[i];
		}
	}
}
