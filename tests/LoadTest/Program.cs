using System.Runtime.Loader;
using DeadworksManaged.Api;
using Chaoslock;

using Chaoslock.Events;

if (!RebuyCommand.TryGetOwnedItem(["quickbuy", "add", "-1577315581", "0", "true", "1"], out var ownedToken)
    || ownedToken != 2717651715u ||
    !RebuyCommand.TryGetOwnedItem(["quickbuy", "add", "1770441818", "1", "true", "1"], out var positiveToken)
    || positiveToken != 1770441818u)
    throw new InvalidOperationException("Owned item token did not survive the quickbuy command");
foreach (string cmd in new[] {
    "quickbuy add 1770441818 0 false 1", "quickbuy remove 0 0 true", "quickbuy purchase",
    "quickbuy add 123 0 true 2", "quickbuy add 0 0 true 1", "quickbuy add x 0 true 1",
    "quickbuy add 123 -1 true 1", "quickbuy add", "sellitem upgrade_headshot_booster2"
})
    if (RebuyCommand.TryGetOwnedItem(cmd.Split(' '), out _))
        throw new InvalidOperationException($"Unexpected rebuy for {cmd}");
Console.WriteLine("Quickbuy command checks passed");

// Server handle and corresponding target captured from a native Colossus activation.
const uint pawnHandle = 928286440u, cameraTarget = 11159272u;
var resetCamera = SizeCamera.Reset(pawnHandle);
if (resetCamera.TargetPawn != cameraTarget || resetCamera.ContextSymbolId != SizeCamera.Context ||
    resetCamera.Action != CameraAction.KEactionClearOpsForContext ||
    SizeCamera.Reset(pawnHandle + (1u << 15)).TargetPawn != cameraTarget + (1u << 14))
    throw new InvalidOperationException("Camera reset does not target the correct pawn generation");
if (SizeCamera.Plan(pawnHandle, 1, 30).Any() || SizeCamera.Plan(pawnHandle, float.NaN, 30).Any() ||
    SizeCamera.Plan(pawnHandle, 2, 0).Any())
    throw new InvalidOperationException("No camera override expected");
if (SizeCamera.Offsets(2f) != (140f, 76f, -34f))
    throw new InvalidOperationException("2x camera framing changed");
if (SizeCamera.Offsets(0.5f) != (-32f, -40f, 6f) || SizeCamera.Offsets(0.1f).Back < -58f)
    throw new InvalidOperationException("Half-size model lost camera clearance");
var standard = SizeCamera.Offsets(1.2f);
if (Math.Abs(standard.Back - 20) > 0.001f || Math.Abs(standard.Up - 20) > 0.001f ||
    Math.Abs(standard.Side + 10) > 0.001f)
    throw new InvalidOperationException("Camera no longer matches Colossus");
var previousCamera = SizeCamera.Offsets(0.1f);
for (int step = 3; step <= 100; step++) {
    var next = SizeCamera.Offsets(step / 20f);
    if (next.Back <= previousCamera.Back || next.Up <= previousCamera.Up || next.Side >= previousCamera.Side)
        throw new InvalidOperationException($"Camera discontinuity at {step / 20f}");
    previousCamera = next;
}
foreach (var scale in new[] { 0.1f, 0.35f, 0.5f, 1.2f, 1.4f, 2f, 3f, 5f }) {
    foreach (float duration in new[] { 0.01f, 0.25f, 7.5f, 30f, 21600f }) {
        var plan = SizeCamera.Plan(pawnHandle, scale, duration).ToArray();
        if (plan.Length != 6 ||
            plan.Any(m => m.ContextSymbolId != SizeCamera.Context || m.Priority != 1 || m.TargetPawn != cameraTarget ||
                m.Action != CameraAction.KEactionAddOp || m.ParamMode != CameraParamMode.KEparamModeAllowInOneContext))
            throw new InvalidOperationException("Invalid camera sequence");
        foreach (var param in new[] { CameraParam.KEparamDistance, CameraParam.KEparamVertOffset, CameraParam.KEparamHorizOffset }) {
            var move = plan.Single(m => m.Param == param && m.Operation == CameraOperation.KEcameraOpSpring);
            var offsets = SizeCamera.Offsets(scale);
            float target = param == CameraParam.KEparamDistance ? offsets.Back :
                param == CameraParam.KEparamVertOffset ? offsets.Up : offsets.Side;
            if (move.RelativeValues != (param != CameraParam.KEparamHorizOffset)
                || move.Delay != 0 || move.Spring.SpringStrength != 10 || move.Spring.TargetFloat != target)
                throw new InvalidOperationException("Incorrect camera transition");
            var hold = plan.Single(m => m.Param == param && m.Operation == CameraOperation.KEcameraOpMaintain);
            if (hold.Delay != 0 || hold.RelativeValues || hold.Maintain.Duration != duration)
                throw new InvalidOperationException("Camera hold differs from remaining event time");
        }
    }
}
Console.WriteLine("Player scale camera checks passed");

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
// A manual map restart can arrive during the countdown. A late joiner must
// still have time to select a hero even when the old warmup would be over.
room.Reset();
if (room.StartAt != null || room.CurrentSubtitle != null || room.IsReady(11) || room.IsReady(22)
    || room.Update(120, [], false) || room.Update(150, [11], true) || room.Update(180, [11], false)
    || room.StartAt != null || room.UpdateSubtitle([first]) != ReadyCheck.Change.First)
    throw new InvalidOperationException("Restart must wait for a fresh roster and fresh readiness");
room.Ready(11);
if (room.Update(181, [11], false) || !room.Update(184, [11], false))
    throw new InvalidOperationException("Fresh readiness should still launch after three seconds");
Console.WriteLine("Ready room checks passed");

// Usage: LoadTest <Chaoslock.dll>
// Deadworks loads plugins from a byte stream (so Assembly.Location is empty) and calls OnLoad.
// Outside the game there is no timer system, so OnLoad is expected to get as far as its first
// Timer call and stop there. Anything thrown before that point fails the test; a native call
// made at load time crashes the process, which fails it too.

var asm = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(File.ReadAllBytes(args[0])));
// Use the shipped implementation, including the path that preserves unchanged cards.
var choose = asm.GetType("Chaoslock.BrawlChances")!.GetMethod("Choose",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
    .CreateDelegate<Func<uint, List<(uint, int)>, Random, uint>>();
var rng = new Random(42);
List<(uint, int)> pool = [(1, 37), (2, 100), (3, 137), (4, 1000)];
int totalWeight = pool.Sum(p => p.Item2);
foreach (bool native in new[] { true, false }) {
    int[] hits = new int[5];
    for (int i = 0; i < 60000; i++) {
        uint id = choose(native ? (uint)(i % 4 + 1) : 99u, pool, rng);
        if (id is < 1 or > 4) throw new Exception("Forbidden item returned");
        hits[id]++;
    }
    foreach (var (id, weight) in pool)
        if (Math.Abs(hits[id] - 60000.0 * weight / totalWeight) > 700) throw new Exception("Draft weights outside tolerance");
}
Console.WriteLine("Weighted draft checks passed");
var type = asm.GetTypes().Single(t => typeof(IDeadworksPlugin).IsAssignableFrom(t) && !t.IsAbstract);
var plugin = (IDeadworksPlugin)Activator.CreateInstance(type)!;

var configProp = type.GetProperty("Config")!;
var config = (IConfig)Activator.CreateInstance(configProp.PropertyType)!;
config.Validate();
// Exercise the shipped resolver with no players. Silver is the only possible random base.
var kitConfig = (IConfig)Activator.CreateInstance(configProp.PropertyType)!;
kitConfig.Validate();
var overrides = (List<string>)kitConfig.GetType().GetProperty("HeroCopySlots")!.GetValue(kitConfig)!;
var cached = (HashSet<string>)type.GetProperty("PrecachedHeroes")!.GetValue(null)!;
var copyType = asm.GetType("Chaoslock.Events.HeroCopyEvent", true)!;
string?[] ResolveCopy(bool wholeMatch) {
    var copy = Activator.CreateInstance(copyType, kitConfig, "hero_copy", null, null, false)!;
    copyType.GetProperty("WholeMatch")!.SetValue(copy, wholeMatch);
    copyType.GetMethod("Start")!.Invoke(copy, new object[] { Array.Empty<CCitadelPlayerPawn>() });
    return (string?[])copyType.GetField("_abilities", System.Reflection.BindingFlags.NonPublic |
        System.Reflection.BindingFlags.Instance)!.GetValue(copy)!;
}
cached.Add("hero_werewolf");
if (ResolveCopy(true).Any(string.IsNullOrEmpty)) throw new InvalidOperationException("Empty preset must still roll a full kit");
cached.Add("hero_bebop");
overrides[2] = "hero_bebop";
if (!ResolveCopy(true).SequenceEqual(new string?[] { null, null, "citadel_ability_hook", null }))
    throw new InvalidOperationException("A hook override must preserve slots 1, 2 and 4");
if (ResolveCopy(false).Any(string.IsNullOrEmpty)) throw new InvalidOperationException("Timed copies must still roll a full kit");
kitConfig.GetType().GetProperty("HeroCopyHero")!.SetValue(kitConfig, "hero_werewolf");
var fixedMix = ResolveCopy(true);
if (fixedMix.Any(string.IsNullOrEmpty) || fixedMix[2] != "citadel_ability_hook")
    throw new InvalidOperationException("Explicit base hero was not preserved");
cached.Clear();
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
