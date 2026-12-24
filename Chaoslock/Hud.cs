using DeadworksManaged.Api;

namespace Chaoslock;

/// <summary>Center-screen announcements; the plugin says nothing in chat.</summary>
static class Hud {
	// Stock announcements have a duration but no update ID. Keep the same panel
	// for the waiting map instead of replaying its fade animation every few seconds.
	public static void WaitingNotice(RecipientFilter to, string? subtitle, bool replace) {
		// The client can queue two announcements. Evict the stale entry first
		// so even a client showing only the newest toast gets the actual list.
		if (replace) Announce("", "\u200B", to, duration: 0.05f);
		if (subtitle == null) Announce("全员已准备", "3 秒后进入对局", to, duration: 2.8f);
		else Announce("", subtitle, to, duration: ReadyCheck.NoticeDuration);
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
