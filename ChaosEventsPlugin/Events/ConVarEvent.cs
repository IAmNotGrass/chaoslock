using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Flips a boolean game convar on for the duration of the event and restores it afterwards.
/// </summary>
public sealed class ConVarEvent : ChaosEvent {
	private readonly string _id;
	private readonly string _conVar;
	private bool? _previous;

	public ConVarEvent(ChaosConfig config, string id, string conVar) : base(config) {
		_id = id;
		_conVar = conVar;
	}

	public override string Id => _id;

	public override bool CanStart() {
		if (ConVar.Find(_conVar) != null) return true;
		Console.WriteLine($"[Chaos] {_id}: convar {_conVar} not found");
		return false;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		var cvar = ConVar.Find(_conVar);
		if (cvar == null) return;
		_previous = cvar.GetBool();
		cvar.SetBool(true);
	}

	public override void End() {
		if (_previous is { } prev)
			ConVar.Find(_conVar)?.SetBool(prev);
		_previous = null;
	}
}
