using System.Numerics;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>Random, spread-out navmesh points for events that drop things around the map.</summary>
static class NavPoints {
	private static readonly Random _rng = new();
	private const int AttemptsPerPoint = 30;

	/// <summary>
	/// Up to <paramref name="count"/> points around the map centre and around every living hero,
	/// at least <paramref name="minSpacing"/> units apart. May return fewer on a crowded map.
	/// </summary>
	public static List<Vector3> Pick(IReadOnlyList<CCitadelPlayerPawn> pawns, int count, float minSpacing) {
		var origins = new List<Vector3> { Vector3.Zero };
		origins.AddRange(pawns.Where(p => p.IsAlive).Select(p => p.Position));

		var points = new List<Vector3>();
		float minSq = minSpacing * minSpacing;
		for (int i = 0; i < count * AttemptsPerPoint && points.Count < count; i++) {
			var origin = origins[_rng.Next(origins.Count)];
			if (Nav.GetRandomPoint(origin, 0f, 6000f) is not { } p) continue;
			if (points.All(q => Vector3.DistanceSquared(p, q) >= minSq))
				points.Add(p);
		}
		return points;
	}
}
