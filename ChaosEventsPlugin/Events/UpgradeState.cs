using System.Reflection;
using System.Runtime.InteropServices;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Keeps the HUD's upgrade pips in step with abilities an event hands out. The pips aren't read
/// from the ability: the controller's PlayerDataGlobal_t has a list of (ability id, packed upgrade
/// info), m_vecAbilityUpgradeState, which the game fills when a point is spent. Upgrade bits set
/// directly took effect but left that list alone, so a handed-out ability showed no pips (and
/// the "ability upgraded" message didn't change that).
/// </summary>
/// <remarks>
/// Growing the list needs the game's allocator and telling clients needs the network
/// notification; Deadworks has both but keeps them internal, so they're read from its callback
/// table once. If that fails (another Deadworks version) this does nothing and says so once.
/// </remarks>
static unsafe class UpgradeState {
	private static readonly SchemaAccessor<byte> _playerData = new("CCitadelPlayerController"u8, "m_PlayerDataGlobal"u8);
	private static readonly SchemaAccessor<byte> _list = new("PlayerDataGlobal_t"u8, "m_vecAbilityUpgradeState"u8);
	private static readonly SchemaAccessor<uint> _itemId = new("AbilityUpgradeState_t"u8, "m_ItemID"u8);
	private static readonly SchemaAccessor<uint> _itemInfo = new("AbilityUpgradeState_t"u8, "m_nUpgradeInfo"u8);
	private static readonly SchemaAccessor<uint> _abilityInfo = new("CCitadelBaseAbility"u8, "m_nUpgradeInfo"u8);

	private sealed class Natives {
		public required delegate* unmanaged[Cdecl]<void*, int, short, int, void> NotifyStateChanged;
		public required delegate* unmanaged[Cdecl]<void*, int, int, byte> GrowUtlVector;
		public required int Stride;
	}

	private static Natives? _natives;
	private static bool _triedNatives;

	private static Natives? Load() {
		if (_triedNatives) return _natives;
		_triedNatives = true;
		try {
			var interop = typeof(CBaseEntity).Assembly.GetType("DeadworksManaged.Api.NativeInterop", throwOnError: true)!;
			var table = interop.GetField("_cb", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
			nint Callback(string name) => (nint)table.GetType().GetField(name)!.GetValue(table)! is var p && p != 0
				? p : throw new InvalidOperationException($"{name} isn't bound");
			var classSize = (delegate* unmanaged[Cdecl]<byte*, int>)Callback("GetSchemaClassSize");
			int stride;
			fixed (byte* n = "AbilityUpgradeState_t\0"u8) stride = classSize(n);
			if (stride < 8) throw new InvalidOperationException($"AbilityUpgradeState_t is {stride} bytes");
			_natives = new Natives {
				NotifyStateChanged = (delegate* unmanaged[Cdecl]<void*, int, short, int, void>)Callback("NotifyStateChanged"),
				GrowUtlVector = (delegate* unmanaged[Cdecl]<void*, int, int, byte>)Callback("GrowUtlVector"),
				Stride = stride,
			};
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] upgrade pips: can't reach Deadworks' internals ({ex.GetType().Name}: {ex.Message}); handed-out abilities will show no upgrade pips");
		}
		return _natives;
	}

	// CUtlVector: int size, then the element pointer at 8 (Deadworks' GrowUtlVector uses the same layout).
	private static int Count(nint list) => Marshal.ReadInt32(list);
	private static nint Data(nint list) => Marshal.ReadIntPtr(list + 8);

	private static nint ListOf(CCitadelPlayerController controller) =>
		_list.GetAddress(_playerData.GetAddress(controller.Handle));

	/// <summary>
	/// Writes <paramref name="ability"/>'s current upgrade info into its owner's list, adding an
	/// entry for an ability the player never had. Call after setting its upgrade bits.
	/// </summary>
	public static void Sync(CCitadelPlayerPawn pawn, CCitadelBaseAbility ability) {
		if (pawn.Controller is not { } controller || Load() is not { } n) return;
		uint id = MurmurHash2.HashLowerCase(ability.AbilityName, 0x31415926);
		uint info = _abilityInfo.Get(ability.Handle);
		nint list = ListOf(controller);
		int count = Count(list);
		for (int i = 0; i < count; i++) {
			nint e = Data(list) + i * n.Stride;
			if (_itemId.Get(e) != id) continue;
			if (_itemInfo.Get(e) == info) return;
			Write(_itemInfo, e, info);
			Changed(controller, n);
			return;
		}
		if (n.GrowUtlVector((void*)list, n.Stride, count + 1) == 0) {
			Console.WriteLine($"[Chaos] upgrade pips: couldn't grow {controller.PlayerName}'s upgrade list");
			return;
		}
		nint slot = Data(list) + count * n.Stride;
		// An existing entry as the template, in case the struct carries more than its two fields.
		if (count > 0) Buffer.MemoryCopy((void*)Data(list), (void*)slot, n.Stride, n.Stride);
		else new Span<byte>((void*)slot, n.Stride).Clear();
		Write(_itemId, slot, id);
		Write(_itemInfo, slot, info);
		Marshal.WriteInt32(list, count + 1);
		Changed(controller, n);
	}

	// Not SchemaAccessor.Set: that would report the change on the element as if it were an entity.
	private static void Write(SchemaAccessor<uint> field, nint element, uint value) =>
		Marshal.WriteInt32(field.GetAddress(element), (int)value);

	private static void Changed(CCitadelPlayerController controller, Natives n) {
		int offset = (int)(ListOf(controller) - controller.Handle);
		n.NotifyStateChanged((void*)controller.Handle, offset, 0, 0);
	}

	/// <summary>The list as "name=info" pairs, for the log (ids it can't name are shown in hex).</summary>
	public static string Describe(CCitadelPlayerPawn pawn) {
		if (pawn.Controller is not { } controller || Load() is not { } n) return "unavailable";
		var names = HeroKits.All.Values.SelectMany(k => k.Abilities)
			.Concat(pawn.AbilityComponent.Abilities.Where(a => a.IsValid).Select(a => a.AbilityName))
			.Distinct().ToDictionary(a => MurmurHash2.HashLowerCase(a, 0x31415926), a => a);
		nint list = ListOf(controller);
		var parts = new List<string>();
		for (int i = 0, count = Count(list); i < count; i++) {
			nint e = Data(list) + i * n.Stride;
			uint id = _itemId.Get(e);
			parts.Add($"{(names.TryGetValue(id, out var name) ? name : $"0x{id:x8}")}=0x{_itemInfo.Get(e):x8}");
		}
		return $"{parts.Count} entries (stride {n.Stride}): {string.Join(", ", parts)}";
	}

	/// <summary>An ability's own packed upgrade info, for the log next to <see cref="Describe"/>.</summary>
	public static uint InfoOf(CCitadelBaseAbility ability) => _abilityInfo.Get(ability.Handle);
}
