using DeadworksManaged.Api;

namespace ChaosEventsPlugin;

/// <summary>Center-screen announcements; the plugin says nothing in chat.</summary>
static class Hud {
	public static void Announce(string title, string description, RecipientFilter? to = null) =>
		NetMessages.Send(new CCitadelUserMsg_HudGameAnnouncement {
			TitleLocstring = title,
			DescriptionLocstring = description,
		}, to ?? RecipientFilter.All);
}
