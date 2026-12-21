namespace Chaoslock;

// One match-clock deadline drives the host panel, the short notice and the event switch.
internal sealed class EventClock {
	public float Deadline { get; private set; } = float.MaxValue;
	public int Duration { get; private set; }
	private bool _pending;

	public void Schedule(float now, int seconds) {
		Duration = seconds;
		Deadline = now + seconds;
		_pending = seconds > 3;
	}

	public void Cancel() {
		Deadline = float.MaxValue;
		Duration = 0;
		_pending = false;
	}

	public bool TakeReminder(float now) {
		if (!_pending || now < Deadline - 3) return false;
		_pending = false;
		// Skip stale notices if the clock jumped past the three-second window.
		return now < Deadline - 2;
	}

	public static float Remaining(float deadline, float now) => Math.Max(0.01f, deadline - now);

	// Source measures a modifier duration from creation, even if we change it later.
	public static float TotalDuration(float created, float now, float remaining) =>
		Math.Max(0f, now - created) + remaining;

	public static int Left(float deadline, float now) => (int)MathF.Ceiling(Math.Max(0, deadline - now));
}
