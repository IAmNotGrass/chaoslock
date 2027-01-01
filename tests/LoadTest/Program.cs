using System.Runtime.Loader;
using DeadworksManaged.Api;
using Chaoslock;

using Chaoslock.Events;
using DraftType = DeadworksManaged.Game.Schema.EItemDraftOptionType;

if (!ItemSlots.IsActive((EAbilitySlot)8) || ItemSlots.IsActive(EAbilitySlot.Ability_Held) ||
    ItemSlots.IsActive(EAbilitySlot.Signature4) || ItemSlots.IsActive(EAbilitySlot.WeaponMelee) ||
    ItemSlots.Unassigned != 24 || (int)EAbilitySlot.WeaponMelee != 23 ||
    ItemSlots.Capacity(true, false) != 5 || ItemSlots.Capacity(false, false) != 4 ||
    ItemSlots.Capacity(true, true) != 4 || !ItemSlots.OrdinaryOption(DraftType.StreetBrawl, 128) ||
    ItemSlots.OrdinaryOption(DraftType.Christmas, 0) || ItemSlots.OrdinaryOption(DraftType.StreetBrawl, 256))
    throw new InvalidOperationException("Broker draft or active slot isolation failed");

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
if (ReadyCheck.Command(".list") != "roster" || ReadyCheck.Command(" 。LiSt ") != "roster"
    || ReadyCheck.Command("．LIST") != "roster" || ReadyCheck.Command(".list now") != ""
    || ReadyCheck.Command(".名单") != "" || room.IsReady(11) || room.StartAt != null)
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
// A live pawn can be recreated without changing either the hero or roster.
var hud = new ReadyCheck();
hud.UpdateSubtitle([first, second]);
if (hud.Delivery(11, 7, 0, 100) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 6, 100, leveled: true) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 7, 100) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 13, 100) != ReadyCheck.Change.First
    || hud.Delivery(11, 7, 14, 100, alive: false) != ReadyCheck.Change.None)
    throw new InvalidOperationException("Delay the HUD until the last level-up, not just the first hero callback");
hud.Ready(22);
hud.UpdateSubtitle([first, second]);
if (hud.Delivery(11, 7, 15, 100, alive: false) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 16, 100) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 17, 100) != ReadyCheck.Change.First
    || hud.CurrentSubtitle!.Contains("甲") || hud.Delivery(11, 7, 18, 100) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 19, 101) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 20, 101) != ReadyCheck.Change.First)
    throw new InvalidOperationException("Restore the latest roster once per new life or replacement pawn");
for (int tick = 1; tick < ReadyCheck.NoticeDuration * 4; tick++)
    if (hud.Delivery(11, 7, 20 + tick / 4f, 101) != ReadyCheck.Change.None)
        throw new InvalidOperationException("No periodic HUD flicker");
if (hud.Delivery(11, 7, 20 + ReadyCheck.NoticeDuration, 101) != ReadyCheck.Change.Replace)
    throw new InvalidOperationException("Renew only when the persistent notice expires");
hud.ResetView(11);
if (hud.Delivery(11, 7, 3700, 101) != ReadyCheck.Change.None
    || hud.Delivery(11, 7, 3707, 101) != ReadyCheck.Change.First || !hud.IsReady(22))
    throw new InvalidOperationException("Full connect must restore the local HUD without changing readiness");
hud.Ready(11);
hud.Update(3708, [11, 22], false);
hud.UpdateSubtitle([first, second]);
if (hud.Delivery(11, 7, 3708, 101, alive: false) == ReadyCheck.Change.None
    || hud.Delivery(11, 7, 3709, 101, alive: false) != ReadyCheck.Change.None)
    throw new InvalidOperationException("Only one countdown while dead");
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

// Team rolls must agree after sorting even with asynchronous picks, extra
// players, extra hands and a large number of one-sided rerolls.
{
    var deals = new PairedDraftRolls();
    int[] Deal(int round, int hand, int team, bool reroll = false) {
        var cards = deals.Deal(round, hand, team, reroll);
        if (cards.Length != 3 || cards.Any(c => c.Quality is < 0 or >= 100 || c.Enhanced is < 0 or >= 100))
            throw new Exception("Invalid paired draft outcome");
        return cards.Select(c => c.Quality * 100 + c.Enhanced).Order().ToArray();
    }
    for (int r = 0; r < 5; r++) {
        var amber = new List<int[]>[5];
        for (int h = 0; h < 5; h++) {
            amber[h] = [];
            for (int i = 0; i < 6; i++) amber[h].Add(Deal(r, h, 2));
            for (int i = 0; i < 137; i++) Deal(r, h, 3, true);
        }
        for (int h = 4; h >= 0; h--) {
            for (int i = 0; i < 6; i++) {
                if (!amber[h][i].SequenceEqual(Deal(r, h, 3)))
                    throw new Exception("Initial quality/enhancement rolls differ across teams");
            }
            for (int i = 0; i < 137; i++) Deal(r, h, 2, true);
            if (!Deal(r, h, 2, true).SequenceEqual(Deal(r, h, 3, true)))
                throw new Exception("Rerolls lost alignment");
            Deal(r, h, 3);
        }
    }
    Console.WriteLine("Paired draft checks passed");
}

// Usage: LoadTest <Chaoslock.dll>
// Deadworks loads plugins from a byte stream (so Assembly.Location is empty) and calls OnLoad.
// Outside the game there is no timer system, so OnLoad is expected to get as far as its first
// Timer call and stop there. Anything thrown before that point fails the test; a native call
// made at load time crashes the process, which fails it too.

var asm = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(File.ReadAllBytes(args[0])));
var botType = asm.GetType("Chaoslock.MatchBotSettings", true)!;
var seats = botType.GetMethod("Plan", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
var botLevel = botType.GetProperty("Level", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
foreach (var (street, roomCap, amber, sapphire, occupied, wantedA, wantedB, expectedA, expectedB) in new[] {
    (false, 12, 1, 0, 1, 0, 0, 0, 0),
    (false, 12, 2, 1, 3, 6, 6, 4, 5),
    (true, 12, 1, 2, 3, 6, 6, 3, 2),
    (false, 5, 2, 0, 3, 3, 3, 0, 2),
    (true, 8, 3, 3, 8, 4, 4, 0, 0),
    (false, 8, 1, 0, 1, -1, 4, 0, 4),
}) {
    var cfg = System.Text.Json.JsonSerializer.Deserialize(
        System.Text.Json.JsonSerializer.Serialize(new { Amber = wantedA, Sapphire = wantedB, MaxPlayers = roomCap, Difficulty = "hard" }), botType)!;
    if (!Equals(seats.Invoke(cfg, new object[] { street, amber, sapphire, occupied }), (expectedA, expectedB))
        || !Equals(botLevel.GetValue(cfg), BotDifficulty.Hard))
        throw new InvalidOperationException("Match bot allocation did not preserve player seats or difficulty");
}
Console.WriteLine("Match bot seat and difficulty checks passed");
// Use the shipped implementation, including the path that preserves unchanged cards.
// Use every possible quality roll. Only the third native hand in round one can
// upgrade to T4, and the common branch must demote even an unflagged T4.
var chanceType = asm.GetType("Chaoslock.BrawlChances")!;
var targetMethod = chanceType.GetMethod("Target", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
var oddsType = targetMethod.GetParameters()[0].ParameterType;
var testOdds = Activator.CreateInstance(oddsType, new object?[] { 10, 5, null, null, null })!;
foreach (int normal in new[] { 1, 2, 3, 4 }) {
    for (int roll = 0; roll < 100; roll++) {
        int result = (int)targetMethod.Invoke(null, new object[] { testOdds, normal, 4, false, roll })!;
        if (result != (roll < 5 ? 5 : roll < 15 ? Math.Min(normal + 1, 4) : normal))
            throw new InvalidOperationException("Draft odds escaped the configured hand tier");
    }
}
var choose = asm.GetType("Chaoslock.BrawlChances")!.GetMethod("Choose",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
    .CreateDelegate<Func<uint, List<(uint, int)>, Random, uint>>();
var bonusCount = asm.GetType("Chaoslock.BrawlChances")!.GetMethod("BonusCount",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
    .CreateDelegate<Func<int, int, int, int>>();
foreach (var (one, two) in new[] { (0, 0), (100, 0), (0, 100), (21, 44), (75, 25) }) {
    int[] histogram = new int[3];
    for (int roll = 0; roll < 100; roll++) histogram[bonusCount(one, two, roll)]++;
    if (!histogram.SequenceEqual(new[] { 100 - one - two, one, two }))
        throw new Exception("Bonus item distribution mismatch");
}
Console.WriteLine("Bonus distribution checks passed");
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
// Old default pools gain the two missing entries, while a hand-edited pool stays intact.
var legendConfig = (IConfig)Activator.CreateInstance(configProp.PropertyType)!;
var legendPool = configProp.PropertyType.GetProperty("LegendaryItems")!;
var legendCount = configProp.PropertyType.GetProperty("WholeMatchLegendaryCount")!;
var oldPool = (Dictionary<string, string>)legendPool.GetValue(legendConfig)!;
oldPool.Remove("upgrade_shivas_bracelet");
oldPool.Remove("upgrade_patrons_blessing");
legendCount.SetValue(legendConfig, 100);
legendConfig.Validate();
var migratedPool = (Dictionary<string, string>)legendPool.GetValue(legendConfig)!;
if (migratedPool.Count != 17 || (int)legendCount.GetValue(legendConfig)! != 17)
    throw new InvalidOperationException("Expected all 17 default legendaries and a bounded count");
migratedPool.Remove("upgrade_icarus_wings");
migratedPool.Remove("upgrade_infinite_rounds");
legendCount.SetValue(legendConfig, 0);
legendConfig.Validate();
if (((Dictionary<string, string>)legendPool.GetValue(legendConfig)!).Count != 15 || (int)legendCount.GetValue(legendConfig)! != 1)
    throw new InvalidOperationException("Custom legend pool must survive validation");
// Exercise the actual grant loop without game entities. Reserve fixed gifts per team.
legendCount.SetValue(legendConfig, 3);
configProp.PropertyType.GetProperty("WholeMatchLegendaryEnhanced")!.SetValue(legendConfig, true);
var itemGrants = (System.Collections.IList)configProp.PropertyType.GetProperty("ItemEffects")!.GetValue(legendConfig)!;
var itemGrantType = asm.GetType("Chaoslock.ItemEffect", true)!;
foreach (var (id, side, give) in new[] { ("fixed", 0, true), ("amber", 2, true), ("effect", 0, false) }) {
    var entry = Activator.CreateInstance(itemGrantType)!;
    itemGrantType.GetProperty("Item")!.SetValue(entry, id);
    itemGrantType.GetProperty("Give")!.SetValue(entry, give);
    itemGrantType.GetProperty("Team")!.SetValue(entry, side);
    itemGrants.Add(entry);
}
var legendType = asm.GetType("Chaoslock.Events.LegendaryItemEvent", true)!;
var legendEvent = Activator.CreateInstance(legendType, legendConfig)!;
void CheckDraw(int side, bool whole, string[] expected) {
    legendType.GetProperty("WholeMatch")!.SetValue(legendEvent, whole);
    var received = new List<string>();
    Func<string, bool, string?> grant = (id, enhanced) => {
        if (enhanced != whole) throw new InvalidOperationException("Legendary event version leak");
        return id == "owned" ? null : id;
    };
    var candidates = new[] { "fixed", "amber", "owned", "effect", "a", "a", "b", "c" };
    var names = (List<string>)legendType.GetMethod("Draw", System.Reflection.BindingFlags.NonPublic |
        System.Reflection.BindingFlags.Instance)!.Invoke(legendEvent, new object[] { side, candidates, received, grant })!;
    if (!received.SequenceEqual(expected) || !names.SequenceEqual(expected))
        throw new InvalidOperationException("Incorrect grant or cleanup list: " + string.Join(",", received));
}
CheckDraw(2, true, ["effect", "a", "b"]);
CheckDraw(3, true, ["amber", "effect", "a"]);
CheckDraw(2, false, ["effect"]);
Console.WriteLine("Legendary grant checks passed");
// Exercise the shipped resolver with no players. Silver is the only possible random base.
var kitConfig = (IConfig)Activator.CreateInstance(configProp.PropertyType)!;
kitConfig.Validate();
var cached = (HashSet<string>)type.GetProperty("PrecachedHeroes")!.GetValue(null)!;
var copyType = asm.GetType("Chaoslock.Events.HeroCopyEvent", true)!;
var capProperty = kitConfig.GetType().GetProperty("HeroCopyCooldowns")!;
capProperty.SetValue(kitConfig, new float[] { -1, 0.02f, 3.5f, 700 });
kitConfig.Validate();
string?[] ResolveCopy(bool wholeMatch) {
    var copy = Activator.CreateInstance(copyType, kitConfig, "hero_copy", null, null, false)!;
    copyType.GetProperty("WholeMatch")!.SetValue(copy, wholeMatch);
    copyType.GetMethod("Start")!.Invoke(copy, new object[] { Array.Empty<CCitadelPlayerPawn>() });
    var limits = (float[])copyType.GetField("_caps", System.Reflection.BindingFlags.NonPublic |
        System.Reflection.BindingFlags.Instance)!.GetValue(copy)!;
    if (!limits.SequenceEqual(wholeMatch ? new float[] { 0, 0.1f, 3.5f, 600 } : new float[4]) ||
        (bool)copyType.GetProperty("WantsFrameTick")!.GetValue(copy)! != wholeMatch)
        throw new InvalidOperationException("Shared kit caps must include the ultimate and stay out of timed events");
    return (string?[])copyType.GetField("_abilities", System.Reflection.BindingFlags.NonPublic |
        System.Reflection.BindingFlags.Instance)!.GetValue(copy)!;
}
cached.Add("hero_werewolf");
if (ResolveCopy(true).Any(string.IsNullOrEmpty)) throw new InvalidOperationException("Empty preset must still roll a full kit");
cached.Add("hero_bebop");
var overrides = (List<string>)kitConfig.GetType().GetProperty("HeroCopySlots")!.GetValue(kitConfig)!;
overrides[2] = "hero_bebop";
if (!ResolveCopy(true).SequenceEqual(new string?[] { null, null, "citadel_ability_hook", null }))
    throw new InvalidOperationException("A hook override must preserve slots 1, 2 and 4");
if (ResolveCopy(false).Any(string.IsNullOrEmpty)) throw new InvalidOperationException("Timed copies must still roll a full kit");
kitConfig.GetType().GetProperty("HeroCopyHero")!.SetValue(kitConfig, "hero_werewolf");
var fixedMix = ResolveCopy(true);
if (fixedMix.Any(string.IsNullOrEmpty) || fixedMix[2] != "citadel_ability_hook")
    throw new InvalidOperationException("Explicit base hero was not preserved");
// Exercise both timers without constructing an engine pawn.
var capEvent = Activator.CreateInstance(copyType, kitConfig, "hero_copy", null, null, false)!;
var applyCap = copyType.GetMethod("Fix", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
float observedEnd = 0;
Action<float> recordEnd = value => observedEnd = value;
foreach (bool charge in new[] { false, true }) {
    observedEnd = 0;
    applyCap.Invoke(capEvent, new object[] { 7u, charge, 10f, 130f, 15f, 11f, recordEnd });
    if (observedEnd != 25) throw new InvalidOperationException("Expected 15 seconds from cast start");
    observedEnd = 0;
    applyCap.Invoke(capEvent, new object[] { 7u, charge, 10f, 12f, 15f, 11f, recordEnd });
    if (observedEnd != 0) throw new InvalidOperationException("An existing shorter timer must not be extended");
}
cached.Clear();
kitConfig.GetType().GetProperty("HeroCopyHero")!.SetValue(kitConfig, "");
kitConfig.GetType().GetProperty("HeroCopyCooldownSeconds")!.SetValue(kitConfig, 2f);
capProperty.SetValue(kitConfig, Array.Empty<float>());
kitConfig.Validate();
if (!((float[])capProperty.GetValue(kitConfig)!).SequenceEqual(new float[] { 0, 0, 2, 0 }))
    throw new InvalidOperationException("Legacy cooldown must affect the copied hook only");
if (config.GetType().GetProperty("WarmupSeconds")?.GetValue(config) is not 25)
    throw new InvalidOperationException("Expected a 25-second formal warmup");
foreach (string key in new[] { "FirstEventDelaySeconds", "IntervalSeconds" })
    if (config.GetType().GetProperty(key)?.GetValue(config) is not 30)
        throw new InvalidOperationException($"Unexpected default for {key}");
// Exercise the same plan used by OnPrecacheResources without calling the native loader.
var planHeroes = type.GetMethod("PlanHeroes", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
var mayRun = type.GetMethod("MayRun", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
object Mode(string json) {
    var result = (IConfig)System.Text.Json.JsonSerializer.Deserialize(json, configProp.PropertyType)!;
    result.Validate();
    return result;
}
HashSet<string> Plan(object settings, bool lobby = false, params string[] picks) =>
    (HashSet<string>)planHeroes.Invoke(null, new object[] { settings, picks, lobby })!;
void ExpectHeroes(object settings, params string[] expected) {
    var heroes = Plan(settings);
    if (!heroes.SetEquals(expected)) throw new InvalidOperationException($"Expected [{string.Join(",", expected)}], got [{string.Join(",", heroes)}]");
}
foreach (string brawl in new[] { "null", "{}" }) {
    var off = Mode($$"""{"StreetBrawl":{{brawl}},"AutoStart":false,"BonusOnBossKill":false,"HeroCopyHero":"hero_lash","HeroCopySlots":["hero_bebop"]}""");
    ExpectHeroes(off);
    if ((bool)mayRun.Invoke(null, new object[] { off, "rift_troopers" })!)
        throw new InvalidOperationException("Disabled rift particles must not be precached");
    if (!Plan(off, false, "hero_haze", "hero_haze").SetEquals(["hero_haze"]))
        throw new InvalidOperationException("Player picks must be preserved and deduplicated");
}
if (Plan(config, true).Count != 0) throw new InvalidOperationException("Lobby preloaded combat resources");
if (Plan(config).Count != 10) throw new InvalidOperationException("Default event pool lost resources");
var enabled = Mode("""{"AutoStart":false,"BonusOnBossKill":true,"HeroCopyPrecacheCount":0,"Events":{"werewolf":{"Weight":0},"hotel":{"Enabled":false},"goo_ball":{"Weight":1},"hero_copy":{"Enabled":false},"plants_zombies":{"Enabled":false},"lash_kit":{"Enabled":false}}}""");
ExpectHeroes(enabled, "hero_viscous");
ExpectHeroes(Mode("""{"AutoStart":true,"BonusOnBossKill":false,"Rules":["hero_copy"],"HeroCopySlots":["","","hero_bebop",""],"Events":{"hero_copy":{"Enabled":false}}}"""), "hero_bebop");
ExpectHeroes(Mode("""{"AutoStart":false,"BonusOnBossKill":false,"Rules":["hero_copy"],"HeroCopyHero":"hero_werewolf","HeroCopySlots":["","","hero_bebop",""]}"""), "hero_bebop", "hero_werewolf");
ExpectHeroes(Mode("""{"Rules":["plants_zombies"],"TeamKits":[{"Slots":["hero_bebop"]},{"Slots":["hero_lash"]}]}"""), "hero_bebop", "hero_lash");
ExpectHeroes(Mode("""{"Rules":["plants_zombies"]}"""), "hero_necro", "hero_forge");
ExpectHeroes(Mode("""{"Rules":["ability_shuffle"]}"""));
ExpectHeroes(Mode("""{"Rules":["ability_shuffle"],"ShuffleExtraUltimates":["ability_werewolf_transformation"],"ShuffleExtraAbilities":["citadel_ability_hook"]}"""), "hero_werewolf", "hero_bebop");
if (Plan(Mode("""{"Rules":["hero_copy"],"HeroCopyPrecacheCount":3}""")).Count != 3)
    throw new InvalidOperationException("Random whole-match kit did not honor the configured pool size");
var reserved = Mode("""{"Rules":["shrink"],"FirstEventDelaySeconds":1}""");
var eligible = type.GetMethod("RandomEligible", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
foreach (var id in new[] { "shrink", "giants_tiny", "hotel" }) {
    if ((bool)eligible.Invoke(null, [reserved, id])! != (id == "hotel"))
        throw new InvalidOperationException($"Unexpected first roll candidate {id}");
}
Console.WriteLine("Event resource plan checks passed");
var limitHands = asm.GetType("Chaoslock.StreetBrawlDraft")!.GetMethod("LimitHands",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.CreateDelegate<Func<int, bool, bool, bool>>();
if (!limitHands(0, false, false) || limitHands(0, false, true) ||
    limitHands(1, false, false) || limitHands(0, true, false))
    throw new InvalidOperationException("Fixed hand limit would overwrite the native Christmas queue or rerolls");
var pollDraft = asm.GetType("Chaoslock.StreetBrawlDraft")!.GetMethod("PollDraft",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.CreateDelegate<DraftPoll>();
foreach (var (combat, pending, expected) in new[] { (false, false, 64), (true, true, 64), (true, false, 4) }) {
    float nextPoll = 0;
    int scans = 0;
    for (int frame = 0; frame < 64; frame++)
        if (pollDraft(combat, pending, frame / 64f, ref nextPoll)) scans++;
    if (scans != expected) throw new InvalidOperationException($"Expected {expected} draft scans, got {scans}");
    if (!pollDraft(false, false, 0.99f, ref nextPoll) || !pollDraft(true, true, 0.99f, ref nextPoll))
        throw new InvalidOperationException("Idle throttling delayed active picks");
}
Console.WriteLine("Draft polling checks passed");
// A changed capture flag, link or list length must invalidate the compact zipline snapshot.
var sameNodes = type.GetMethod("SameNodes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
    .CreateDelegate<Func<List<int[]>?, List<int[]>, bool>>();
List<int[]> originalNodes = [[17, 25, 36, 2, 1, 1, 0, 18], [18, 33, 42, 3, 1, 1, 0, 17]];
var copiedNodes = originalNodes.Select(n => n.ToArray()).ToList();
if (sameNodes(null, copiedNodes) || !sameNodes(originalNodes, copiedNodes) ||
    sameNodes(originalNodes, [copiedNodes[0]]))
    throw new InvalidOperationException("Incorrect zipline snapshot comparison");
foreach (int field in new[] { 3, 4, 5, 7 }) {
    copiedNodes[1][field]++;
    if (sameNodes(originalNodes, copiedNodes)) throw new InvalidOperationException($"Missed zipline field {field}");
    copiedNodes[1][field]--;
}

// Opening twice must not restart the cold scan. Closing or changing map discards it
// before any further native reads. This test runs without a game or an active timer.
const System.Reflection.BindingFlags mapFlags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
void WatchMap(string value) => type.GetMethod("CmdMap")!.Invoke(plugin, [null, new[] { value }]);
object? PendingMap() => type.GetField("_openingMap", mapFlags)!.GetValue(plugin);
WatchMap("0");
WatchMap("1");
var pendingMap = PendingMap() ?? throw new InvalidOperationException("No initial map snapshot");
WatchMap("1");
if (!ReferenceEquals(pendingMap, PendingMap())) throw new InvalidOperationException("Subscription restarted first snapshot");
type.GetMethod("ResetMapEntities", mapFlags)!.Invoke(plugin, null);
if (PendingMap() == null || ReferenceEquals(pendingMap, PendingMap()))
    throw new InvalidOperationException("Snapshot survived a map change");
WatchMap("0");
if (PendingMap() != null) throw new InvalidOperationException("Hidden map kept collecting");
Console.WriteLine("Map subscription and zipline checks passed");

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
// Idle timers must not touch native game state. An uninitialized server API
// makes a useful tripwire for accidental player, clock or entity reads here.
foreach (var method in new[] { "StopCycle", "RunSchedule", "TickActive", "FrameTickActive" })
    type.GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(plugin, null);

// Listing registrations and tearing down an unused event cycle must not instantiate any event.
var registry = (System.Collections.IDictionary)type.GetField("_events",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(plugin)!;
if (registry.Count != 22) throw new InvalidOperationException("Unexpected event registry");
foreach (System.Collections.DictionaryEntry registration in registry) {
    var lazy = registration.Value!;
    if ((bool)lazy.GetType().GetProperty("IsValueCreated")!.GetValue(lazy)!)
        throw new InvalidOperationException($"Unrequested event {registration.Key} was created at load time");
    var instance = lazy.GetType().GetProperty("Value")!.GetValue(lazy)!;
    if (!registration.Key.Equals(instance.GetType().GetProperty("Id")!.GetValue(instance)))
        throw new InvalidOperationException($"Misregistered {registration.Key}");
    var settings = instance.GetType().GetProperty("Settings")!;
    if (!ReferenceEquals(settings.GetValue(instance), settings.GetValue(instance)))
        throw new InvalidOperationException("Repeated settings reads must reuse the same entry");
}
Console.WriteLine("Lazy event registry checks passed");
return 0;

delegate bool DraftPoll(bool combat, bool pending, float now, ref float nextPoll);
