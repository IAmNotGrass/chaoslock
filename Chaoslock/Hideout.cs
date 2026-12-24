using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock;

public partial class Chaoslock {
	// The table is also the Play button. Keep its model and the other Hideout
	// stations intact. Prefab instances can add a prefix to each target name.
	private void ConfigureHideout() {
		if (_phase != Phase.Lobby || !InHideout) return;
		int buttons = 0, zones = 0, labels = 0;
		foreach (var entity in Entities.ByDesignerName("citadel_hideout_button")) {
			if (!entity.IsValid) continue;
			var button = entity.AsSchema<Schema.CCitadelHideoutInteractableProp>();
			if (button.m_eHideoutAction != Schema.EHideoutButtonAction.k_ePlay &&
				!entity.Name.EndsWith("button_play", StringComparison.OrdinalIgnoreCase)) continue;
			button.m_eHideoutAction = Schema.EHideoutButtonAction.k_eNone;
			button.m_eAltHideoutAction = Schema.EHideoutButtonAction.k_eNone;
			button.m_flInteractDistance = 0;
			if (button.m_eHideoutAction == Schema.EHideoutButtonAction.k_eNone && button.m_flInteractDistance == 0) buttons++;
		}
		foreach (var entity in Entities.ByDesignerName("trigger_multiple")) {
			if (!entity.IsValid || !entity.Name.EndsWith("aoe_fortune_teller", StringComparison.OrdinalIgnoreCase)) continue;
			entity.AcceptInput("Disable");
			if (entity.AsSchema<Schema.CBaseTrigger>().m_bDisabled) zones++;
		}
		foreach (var entity in Entities.ByDesignerName("point_clientui_world_panel")) {
			if (!entity.IsValid || !entity.Name.EndsWith("playLabel", StringComparison.OrdinalIgnoreCase)) continue;
			var panel = entity.AsSchema<Schema.CPointClientUIWorldPanel>();
			panel.m_bEnabled = false;
			if (!panel.m_bEnabled) labels++;
		}
		Console.WriteLine($"[Chaos] Hideout: disabled play={buttons} proximity={zones} label={labels}");
	}
}
