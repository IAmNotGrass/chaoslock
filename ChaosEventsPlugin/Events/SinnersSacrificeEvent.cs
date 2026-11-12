using System.Numerics;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Sinner's Sacrifices (迷失者抉择) all over the map, every one fully charged: a heavy melee takes
/// its souls and the heavy-hit buffs, a light melee one buff. Whatever is left goes when the event ends.
/// </summary>
/// <remarks>
/// The vault's bonus comes from hitting it while its lights flash, its Critical state
/// (NPC_Vault_State_t: Idle 0, Active 1, Critical 2, then the success/failure states). Each
/// spawned vault is held there every tick, so the first hit always lands in the window.
/// </remarks>
public sealed class SinnersSacrificeEvent : ChaosEvent {
	public SinnersSacrificeEvent(ChaosConfig config) : base(config) { }

	public override string Id => "sinners_sacrifice";

	private const string Subclass = "neutral_sinners_sacrifice";
	private const int Idle = 0, Active = 1, Critical = 2;
	private static readonly SchemaAccessor<int> _vaultState = new("CNPC_Neutral_SinnersSacrifice"u8, "m_iVaultState"u8);

	private readonly List<CAI_BaseNPC> _spawned = new();
	private bool _loggedState;

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_spawned.Clear();
		_loggedState = false;
		var points = NavPoints.Pick(pawns, Config.SinnersCount, Config.SinnersMinSpacing);
		foreach (var point in points) {
			var vault = CAI_BaseNPC.Create(Subclass, point, angles: new Vector3(0f, Random.Shared.Next(360), 0f));
			if (vault == null) {
				Console.WriteLine($"[Chaos] {Id}: could not create {Subclass}");
				break;
			}
			_spawned.Add(vault);
		}
		Console.WriteLine($"[Chaos] {Id}: spawned {_spawned.Count}/{Config.SinnersCount}" +
			(points.Count < Config.SinnersCount ? " (not enough spread-out navmesh points; lower SinnersMinSpacing?)" : ""));
		FrameTick(pawns);
	}

	/// <summary>Keeps every untouched vault flashing: a field read per vault per tick, written only when it changed.</summary>
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var vault in _spawned) {
			if (!vault.IsValid) continue;
			int state = _vaultState.Get(vault.Handle);
			if (state is Idle or Active) _vaultState.Set(vault.Handle, Critical);
			else if (state != Critical && !_loggedState) {
				_loggedState = true;
				Console.WriteLine($"[Chaos] {Id}: a vault went to state {state} (3 light success, 4 heavy success, 5 failure, 6 dead)");
			}
		}
		_spawned.RemoveAll(v => !v.IsValid);
	}

	public override void End() {
		if (Config.SinnersRemoveOnEnd)
			foreach (var vault in _spawned)
				if (vault.IsValid && vault.IsAlive) vault.Remove();
		_spawned.Clear();
	}
}
