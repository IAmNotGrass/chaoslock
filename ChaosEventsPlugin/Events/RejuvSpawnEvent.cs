using System.Numerics;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Drops several Rejuvenators (the mid boss's 复活石) at random, spread-out spots on the navmesh.
/// Whatever nobody picked up is removed when the event ends.
/// </summary>
public sealed class RejuvSpawnEvent : ChaosEvent {
	public RejuvSpawnEvent(ChaosConfig config) : base(config) { }

	public override string Id => "rejuv_stones";

	private readonly List<CBaseEntity> _spawned = new();

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_spawned.Clear();

		var points = NavPoints.Pick(pawns, Config.RejuvCount, Config.RejuvMinSpacing);
		foreach (var point in points) {
			var entity = CBaseEntity.CreateByDesignerName(Config.RejuvEntity);
			if (entity == null) {
				Console.WriteLine($"[Chaos] rejuv_stones: could not create {Config.RejuvEntity}");
				return;
			}
			var kv = new CEntityKeyValues();
			kv.SetVector("origin", point + Vector3.UnitZ * Config.RejuvHeightOffset);
			entity.Spawn(kv);
			_spawned.Add(entity);
		}

		Console.WriteLine($"[Chaos] rejuv_stones: spawned {_spawned.Count}/{Config.RejuvCount} at " +
			string.Join(", ", points.Select(p => $"({p.X:F0},{p.Y:F0},{p.Z:F0})")));
		if (points.Count < Config.RejuvCount)
			Console.WriteLine("[Chaos] rejuv_stones: not enough spread-out navmesh points; lower RejuvMinSpacing?");
	}

	public override void End() {
		if (Config.RejuvRemoveOnEnd)
			foreach (var e in _spawned)
				if (e.IsValid) // picked-up ones are already gone
					e.Remove();
		_spawned.Clear();
	}
}
