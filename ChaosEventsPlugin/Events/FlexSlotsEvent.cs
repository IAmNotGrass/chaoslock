using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Unlocks all four flex item slots for both teams for the rest of the match.
/// </summary>
/// <remarks>
/// The closest the server can get to "no item limit": the slot count itself is enforced by the
/// shop on each player's client too. Once fired it stays for the match and leaves the pool;
/// a new match (or chaos_stop) makes it available again.
/// </remarks>
public sealed class FlexSlotsEvent : ChaosEvent {
	public FlexSlotsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "all_flex_slots";

	private const ushort AllFlexSlots = 1 | 2 | 4 | 8; // EFlexSlotTypes_t Slot01..Slot04
	private bool _applied;

	public override bool CanStart() => !_applied;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_applied = true;
		foreach (var team in Entities.ByDesignerName("citadel_team_manager")) {
			if (team.TeamNum is not (2 or 3)) continue;
			team.SetField("CCitadelTeam"u8, "m_nFlexSlotsUnlocked"u8, AllFlexSlots);
			// Same notification the game sends when a slot unlocks normally, so the HUD updates.
			foreach (int flag in (int[])[1, 2, 4, 8])
				NetMessages.Send(new CCitadelUserMsg_FlexSlotUnlocked { TeamNumber = team.TeamNum, FlexslotUnlocked = flag }, RecipientFilter.All);
		}
	}

	// Permanent for the match: taking slots away would strand items already in them.
	public override void End() { }

	public override void Shutdown() => _applied = false;
}
