using System.Text;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Keeps the stacks a hero builds up over a match (Bebop's Sticky Bomb, Mina's bats, Mo & Krill's
/// Combo health, ...) when an event takes an ability away and later gives it back. Removing an
/// ability destroys the entity holding them.
/// </summary>
/// <remarks>
/// Two places hold stacks: fields on the ability's own class (listed below, classes checked
/// against the Deadworks database) and stack counts on modifiers the ability put on its owner.
/// Both are read before the ability goes and written onto the new one. Modifier stack counts are
/// written in place, without a network notification: modifiers aren't entities.
/// </remarks>
static class Stacks {
	private sealed record Field(SchemaAccessor<float>? F, SchemaAccessor<int>? I);

	private static Field F(string cls, string field) => new(new(Encoding.UTF8.GetBytes(cls), Encoding.UTF8.GetBytes(field)), null);
	private static Field I(string cls, string field) => new(null, new(Encoding.UTF8.GetBytes(cls), Encoding.UTF8.GetBytes(field)));

	// ability name -> stack fields on its class
	private static readonly Dictionary<string, Field[]> Fields = new() {
		["citadel_ability_sticky_bomb"] = [F("CCitadel_Ability_StickyBomb", "m_flBombBonusHits"), F("CCitadel_Ability_StickyBomb", "m_flBombBonusKills")],
		["ability_artist_tether"] = [I("CCitadel_Ability_Artist_Tether", "m_iPermanentBuffCount")],
		["ability_ult_combo"] = [I("CCitadel_Ability_UltCombo", "m_iBonusHealth")],
		["ability_vampirebat_batswarm"] = [I("CCitadel_Ability_VampireBat_BatSwarm", "m_iBonusBats")],
		["ability_unicorn_luminousstrike"] = [I("CCitadel_Ability_Unicorn_LuminousStrike", "m_nStackCount")],
	};

	private static readonly SchemaAccessor<uint> _modAbility = new("CBaseModifier"u8, "m_hAbility"u8);
	private static readonly SchemaAccessor<short> _modStacks = new("CBaseModifier"u8, "m_iStackCount"u8);

	public sealed record Snapshot(string Ability, float[] Values, Dictionary<string, short> ModifierStacks);

	public static Snapshot Capture(CCitadelPlayerPawn pawn, CCitadelBaseAbility ability) {
		var name = ability.AbilityName;
		var values = Fields.TryGetValue(name, out var fields)
			? fields.Select(f => f.F != null ? f.F.Get(ability.Handle) : f.I!.Get(ability.Handle)).ToArray()
			: [];
		var mods = new Dictionary<string, short>();
		uint handle = ability.EntityHandle;
		foreach (var m in pawn.ModifierProp?.Modifiers ?? []) {
			if (_modAbility.Get(m.Handle) != handle) continue;
			short stacks = _modStacks.Get(m.Handle);
			if (stacks > 0 && m.SubclassVData?.Name is { } mod) mods[mod] = stacks;
		}
		return new Snapshot(name, values, mods);
	}

	/// <summary>Writes a snapshot onto the same ability, newly added again.</summary>
	public static void Restore(CCitadelPlayerPawn pawn, CCitadelBaseAbility ability, Snapshot snap) {
		if (ability.AbilityName != snap.Ability) return;
		if (Fields.TryGetValue(snap.Ability, out var fields) && fields.Length == snap.Values.Length) {
			for (int i = 0; i < fields.Length; i++) {
				if (fields[i].F is { } f) f.Set(ability.Handle, snap.Values[i]);
				else fields[i].I!.Set(ability.Handle, (int)snap.Values[i]);
			}
		}
		if (snap.ModifierStacks.Count == 0) return;
		uint handle = ability.EntityHandle;
		foreach (var m in pawn.ModifierProp?.Modifiers ?? []) {
			if (_modAbility.Get(m.Handle) != handle || m.SubclassVData?.Name is not { } mod) continue;
			if (snap.ModifierStacks.TryGetValue(mod, out var stacks))
				System.Runtime.InteropServices.Marshal.WriteInt16(_modStacks.GetAddress(m.Handle), stacks);
		}
	}
}
