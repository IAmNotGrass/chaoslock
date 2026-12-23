using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Unlocks all four flex item slots for both teams for the rest of the match.
/// </summary>
/// <remarks>
/// Does what the game's own unlock (server.dll, behind the cheat command citadel_unlock_flex_slots)
/// does for each slot: OR the flag into CCitadelTeam.m_nFlexSlotsUnlocked and send
/// FlexSlotUnlocked. The total item count stays capped at the base slots plus these four: the
/// client shop enforces that, so "unlimited items" isn't reachable from the server. Once fired it stays for
/// the match and leaves the pool; a new match (or chaos_stop) makes it available again.
/// </remarks>
public sealed class FlexSlotsEvent : ChaosEvent {
	public FlexSlotsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "all_flex_slots";

	private const ushort AllFlexSlots = 1 | 2 | 4 | 8; // EFlexSlotTypes_t Slot01..Slot04
	private bool _applied;

	internal static IEnumerable<CBaseEntity> Teams() =>
		Entities.ByDesignerName("citadel_team_manager").Where(t => t.TeamNum is 2 or 3);

	private static ushort Unlocked(CBaseEntity team) => team.GetField<ushort>("CCitadelTeam"u8, "m_nFlexSlotsUnlocked"u8);

	// Pointless once objectives have opened every slot on both sides.
	public override bool CanStart() => !_applied && Teams().Any(t => (Unlocked(t) & AllFlexSlots) != AllFlexSlots);

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_applied = true;
		UnlockAll(notify: true);
	}

	// The waiting map has its own teams. Do not consume the event or play
	// four unlock notifications over the waiting roster.
	internal static void UnlockAll(bool notify, IEnumerable<CBaseEntity>? teams = null) {
		foreach (var team in teams ?? Teams()) {
			ushort before = Unlocked(team);
			if ((before & AllFlexSlots) == AllFlexSlots) continue;
			team.SetField("CCitadelTeam"u8, "m_nFlexSlotsUnlocked"u8, (ushort)(before | AllFlexSlots));
			// Like the game, notify only for slots that were still locked; the HUD plays its unlock effect.
			foreach (int flag in (int[])[1, 2, 4, 8])
				if (notify && (before & flag) == 0)
					NetMessages.Send(new CCitadelUserMsg_FlexSlotUnlocked { TeamNumber = team.TeamNum, FlexslotUnlocked = flag }, RecipientFilter.All);
			if (notify) Console.WriteLine($"[Chaos] all_flex_slots: team {team.TeamNum} flex slots 0x{before:x} -> 0x{Unlocked(team):x}");
		}
	}

	// Permanent for the match: taking slots away would strand items already in them.
	public override void End() { }

	public override void Shutdown() => _applied = false;
}
