using System.Runtime.InteropServices;
using System.Text;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Keeps what a hero builds up over a match (Bebop's Sticky Bomb, Vindicta's Assassinate kills,
/// Grey Talon's owl kills, Mina's bats, ...) when an event takes an ability away and later gives
/// it back. Removing an ability destroys the entity holding it.
/// </summary>
/// <remarks>
/// Two places hold it, and both are copied from the old ability onto the new one:
/// <list type="bullet">
/// <item>number fields on the ability's own class (<see cref="StackFields"/>, generated from the
/// game's schema for every hero ability);</item>
/// <item>stack counts on modifiers the ability put on its owner. A modifier that only appears
/// when earned (a kill bonus) is added back from the restored ability before its count is set.</item>
/// </list>
/// A modifier that has to be added back is added once per stack, the way the game grants each
/// kill, so every step reaches clients (the HUD's stack count). Counts on modifiers that are
/// already there are written in place, without a network notification: modifiers aren't
/// entities, so the HUD may not show those until the game next updates them.
/// </remarks>
static class Stacks {
	private static readonly Dictionary<(string, string), SchemaAccessor<byte>> _accessors = new();

	private static nint Address(CBaseEntity e, string cls, string field) {
		if (!_accessors.TryGetValue((cls, field), out var a))
			_accessors[(cls, field)] = a = new SchemaAccessor<byte>(Encoding.UTF8.GetBytes(cls), Encoding.UTF8.GetBytes(field));
		return a.GetAddress(e.Handle);
	}

	private static double Read(nint p, char type) => type switch {
		'f' => BitConverter.Int32BitsToSingle(Marshal.ReadInt32(p)),
		'i' => Marshal.ReadInt32(p),
		'u' => (uint)Marshal.ReadInt32(p),
		's' => Marshal.ReadInt16(p),
		'w' => (ushort)Marshal.ReadInt16(p),
		_ => 0,
	};

	private static readonly Dictionary<(string, string), object> _typed = new();

	private static SchemaAccessor<T> Typed<T>(string cls, string field) where T : unmanaged {
		if (!_typed.TryGetValue((cls, field), out var a))
			_typed[(cls, field)] = a = new SchemaAccessor<T>(Encoding.UTF8.GetBytes(cls), Encoding.UTF8.GetBytes(field));
		return (SchemaAccessor<T>)a;
	}

	/// <summary>Through the schema setter, which tells clients when the field is networked (HUD counters).</summary>
	private static void Write(CBaseEntity e, string cls, string field, char type, double v) {
		switch (type) {
			case 'f': Typed<float>(cls, field).Set(e.Handle, (float)v); break;
			case 'i': Typed<int>(cls, field).Set(e.Handle, (int)v); break;
			case 'u': Typed<uint>(cls, field).Set(e.Handle, (uint)v); break;
			case 's': Typed<short>(cls, field).Set(e.Handle, (short)v); break;
			case 'w': Typed<ushort>(cls, field).Set(e.Handle, (ushort)v); break;
		}
	}

	private static readonly SchemaAccessor<uint> _modAbility = new("CBaseModifier"u8, "m_hAbility"u8);
	private static readonly SchemaAccessor<short> _modStacks = new("CBaseModifier"u8, "m_iStackCount"u8);

	public sealed record Snapshot(string Ability, double[] Values, Dictionary<string, short> ModifierStacks);

	public static Snapshot Capture(CCitadelPlayerPawn pawn, CCitadelBaseAbility ability) {
		var name = ability.AbilityName;
		var values = StackFields.All.TryGetValue(name, out var fields)
			? fields.Select(f => Read(Address(ability, f.Class, f.Field), f.Type)).ToArray()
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
		if (StackFields.All.TryGetValue(snap.Ability, out var fields) && fields.Length == snap.Values.Length) {
			for (int i = 0; i < fields.Length; i++)
				Write(ability, fields[i].Class, fields[i].Field, fields[i].Type, snap.Values[i]);
		}

		foreach (var (mod, stacks) in snap.ModifierStacks) {
			// The restored ability may have recreated it (intrinsic), an old one may still be on
			// the player, or it only existed once earned: then add it back from this ability.
			var live = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.SubclassVData?.Name == mod)
				?? AddStacked(pawn, ability, mod, stacks);
			if (live == null) {
				Console.WriteLine($"[Chaos] stacks: could not restore {mod} ({stacks}) on {pawn.Controller?.PlayerName}");
				continue;
			}
			if (_modStacks.Get(live.Handle) < stacks)
				Marshal.WriteInt16(_modStacks.GetAddress(live.Handle), stacks);
		}
	}

	/// <summary>
	/// Adds an earned modifier back one stack at a time. Stops as soon as an add doesn't raise
	/// the count on the first instance (the modifier doesn't stack that way); the caller then
	/// writes the rest in place.
	/// </summary>
	private static CBaseModifier? AddStacked(CCitadelPlayerPawn pawn, CCitadelBaseAbility ability, string mod, short stacks) {
		// Asked for with its count up front ("stack_count" is the name the game's modifier
		// table uses), so the count is part of what's first sent to clients.
		CBaseModifier? first;
		using (var kv = new KeyValues3()) {
			kv.SetInt("stack_count", stacks);
			first = pawn.AddModifier(mod, kv, caster: pawn, ability: ability);
		}
		if (first == null) return null;
		if (_modStacks.Get(first.Handle) >= stacks) return first;
		for (int i = 1; i < stacks; i++) {
			short before = _modStacks.Get(first.Handle);
			var again = pawn.AddModifier(mod, caster: pawn, ability: ability);
			if (again != null && again.Handle != first.Handle) {
				// A second instance instead of another stack: undo it and stop.
				pawn.RemoveModifier(again);
				break;
			}
			if (_modStacks.Get(first.Handle) <= before) break;
		}
		return first;
	}
}
