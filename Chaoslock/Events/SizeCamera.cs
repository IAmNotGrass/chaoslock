using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>One camera context per client, shared by all Chaoslock size effects.</summary>
internal sealed class SizeCamera {
	// Separate from Deadworks' default context and the game's own zoom / ability effects.
	internal const uint Context = 0x434C535A; // CLSZ
	private const uint Priority = 1;
	private readonly Dictionary<int, (uint Controller, uint Pawn, float Scale)> _active = new();

	internal bool HasActive => _active.Count != 0;

	// Colossus (1.2x): +20 distance, +20 height, horizontal target -10.
	// Beyond that, allow about one camera boom and one hero height per extra body.
	// Shrink Ray halves the camera boom, height and shoulder separation at 0.5x.
	// SetScale alone changes none of them. Follow the height closely but keep
	// more distance and shoulder clearance so the hero stays left of the reticle.
	internal static (float Back, float Up, float Side) Offsets(float scale) {
		if (!float.IsFinite(scale) || scale <= 0) return default;
		float delta = Math.Clamp(scale, 0.1f, 5f) - 1f;
		if (delta < 0) return (64 * delta, 80 * delta, -12 * delta);
		float first = Math.Min(delta, 0.2f), extra = delta - first;
		return (100 * first + 150 * extra, 100 * first + 70 * extra, -50 * first - 30 * extra);
	}

	// CameraController uses a network handle (14 index bits + 10 serial bits).
	// A server handle has 15 index bits. A missing or raw target is ignored by the client.
	private static uint CameraTarget(uint pawnHandle) =>
		(pawnHandle & 0x3fffu) | (((pawnHandle >> 15) & 0x3ffu) << 14);

	internal static CCitadelUserMsg_CameraController Reset(uint pawnHandle) => new() {
		Action = CameraAction.KEactionClearOpsForContext,
		ContextSymbolId = Context, TargetPawn = CameraTarget(pawnHandle)
	};

	// Match Colossus: queue a spring and hold per axis, with relative distance and height.
	internal static IEnumerable<CCitadelUserMsg_CameraController> Plan(uint pawnHandle, float scale, float seconds) {
		var (back, up, side) = Offsets(scale);
		if (back == 0 || seconds <= 0) yield break;
		uint targetPawn = CameraTarget(pawnHandle);
		foreach (var (param, target) in new[] {
			(CameraParam.KEparamDistance, back),
			(CameraParam.KEparamVertOffset, up),
			(CameraParam.KEparamHorizOffset, side),
		}) {
			var move = new CCitadelUserMsg_CameraController {
				Action = CameraAction.KEactionAddOp,
				Param = param, ParamMode = CameraParamMode.KEparamModeAllowInOneContext,
				ContextSymbolId = Context, Priority = Priority, Delay = 0,
				TargetPawn = targetPawn, Operation = CameraOperation.KEcameraOpSpring,
				RelativeValues = param != CameraParam.KEparamHorizOffset,
				Spring = new() { TargetFloat = target, SpringStrength = 10, MinSpeed = 0, MaxDuration = 0 }
			};
			yield return move;
			yield return new() {
				Action = move.Action, Param = param, ParamMode = move.ParamMode,
				ContextSymbolId = Context, Priority = Priority, Delay = 0,
				TargetPawn = targetPawn, Operation = CameraOperation.KEcameraOpMaintain,
				RelativeValues = false, Maintain = new() { Duration = seconds }
			};
		}
	}

	// Observe the resulting model scale, including native modifiers and SetScale fallbacks.
	// A camera belongs to the controller, so clear it even if its old pawn is already gone.
	public void Sync(IReadOnlyList<CCitadelPlayerPawn> pawns, float amberSeconds, float sapphireSeconds) {
		if (_active.Count == 0 && amberSeconds == 0 && sapphireSeconds == 0) return;
		var pending = _active.Keys.ToHashSet();
		foreach (var pawn in pawns) {
			if (!pawn.IsAlive || pawn.Controller is not { IsValid: true, Slot: >= 0 } player) continue;
			int slot = player.Slot;
			float seconds = pawn.TeamNum switch { 2 => amberSeconds, 3 => sapphireSeconds, _ => 0 };
			float scale = pawn.BodyComponent?.SceneNode?.Scale ?? 1f;
			if (!float.IsFinite(scale) || scale <= 0 || seconds <= 0 || Math.Abs(scale - 1) < 0.001f) continue;
			pending.Remove(slot);
			if (_active.TryGetValue(slot, out var last) && last.Controller == player.EntityHandle
				&& last.Pawn == pawn.EntityHandle && Math.Abs(last.Scale - scale) < 0.001f) continue;
			Clear(slot);
			_active[slot] = (player.EntityHandle, pawn.EntityHandle, scale);
			foreach (var message in Plan(pawn.EntityHandle, scale, seconds)) NetMessages.Send(message, player.Recipients, true);
		}
		foreach (int slot in pending) Clear(slot);
	}

	public void Forget(int slot) => _active.Remove(slot);

	private void Clear(int slot) {
		if (_active.Remove(slot, out var previous) && Players.FromSlot(slot) is { IsValid: true } player
			&& player.EntityHandle == previous.Controller) NetMessages.Send(Reset(previous.Pawn), player.Recipients, true);
	}
}
