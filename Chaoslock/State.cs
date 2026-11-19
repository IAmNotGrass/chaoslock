using System.Text.Json;
using Chaoslock.Events;
using DeadworksManaged.Api;

namespace Chaoslock;

/// <summary>
/// What the Chaoslock app's 对局 page shows, and the player actions it offers. Every two seconds a
/// "[Chaos/state] {json}" line goes to the console, which the app reads (and keeps out of the log
/// it shows): the mode, the running events with their time left, and the players.
/// </summary>
public partial class Chaoslock {
	private const int AmberTeam = 2, SapphireTeam = 3;

	private void EmitState() {
		float now = Clock;
		var main = Main;
		object Timed(Active a, float total) => new { id = a.Event.Id, left = Math.Max(0, (int)(a.EndsAt == float.MaxValue ? _nextAt - now : a.EndsAt - now)), total = (int)total };
		var state = new {
			mode = Config.ModeName,
			running = _running,
			map = Server.MapName,
			next = _running && _timed && main == null && _nextAt != float.MaxValue ? (int?)Math.Max(0, _nextAt - now) : null,
			main = main == null ? null : Timed(main, Config.IntervalSeconds),
			bonus = _active.Where(a => a.Bonus).Select(a => Timed(a, Config.BonusDurationSeconds)).ToList(),
			rules = _active.Where(a => a.Rule).Select(a => a.Event.Id).ToList(),
			players = Players.GetAll().Where(c => c.IsValid).Select(c => {
				var pawn = c.GetHeroPawn();
				return new {
					slot = c.Slot,
					name = c.PlayerName,
					team = (pawn?.TeamNum ?? c.TeamNum) switch { AmberTeam => "amber", SapphireTeam => "sapphire", _ => "none" },
					hero = pawn == null ? null : HeroName(pawn),
					heroId = pawn == null ? null : HeroId(pawn),
					bot = c.IsBot,
				};
			}).ToList(),
		};
		Console.WriteLine("[Chaos/state] " + JsonSerializer.Serialize(state));
	}

	private static string? HeroId(CCitadelPlayerPawn pawn) {
		try {
			return pawn.HeroID.ToHeroName();
		} catch (KeyNotFoundException) {
			return null;
		}
	}

	private static string? HeroName(CCitadelPlayerPawn pawn) {
		try {
			var name = pawn.HeroID.ToHeroName();
			return HeroKits.All.TryGetValue(name, out var kit) ? kit.Name : name;
		} catch (KeyNotFoundException) {
			return null;
		}
	}

	[Command("chaos_items", ConsoleOnly = true, Description = "List your items with slot and upgrade bits")]
	public void CmdItems(Caller caller) {
		var pawn = caller.Player?.GetHeroPawn() ?? throw new CommandException("Run this from your game console (F7) while you have a hero.");
		foreach (var a in pawn.AbilityComponent.Abilities.Where(a => a.IsValid))
			caller.Reply($"{a.AbilityName} slot={a.AbilitySlot} bits=0x{a.UpgradeBits:X} item={a.IsItem}");
	}

	[Command("chaos_kick", ConsoleOnly = true, Description = "Kick a player: chaos_kick <slot>", Permission = "chaos.admin")]
	public void CmdKick(Caller caller, int slot) {
		var c = Players.FromSlot(slot) ?? throw new CommandException($"[Chaos] No player in slot {slot}.");
		Server.Kick(slot);
		Console.WriteLine($"[Chaos] Kicked {c.PlayerName}");
	}

	[Command("chaos_team", ConsoleOnly = true, Description = "Move a player to the other team: chaos_team <slot>", Permission = "chaos.admin")]
	public void CmdTeam(Caller caller, int slot) {
		var c = Players.FromSlot(slot) ?? throw new CommandException($"[Chaos] No player in slot {slot}.");
		int team = (c.GetHeroPawn()?.TeamNum ?? c.TeamNum) == AmberTeam ? SapphireTeam : AmberTeam;
		c.ChangeTeam(team);
		Console.WriteLine($"[Chaos] Moved {c.PlayerName} to team {team}");
	}
}
