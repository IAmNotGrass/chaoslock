using System.Runtime.Loader;
using DeadworksManaged.Api;
using Chaoslock;

using Chaoslock.Events;

if (!UnlimitedPolicy.Extend(UnlimitedPolicy.FireTrail, "point_modifier_thinker") ||
    !UnlimitedPolicy.Extend(UnlimitedPolicy.DragonFire, "point_modifier_thinker") ||
    UnlimitedPolicy.Extend(UnlimitedPolicy.FireTrail + "/modifier_flamedash_burn", "player") ||
    UnlimitedPolicy.Extend("ability_flame_dash/modifier_flamedash", "player") ||
    UnlimitedPolicy.Extend(UnlimitedPolicy.Singularity + "/modifier_vacuumaura_target", "player") ||
    UnlimitedPolicy.Extend("ability_bookworm_aoemagic/root", "player") ||
    !UnlimitedPolicy.KeepCooldown("ability_bookworm_dragonfire") ||
    !UnlimitedPolicy.KeepCooldown("synth_affliction") ||
    !UnlimitedPolicy.KeepCooldown("upgrade_infuser") ||
    UnlimitedPolicy.KeepCooldown("ability_bookworm_knightcharge") ||
    UnlimitedPolicy.Cap(9, 35, 10, 14) != 35 || UnlimitedPolicy.Cap(12, 15, 10, 12) != 12.1f ||
    UnlimitedPolicy.Cap(12, 12.05f, 10, 12) != 12.05f)
    throw new InvalidOperationException("Unexpected unlimited ability rule");
foreach (string name in new[] { UnlimitedPolicy.ShadowForm, "viscous_restorative_goo/modifier_restorative_goo",
    "upgrade_unstoppable/modifier_unstoppable", "upgrade_metal_skin/modifier_citadel_metal_skin" })
    if (!UnlimitedPolicy.EndsWithEvent(name) || !UnlimitedPolicy.Extend(name, "player"))
        throw new InvalidOperationException($"Missing event boundary for {name}");
foreach (string name in new[] { "ability_ult_combo", "citadel_ability_storm_cloud", "citadel_ability_bebop_laser_beam",
    "citadel_ability_self_vacuum" })
    if (!UnlimitedPolicy.Channel(name) || !UnlimitedPolicy.KeepCooldown(name))
        throw new InvalidOperationException($"Invalid channel rule for {name}");
foreach (var (name, duration) in new[] {
    ("citadel_ability_storm_cloud", 7f), ("citadel_ability_bebop_laser_beam", 11f),
    ("citadel_ability_self_vacuum", 2.75f), ("ability_ult_combo", 2.4f)
}) {
    float start = 100f, loop = UnlimitedPolicy.ChannelLoopStart(name);
    for (int tick = 1; tick <= 64 * 60; tick++) {
        float now = 100f + tick / 64f;
        if (now - start >= duration)
            throw new InvalidOperationException($"{name} timed out before its next extension");
        start = UnlimitedPolicy.ExtendChannel(start, now, loop);
        if (name == "citadel_ability_storm_cloud" && now - start < Math.Min(now - 100f, 3.5f))
            throw new InvalidOperationException("Storm Cloud repeated takeoff or interrupted expansion");
    }
}
if (UnlimitedPolicy.KeepCooldown("ability_warden_high_alert") ||
    !UnlimitedPolicy.Extend(UnlimitedPolicy.HighAlert, "player") ||
    UnlimitedPolicy.KeepCooldown("ability_guided_arrow") ||
    !UnlimitedPolicy.KeepCooldown("upgrade_ability_refresher") ||
    !UnlimitedPolicy.KeepCooldown("upgrade_ability_power_shard") ||
    UnlimitedPolicy.EndsWithEvent(UnlimitedPolicy.Wall) || UnlimitedPolicy.EndsWithEvent(UnlimitedPolicy.Tower) ||
    !UnlimitedPolicy.Extend(UnlimitedPolicy.Tower, "npc_shielded_sentry") ||
    !UnlimitedPolicy.Extend(UnlimitedPolicy.DomeFriendly, "point_modifier_thinker") ||
    UnlimitedPolicy.Extend(UnlimitedPolicy.DomeEnemy + "/modifier_debuff", "player") ||
    UnlimitedPolicy.Extend("citadel_ability_infinity_slash/channel", "player"))
    throw new InvalidOperationException("Unexpected timing or cooldown exception");
Console.WriteLine("Unlimited ability checks passed");

var clock = new EventClock();
clock.Schedule(0, 30);
if (clock.TakeReminder(20) || clock.TakeReminder(26.99f) || !clock.TakeReminder(27)
    || clock.TakeReminder(27) || clock.TakeReminder(27.5f) || clock.TakeReminder(30)
    || clock.Deadline != 30 || EventClock.Left(clock.Deadline, 27.25f) != 3)
    throw new InvalidOperationException("Expected just one reminder three seconds before the first event");
clock.Schedule(30, 30);
if (clock.TakeReminder(50) || !clock.TakeReminder(57.01f) || clock.TakeReminder(58))
    throw new InvalidOperationException("Reminder did not reset for a new event");
clock.Schedule(60, 30);
clock.Schedule(65, 45);
if (clock.TakeReminder(87) || !clock.TakeReminder(107))
    throw new InvalidOperationException("Manual switch retained stale reminder");
clock.Schedule(110, 30);
clock.Cancel();
if (clock.TakeReminder(137) || clock.Duration != 0 || clock.Deadline != float.MaxValue)
    throw new InvalidOperationException("Cancelled cycle retained a reminder");
clock.Schedule(0, 3);
if (clock.TakeReminder(0)) throw new InvalidOperationException("Short interval gave overlapping notices");
clock.Schedule(0, 30);
if (clock.TakeReminder(29) || clock.TakeReminder(30)) throw new InvalidOperationException("Late reminder");
Console.WriteLine("Event reminder checks passed");
foreach (int seconds in new[] { 12, 30, 45, 180 }) {
    clock.Schedule(100.25f, seconds);
    var end = clock.Deadline;
    if (EventClock.Remaining(end, 100.25f) != seconds || EventClock.Remaining(end, 107.75f) != seconds - 7.5f
        || EventClock.Remaining(end, end - 0.25f) != 0.25f)
        throw new InvalidOperationException("Modifier did not count down to the event deadline");
    // Creation time is engine time, while the scheduler uses match time.
    float total = EventClock.TotalDuration(40, 50, EventClock.Remaining(end, 107.75f));
    if (total != seconds + 2.5f) throw new InvalidOperationException("Wrong end time for an existing buff");
}
Console.WriteLine("Event modifier timing checks passed");

var room = new ReadyCheck();
if (ReadyCheck.Command(" .R ") != "ready" || ReadyCheck.Command("。r") != "ready"
    || ReadyCheck.Command(".ready now") != "" || ReadyCheck.Command(".取消") != "cancel")
    throw new InvalidOperationException("Unexpected ready chat command");
if (room.Update(10, [], false) || room.StartAt != null)
    throw new InvalidOperationException("Empty room started a countdown");
room.Ready(11);
room.Ready(11);
if (room.Update(11, [11, 22], false) || room.StartAt != null)
    throw new InvalidOperationException("Duplicate ready counted for a second player");
room.Ready(22);
if (room.Update(12, [11, 22], false) || room.Update(14.99f, [11, 22], false)
    || room.StartAt != 15 || room.Update(15, [11, 22], true) || room.StartAt != null)
    throw new InvalidOperationException("A joining player must cancel the three-second countdown");
room.Update(16, [11, 22], false);
room.Leave(22);
if (room.IsReady(22) || room.StartAt != null || room.Update(20, [11, 33], false)
    || room.StartAt != null || room.Update(21, [11], false) || !room.Update(24, [11], false))
    throw new InvalidOperationException("Slot reuse or solo readiness failed");
room.Reset();
if (room.IsReady(11) || room.StartAt != null) throw new InvalidOperationException("Readiness leaked across maps");
(ulong Id, string Name, int Hero) first = (11, "小明", 7);
(ulong Id, string Name, int Hero) joining = (22, "<b>甲</b>\n乙", 0);
var second = joining with { Hero = 8 };
if (room.UpdateSubtitle([joining]) != ReadyCheck.Change.None || room.CurrentSubtitle != null
    || room.UpdateSubtitle([first]) != ReadyCheck.Change.First
    || room.CurrentSubtitle?.Contains("未准备　小明") != true)
    throw new InvalidOperationException("Wait for a real hero, then broadcast immediately");
if (ReadyCheck.Command("。名单") != "roster" || room.IsReady(11) || room.StartAt != null)
    throw new InvalidOperationException("Private roster lookup changed readiness");
if (room.UpdateSubtitle([first, joining]) != ReadyCheck.Change.None
    || room.UpdateSubtitle([first, second]) != ReadyCheck.Change.Replace
    || room.CurrentSubtitle?.Contains("小明、&lt;b&gt;甲&lt;/b&gt; 乙") != true)
    throw new InvalidOperationException("Late selection must update everyone without another ready command");
for (int i = 0; i < 14400; i++)
    if (room.UpdateSubtitle([first, second]) != ReadyCheck.Change.None)
        throw new InvalidOperationException("Repeated hero callbacks replayed the subtitle");
room.Ready(11);
if (room.UpdateSubtitle([first, second]) != ReadyCheck.Change.Replace
    || room.CurrentSubtitle!.Contains("小明") || room.UpdateSubtitle([first, second with { Hero = 9 }]) != ReadyCheck.Change.Replace)
    throw new InvalidOperationException("Ready player or hero switch was not handled");
room.Ready(22);
room.Update(5, [11, 22], false);
if (room.UpdateSubtitle([first, second]) != ReadyCheck.Change.Replace || room.CurrentSubtitle != null
    || room.UpdateSubtitle([first, second]) != ReadyCheck.Change.None)
    throw new InvalidOperationException("Launch countdown should appear once");
room.Leave(22);
room.Update(6, [11, 22], true);
if (room.UpdateSubtitle([first, joining]) != ReadyCheck.Change.Replace
    || room.CurrentSubtitle?.Contains("等待其他玩家选角") != true
    || room.UpdateSubtitle([first, second]) != ReadyCheck.Change.Replace)
    throw new InvalidOperationException("Late hero selection did not cancel the countdown and restore the roster");
room.Reset();
if (room.UpdateSubtitle([first]) != ReadyCheck.Change.First)
    throw new InvalidOperationException("Subtitle state leaked across maps");
if (room.Delivery(11, 7, 0) != ReadyCheck.Change.None || room.Delivery(11, 7, 6.99f) != ReadyCheck.Change.None
    || room.Delivery(11, 7, 7) != ReadyCheck.Change.First || room.Delivery(11, 7, 50) != ReadyCheck.Change.None)
    throw new InvalidOperationException("Level-up grace period or one-shot delivery failed");
room.UpdateSubtitle([first, second]);
if (room.Delivery(11, 7, 51) != ReadyCheck.Change.Replace || room.Delivery(22, 8, 51) != ReadyCheck.Change.None)
    throw new InvalidOperationException("A new pick should immediately update the earlier player's roster");
room.Ready(11);
room.UpdateSubtitle([first, second]);
if (room.Delivery(22, 8, 58) != ReadyCheck.Change.First || room.CurrentSubtitle!.Contains("小明")
    || room.Delivery(22, 8, 59) != ReadyCheck.Change.None)
    throw new InvalidOperationException("Delayed player must see only the latest roster");
room.Disconnect(22);
if (room.Delivery(22, 8, 60) != ReadyCheck.Change.None) throw new InvalidOperationException("Stale HUD on reconnect");
room.Ready(22);
room.Update(61, [11, 22], false);
room.UpdateSubtitle([first, second]);
if (room.Delivery(22, 8, 61) != ReadyCheck.Change.First)
    throw new InvalidOperationException("The launch countdown must bypass the level-up delay");
Console.WriteLine("Ready room checks passed");

// Usage: LoadTest <Chaoslock.dll>
// Deadworks loads plugins from a byte stream (so Assembly.Location is empty) and calls OnLoad.
// Outside the game there is no timer system, so OnLoad is expected to get as far as its first
// Timer call and stop there. Anything thrown before that point fails the test; a native call
// made at load time crashes the process, which fails it too.

var asm = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(File.ReadAllBytes(args[0])));
var type = asm.GetTypes().Single(t => typeof(IDeadworksPlugin).IsAssignableFrom(t) && !t.IsAbstract);
var plugin = (IDeadworksPlugin)Activator.CreateInstance(type)!;

var configProp = type.GetProperty("Config")!;
var config = (IConfig)Activator.CreateInstance(configProp.PropertyType)!;
config.Validate();
if (config.GetType().GetProperty("WarmupSeconds")?.GetValue(config) is not 25)
    throw new InvalidOperationException("Expected a 25-second formal warmup");
foreach (string key in new[] { "FirstEventDelaySeconds", "IntervalSeconds" })
    if (config.GetType().GetProperty(key)?.GetValue(config) is not 30)
        throw new InvalidOperationException($"Unexpected default for {key}");
configProp.SetValue(plugin, config);

try {
	plugin.OnLoad(false);
	Console.WriteLine("OnLoad completed");
} catch (InvalidOperationException ex) when (ex.Message.Contains("Timer system not initialized")) {
	Console.WriteLine("OnLoad reached the timer setup (needs the game); everything before it ran fine");
} catch (Exception ex) {
	Console.Error.WriteLine($"OnLoad failed: {ex}");
	return 1;
}
return 0;
