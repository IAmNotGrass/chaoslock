namespace ChaosEventsPlugin.Events;

/// <summary>
/// Every released hero's abilities in their real slots 1-3, then the ultimate: the
/// ESlot_Signature_1..4 bindings in the game's heroes.vdata (m_mapBoundAbilities, read from the
/// client's pak01). Heroes still in development are left out. The game keeps a hero's loadout in
/// a map the API can't read, hence the table.
/// </summary>
static class HeroKits {
	public static readonly IReadOnlyDictionary<string, (string Name, string[] Abilities)> All = new Dictionary<string, (string, string[])> {
		["hero_artist"] = ("Violet", ["ability_artist_homingbrush", "ability_artist_rollingprojectile", "ability_artist_tether", "ability_artist_bamboogrove"]),
		["hero_astro"] = ("Holliday", ["ability_explosive_barrel", "ability_bounce_pad", "ability_crackshot", "ability_gravity_lasso"]),
		["hero_atlas"] = ("Abrams", ["citadel_ability_bull_heal", "citadel_ability_bull_charge", "citadel_ability_passive_beefy", "citadel_ability_bull_leap"]),
		["hero_baba"] = ("Baba", ["ability_baba_bubbling_brew", "ability_baba_bench_run", "ability_baba_hexing_brew", "ability_baba_ultimate_2"]),
		["hero_bebop"] = ("Bebop", ["citadel_ability_uppercut", "citadel_ability_sticky_bomb", "citadel_ability_hook", "citadel_ability_bebop_laser_beam"]),
		["hero_bookworm"] = ("Paige", ["ability_bookworm_dragonfire", "ability_bookworm_knightbarrier", "ability_bookworm_aoemagic", "ability_bookworm_knightcharge"]),
		["hero_chessmaster"] = ("Solomon", ["ability_chessmaster_throwbishop", "ability_chessmaster_knightbuff", "ability_chessmaster_forkpiece", "ability_chessmaster_queen"]),
		["hero_chrono"] = ("Paradox", ["citadel_ability_chrono_pulse_grenade", "citadel_ability_chrono_time_wall", "citadel_ability_chrono_kinetic_carbine", "citadel_ability_chrono_swap"]),
		["hero_deadpack"] = ("Deadman Danny", ["ability_deadpack_chargeblast", "ability_deadpack_rocketeer", "ability_deadpack_flamethrower", "ability_deadpack_ultimate"]),
		["hero_doorman"] = ("The Doorman", ["ability_doorman_bomb", "ability_doorman_doorway", "ability_doorman_luggage_cart", "ability_doorman_hotel"]),
		["hero_drifter"] = ("Drifter", ["drifter_blood_blast", "drifter_shadow_mark", "ability_drifter_hunger", "drifter_darkness"]),
		["hero_dynamo"] = ("Dynamo", ["citadel_ability_stomp", "citadel_ability_void_sphere", "citadel_ability_nikuman", "citadel_ability_self_vacuum"]),
		["hero_familiar"] = ("Rem", ["ability_familiar_ability02", "ability_familiar_attach", "ability_familiar_helpinghands", "ability_familiar_ability01"]),
		["hero_fencer"] = ("Apollo", ["ability_fencer_throwblade", "ability_fencer_riposte", "ability_fencer_lunge", "ability_fencer_ultimate"]),
		["hero_forge"] = ("McGinnis", ["citadel_ability_shieldedsentry", "citadel_ability_mobile_resupply", "citadel_ability_fissure_wall", "citadel_ability_rocket_barrage"]),
		["hero_frank"] = ("Victor", ["ability_frank_shocktarget2", "ability_frank_selfzap", "ability_frank_painaura", "ability_frank_revive"]),
		["hero_ghost"] = ("Lady Geist", ["ability_blood_bomb", "ability_life_drain", "ability_blood_shards", "ability_health_swap"]),
		["hero_gigawatt"] = ("Seven", ["citadel_ability_lightning_ball", "citadel_ability_static_charge", "ability_power_surge", "citadel_ability_storm_cloud"]),
		["hero_haze"] = ("Haze", ["ability_sleep_dagger", "ability_smoke_bomb", "ability_stacking_damage", "ability_bullet_flurry"]),
		["hero_hornet"] = ("Vindicta", ["citadel_ability_hornet_chain", "citadel_ability_hornet_leap", "citadel_ability_hornet_sting", "citadel_ability_hornet_snipe"]),
		["hero_inferno"] = ("Infernus", ["ability_incendiary_projectile", "ability_flame_dash", "ability_afterburn", "ability_fire_bomb"]),
		["hero_kelvin"] = ("Kelvin", ["ability_ice_grenade", "ability_icepath", "ability_icebeam", "ability_ice_dome"]),
		["hero_lash"] = ("Lash", ["citadel_ability_lash_down_strike", "citadel_ability_lash", "ability_lash_flog", "citadel_ability_lash_ultimate"]),
		["hero_magician"] = ("Sinclair", ["ability_magician_magicbolt", "ability_magician_cloneturret", "ability_magician_animalhexarea", "ability_magician_copyult"]),
		["hero_mirage"] = ("Mirage", ["mirage_fire_beetles", "mirage_tornado", "mirage_sand_phantom", "mirage_teleport"]),
		["hero_nano"] = ("Calico", ["ability_nano_clustergrenade", "ability_nano_dash", "ability_nano_catform", "ability_nano_shadow_pulse"]),
		["hero_necro"] = ("Graves", ["ability_necro_hauntingskull", "ability_necro_zombiewall", "ability_necro_fear", "ability_necro_gravestone"]),
		["hero_nurse"] = ("Nurse Harrow", ["ability_nurse_leech_therapy", "ability_nurse_adrenaline_rush", "ability_nurse_healing_needles", "ability_nurse_fear"]),
		["hero_orion"] = ("Grey Talon", ["ability_charged_shot", "ability_power_jump", "ability_immobilize_trap", "ability_guided_arrow"]),
		["hero_priest"] = ("Venator", ["ability_priest_flashbang", "ability_priest_knockback", "ability_priest_beartrap", "ability_priest_weaponswap"]),
		["hero_punkgoat"] = ("Billy", ["ability_punkgoat_ult", "ability_punkgoat_goatflip", "ability_punkgoat_blasted", "ability_punkgoat_tether"]),
		["hero_ratking"] = ("Rat King", ["ability_ratking_scrap_grenade", "ability_ratking_ratnibble", "ability_ratking_ratarmor", "ability_ratking_standard_bearer"]),
		["hero_shiv"] = ("Shiv", ["citadel_ability_shiv_dagger", "citadel_ability_shiv_dash", "citadel_ability_shiv_defer_damage", "citadel_ability_shiv_killing_blow"]),
		["hero_slork"] = ("Fathom", ["fathom_scalding_spray", "fathom_breach", "fathom_reefdweller_harpoon", "fathom_lurkers_ambush"]),
		["hero_synth"] = ("Pocket", ["synth_barrage", "synth_plasma_flux", "synth_pulse", "synth_affliction"]),
		["hero_tengu"] = ("Ivy", ["citadel_ability_tengu_urn", "citadel_ability_tangotether", "citadel_ability_tengu_stone_form", "citadel_ability_tengu_airlift"]),
		["hero_trapper"] = ("Trapper", ["ability_trapper_poisonjar", "ability_trapper_webwall", "ability_trapper_spidershield", "ability_trapper_spiderwave"]),
		["hero_unicorn"] = ("Celeste", ["ability_unicorn_radiantblast", "ability_unicorn_prismaticguard", "ability_unicorn_luminousstrike", "ability_unicorn_dazzlingorb"]),
		["hero_vampirebat"] = ("Mina", ["ability_vampirebat_steallife", "ability_vampirebat_batblink", "ability_vampirebat_lovebites", "ability_vampirebat_batswarm"]),
		["hero_viper"] = ("Vyper", ["ability_viper_debuffdagger", "ability_viper_venom", "ability_viper_snakedash", "ability_viper_petrifybola"]),
		["hero_viscous"] = ("Viscous", ["viscous_goo_grenade", "viscous_restorative_goo", "viscous_telepunch", "viscous_goo_bowling_ball"]),
		["hero_warden"] = ("Warden", ["ability_warden_crowd_control", "ability_warden_high_alert", "ability_warden_lock_down", "ability_warden_riot_protocol"]),
		["hero_werewolf"] = ("Silver", ["ability_werewolf_unloadgun", "ability_werewolf_kickflip", "ability_werewolf_netshot", "ability_werewolf_transformation"]),
		["hero_wraith"] = ("Wraith", ["citadel_ability_card_toss", "citadel_ability_projectmind", "citadel_ability_wraith_rapidfire", "citadel_ability_psychic_lift"]),
		["hero_wrecker"] = ("Wrecker", ["citadel_ability_wrecker_bouldergrenade", "ability_wrecker_salvage", "ability_scrap_blast", "citadel_ability_wrecker_garbage_suck"]),
		["hero_yamato"] = ("Yamato", ["citadel_ability_power_slash", "citadel_ability_flying_strike", "citadel_ability_healing_slash", "citadel_ability_infinity_slash"]),
		["hero_krill"] = ("Mo & Krill", ["ability_intimidate", "ability_burrow", "ability_throw_sand", "ability_ult_combo"]),
	};
}
