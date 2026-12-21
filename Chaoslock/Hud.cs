using DeadworksManaged.Api;

namespace Chaoslock;

/// <summary>Center-screen announcements; the plugin says nothing in chat.</summary>
static class Hud {
	// Stock announcements have a duration but no update ID. Keep the same panel
	// for the waiting map instead of replaying its fade animation every few seconds.
	public static void WaitingNotice(RecipientFilter to, string? subtitle, bool replace) {
		if (subtitle == null) Announce("全员已准备", "3 秒后重开，进入热身", to, duration: 2.8f);
		else Announce("", subtitle, to, duration: 3600f);

		// Build 6916 shows two toasts. Try to displace the stale one with a
		// short, invisible trailing entry only when the displayed text changes.
		if (replace) Announce("", "\u200B", to, duration: 0.05f);
	}

	public static void Announce(string title, string description, RecipientFilter? to = null, float? duration = null) {
		var message = new CCitadelUserMsg_HudGameAnnouncement {
			TitleLocstring = title,
			DescriptionLocstring = description,
		};
		if (duration.HasValue) message.DurationOverride = duration.Value;
		NetMessages.Send(message, to ?? RecipientFilter.All);
	}
}
