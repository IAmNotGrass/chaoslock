namespace Chaoslock.Events;

// Only the named effect of each cast loses its timeout. All other modifiers
// (travel, cast delay, per-target aura linger, etc.) keep the game's timing.
internal static class UnlimitedPolicy {
	internal const string Singularity = "citadel_ability_self_vacuum/modifier_vacuumaura";
	internal const string FireTrail = "ability_flame_dash/modifier_flamedash/modifier_flamedash_ground_aura";
	internal const string DragonFire = "ability_bookworm_dragonfire/groundaura";

	internal const string HighAlert = "ability_warden_high_alert/modifier_warden_high_alert";
	internal const string Flurry = "ability_bullet_flurry/modifier_citadel_bullet_flurry";
	internal const string Dome = "ability_ice_dome/modifier_ice_dome";
	internal const string Wall = "citadel_ability_fissure_wall/modifier_fissure_wall";
	internal const string Tower = "citadel_ability_shieldedsentry/modifier_forge_mini_turret_innate_modifier";
	internal const string ShadowForm = "citadel_ability_infinity_slash/buff";
	internal const string DomeFriendly = Dome + "/ice_dome_friendly_aura";
	internal const string DomeEnemy = Dome + "/ice_dome_enemy_aura";

	private static readonly HashSet<string> Window = [
		ShadowForm, "citadel_ability_infinity_slash/timer",
		"viscous_restorative_goo/modifier_restorative_goo",
		"viscous_restorative_goo/viscous_self_cube_model_swap",
		"upgrade_metal_skin/modifier_citadel_metal_skin",
		"upgrade_unstoppable/modifier_unstoppable"
	];

	private static readonly HashSet<string> Persistent = [
		Flurry, Dome, DomeFriendly, DomeEnemy, Wall, Tower, HighAlert,
		"ability_ult_combo/modifier_ult_combo_self",
		"ability_ult_combo/modifier_ult_combo_target",
		"citadel_ability_storm_cloud/modifier_citadel_stormcloud",
		"synth_affliction/modifier_synth_affliction_debuff",
		FireTrail, DragonFire, Singularity,
		"ability_gravity_lasso/modifier_citadel_gravity_lasso_self",
		"ability_gravity_lasso/modifier_citadel_gravity_lasso_enemy",
		"citadel_ability_wraith_rapidfire/modifier_rapidfire",
		"ability_power_surge/modifier_power_surge",
		"upgrade_infuser/modifier_infuser",
		"upgrade_fleetfoot_boots/modifier_fleetfoot_boots",
		"upgrade_dps_aura/modifier_dps_aura_active"
	];
	private static readonly HashSet<string> NormalCooldown =
		Persistent.Concat(Window).Select(name => name[..name.IndexOf('/')]).ToHashSet(StringComparer.Ordinal);

	internal static bool Channel(string ability) => ability is "citadel_ability_self_vacuum" or
		"ability_ult_combo" or "citadel_ability_storm_cloud" or "citadel_ability_bebop_laser_beam";

	// Storm Cloud locks horizontal input during takeoff. Loop after its 3.5s
	// expansion, safely before the base 7s timeout, even without upgrades.
	internal static float ChannelLoopStart(string ability) =>
		ability == "citadel_ability_storm_cloud" ? 3.75f : 0.5f;

	internal static float ExtendChannel(float start, float now, float loopStart) =>
		now - start > loopStart + 0.5f ? now - loopStart : start;

	internal static bool KeepCooldown(string ability) => ability != "ability_warden_high_alert" &&
		(NormalCooldown.Contains(ability) || Channel(ability) ||
		ability is "upgrade_ability_refresher" or "upgrade_ability_power_shard");

	internal static bool EndsWithEvent(string name) => Window.Contains(name);
	internal static bool Extend(string name, string owner) =>
		(Persistent.Contains(name) || Window.Contains(name)) && owner == (name switch {
			FireTrail or DragonFire or DomeFriendly or DomeEnemy => "point_modifier_thinker",
			Tower => "npc_shielded_sentry",
			_ => "player"
		});

	// Skip casts made before this event, including cooldowns already counting down.
	internal static float Cap(float start, float end, float since, float now) =>
		float.IsFinite(start) && float.IsFinite(end) && start >= since && start <= now &&
		end > now && end > start + 0.1f ? start + 0.1f : end;
}
