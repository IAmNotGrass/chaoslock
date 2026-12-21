using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>Uniform model scale without an item, stat bonus or HUD timer.</summary>
public sealed class ShrinkEvent : ChaosEvent {
	public ShrinkEvent(ChaosConfig config) : base(config) { }

	public override string Id => "shrink";

	private readonly Dictionary<int, (uint Pawn, float Original)> _scaled = new();
	private float _multiplier;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_multiplier = WholeMatch && Config.WholeMatchShrinkScale > 0
			? Math.Clamp(Config.WholeMatchShrinkScale, 0.1f, 3f)
			: Math.Clamp(Config.ShrinkScale, 0.05f, 1f);
		Tick(pawns);
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (_multiplier == 1f || !float.IsFinite(_multiplier)) return;
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0) continue;
			bool eligible = pawn.IsAlive && pawn.TeamNum is 2 or 3;
			if (_scaled.TryGetValue(slot, out var saved)) {
				if (eligible && saved.Pawn == pawn.EntityHandle) continue;
				Restore(slot);
			}
			if (!eligible) continue;
			float original = pawn.BodyComponent?.SceneNode?.Scale ?? 1f;
			_scaled[slot] = (pawn.EntityHandle, original);
			pawn.SetScale(original * _multiplier);
		}
	}

	// Restore the exact pawn we scaled, even when its slot now controls another hero.
	private void Restore(int slot) {
		if (_scaled.Remove(slot, out var saved) && CBaseEntity.FromHandle(saved.Pawn) is { IsValid: true } pawn)
			pawn.SetScale(saved.Original);
	}

	public override void OnPlayerLeft(int slot) => Restore(slot);

	public override void End() {
		foreach (int slot in _scaled.Keys.ToArray()) Restore(slot);
	}
}
