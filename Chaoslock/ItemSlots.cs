using DeadworksManaged.Api;
using DeadworksManaged.Game;
using Slots = DeadworksManaged.Game.Schema.EAbilitySlots_t;

namespace Chaoslock;

internal static class ItemSlots {
	// The 0.6.9 API's IsActiveItem still ends at slot four. Follow the generated game schema.
	public const ushort Unassigned = (ushort)Slots.ESlot_None;
	public static bool IsActive(EAbilitySlot slot) =>
		(ushort)slot is >= (ushort)Slots.ESlot_ActiveItem_First and <= (ushort)Slots.ESlot_ActiveItem_Last;

	public static bool IsBroker(int bits) =>
		bits >= 0 && (bits & (int)Schema.AbilityUpgradeBits_t.ABILITY_UPGRADE_BIT_CHRISTMAS_BROKER) != 0;

	public static bool OrdinaryOption(Schema.EItemDraftOptionType type, int bits) =>
		type == Schema.EItemDraftOptionType.StreetBrawl && !IsBroker(bits);

	public static int Capacity(bool enabled, bool disabledByLobby) =>
		enabled && !disabledByLobby ? (int)Slots.ESlot_ActiveItem_Last - (int)Slots.ESlot_ActiveItem_First + 1 : 4;

	// Build 6965 defaults the replicated event switch to off. Opting in at the
	// lobby level alone leaves both counters empty, even after the stock time.
	private static bool _enabledForMatch;

	public static void ConfigureChristmas(bool enabled) {
		if (!GameRules.IsValid || !ConVars.citadel_christmas_broker_enabled.Exists) return;
		if (!enabled) RestoreChristmas();
		else if (!ConVars.citadel_christmas_broker_enabled.Value &&
				ConVar.Find("citadel_christmas_broker_enabled") is { } broker) {
			broker.SetBool(true);
			_enabledForMatch = broker.GetBool();
			if (!_enabledForMatch) Console.WriteLine("[Chaos] Christmas Broker could not be enabled");
		}
		var game = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer);
		if (game.m_bChristmasBrokerDisabledByLobby == enabled)
			game.m_bChristmasBrokerDisabledByLobby = !enabled;
	}

	public static void RestoreChristmas() {
		if (!_enabledForMatch) return;
		ConVar.Find("citadel_christmas_broker_enabled")?.SetBool(false);
		_enabledForMatch = false;
	}

	public static int ActiveCapacity() {
		if (!GameRules.IsValid || !ConVars.citadel_christmas_broker_enabled.Exists) return 4;
		var rules = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer);
		return Capacity(ConVars.citadel_christmas_broker_enabled.Value, rules.m_bChristmasBrokerDisabledByLobby);
	}
}
