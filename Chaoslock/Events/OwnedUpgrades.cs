using System.Reflection;
using System.Runtime.InteropServices;
using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// The controller's networked list of the items a player owns (PlayerDataGlobal_t.m_vecUpgrades,
/// item ids). The shop is client UI; what it gets from the server about ownership is this list,
/// so emptying it is how duplicate_items tries to have the shop offer Buy instead of Sell.
/// </summary>
/// <remarks>
/// Telling clients about the change and growing the list need Deadworks' NotifyStateChanged and
/// GrowUtlVector, which it keeps internal; they're read from its callback table once. Without
/// them (another Deadworks version) nothing is touched and the log says so once.
/// </remarks>
static unsafe class OwnedUpgrades {
	private static readonly SchemaAccessor<byte> _playerData = new("CCitadelPlayerController"u8, "m_PlayerDataGlobal"u8);
	private static readonly SchemaAccessor<byte> _list = new("PlayerDataGlobal_t"u8, "m_vecUpgrades"u8);

	private static delegate* unmanaged[Cdecl]<void*, int, short, int, void> _notify;
	private static delegate* unmanaged[Cdecl]<void*, int, int, byte> _grow;
	private static bool? _available;

	private static bool Available() {
		if (_available is { } known) return known;
		try {
			var interop = typeof(CBaseEntity).Assembly.GetType("DeadworksManaged.Api.NativeInterop", throwOnError: true)!;
			var table = interop.GetField("_cb", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
			nint Callback(string name) => (nint)table.GetType().GetField(name)!.GetValue(table)! is var p && p != 0
				? p : throw new InvalidOperationException($"{name} isn't bound");
			_notify = (delegate* unmanaged[Cdecl]<void*, int, short, int, void>)Callback("NotifyStateChanged");
			_grow = (delegate* unmanaged[Cdecl]<void*, int, int, byte>)Callback("GrowUtlVector");
			_available = true;
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] owned-items list: can't reach Deadworks' internals ({ex.GetType().Name}: {ex.Message}); the shop keeps showing Sell");
			_available = false;
		}
		return _available.Value;
	}

	// CUtlVector: int count, then the element pointer at 8.
	private static nint ListOf(CCitadelPlayerController c) => _list.GetAddress(_playerData.GetAddress(c.Handle));

	public static uint[] Read(CCitadelPlayerController c) {
		nint list = ListOf(c);
		int count = Marshal.ReadInt32(list);
		nint data = Marshal.ReadIntPtr(list + 8);
		var ids = new uint[Math.Clamp(count, 0, 256)];
		for (int i = 0; i < ids.Length; i++) ids[i] = (uint)Marshal.ReadInt32(data + i * 4);
		return ids;
	}

	/// <summary>Replaces the list with <paramref name="ids"/> and tells clients; false if it couldn't.</summary>
	public static bool Write(CCitadelPlayerController c, IReadOnlyList<uint> ids) {
		if (!Available()) return false;
		nint list = ListOf(c);
		if (ids.Count > 0 && _grow((void*)list, 4, ids.Count) == 0) return false;
		nint data = Marshal.ReadIntPtr(list + 8);
		for (int i = 0; i < ids.Count; i++) Marshal.WriteInt32(data + i * 4, (int)ids[i]);
		Marshal.WriteInt32(list, ids.Count);
		_notify((void*)c.Handle, (int)(list - c.Handle), 0, 0);
		return true;
	}
}
