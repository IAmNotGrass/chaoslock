using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Everyone plays with one hero's four abilities for the event, possibly a hero nobody picked.
/// Points spent stay with the slot, both ways, like the ability shuffle.
/// </summary>
/// <remarks>
/// A hero nobody plays only works if its resources were precached for the map, so the candidates
/// are the heroes in the match plus a few picked at random and precached at map start
/// (<see cref="ChaosConfig.HeroCopyPrecacheCount"/>).
///
/// With a fixed hero (lash_kit: everyone is Lash) the hero is always that one, always precached,
/// and abilities 1-3 can get a fixed cooldown for everyone, that hero's players included.
///
/// hero_copy's slots can each come from another hero (<see cref="ChaosConfig.HeroCopySlots"/>):
/// that hero's ability in the same slot, when the hero is precached or in the match.
/// </remarks>
public sealed class HeroCopyEvent : ChaosEvent {
	public HeroCopyEvent(ChaosConfig config, string id = "hero_copy", string? fixedHero = null, Func<ChaosConfig, float>? normalCooldown = null, bool maxLevel = false) : base(config) {
		_id = id;
		_fixedHero = fixedHero;
		_normalCooldown = normalCooldown;
		_maxLevel = maxLevel;
	}

	private readonly string _id;
	private readonly string? _fixedHero;
	// Every ability fully upgraded for the event, that hero's own players included; everyone's
	// levels go back exactly as they were.
	private readonly bool _maxLevel;
	private readonly Func<ChaosConfig, float>? _normalCooldown;

	private float[] _caps = [];
	private bool _hasCooldowns;

	public override string Id => _id;

	private static readonly Random _rng = new();

	private sealed class Kit {
		public required string?[] Original;
		public required int[] OriginalBits;
		public required Stacks.Snapshot?[] OriginalStacks;
		public required uint Pawn;
	}

	private readonly Dictionary<int, Kit> _kits = new();
	private string?[] _abilities = [];

	// One hero's name, or the heroes the mixed kit comes from.
	public override string? AnnounceDetail => _abilities.Length == 0 ? null
		: string.Join(" + ", _abilities.OfType<string>().Select(a => HeroKits.All.First(k => k.Value.Abilities.Contains(a)).Key).Distinct().Select(HeroDisplay));

	public override bool CanStart() => Candidates(Players.GetAllPawns().ToList()).Count > 0;

	private List<string> Candidates(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		var inMatch = pawns.Select(HeroName).OfType<string>().ToList();
		// lash_kit's hero is built in; hero_copy's can be set (HeroCopyHero), else it's random.
		var fixedHero = _fixedHero ?? (HeroKits.All.ContainsKey(Config.HeroCopyHero) ? Config.HeroCopyHero : null);
		if (fixedHero != null)
			return Chaoslock.PrecachedHeroes.Contains(fixedHero) || inMatch.Contains(fixedHero) ? [fixedHero] : [];
		return Chaoslock.PrecachedHeroes.Concat(inMatch).Distinct()
			.Where(h => HeroKits.All.ContainsKey(h) && !Config.KitSwapExcludedHeroes.Contains(h)).ToList();
	}

	internal static bool KeepOriginals(ChaosConfig config, bool wholeMatch) =>
		wholeMatch && string.IsNullOrEmpty(config.HeroCopyHero) && config.HeroCopySlots.Any(h => !string.IsNullOrEmpty(h));

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_kits.Clear();
		// An explicit slot in a whole-match rule overrides each player's own kit.
		// Only a blank preset or a timed copy event rolls a random base hero.
		bool keepOriginals = _fixedHero == null && KeepOriginals(Config, WholeMatch);
		string? hero = null;
		_abilities = new string?[4];
		if (!keepOriginals) {
			var candidates = Candidates(pawns);
			if (candidates.Count == 0) throw new InvalidOperationException("No available base hero for " + Id);
			hero = candidates[_rng.Next(candidates.Count)];
			_abilities = (string[])HeroKits.All[hero].Abilities.Clone();
		}
		if (_fixedHero == null) {
			var inMatch = pawns.Select(HeroName).OfType<string>().ToHashSet();
			for (int i = 0; i < 4; i++) {
				var h = Config.HeroCopySlots[i];
				if (h == "" || !HeroKits.All.TryGetValue(h, out var kit)) continue;
				if (Chaoslock.PrecachedHeroes.Contains(h) || inMatch.Contains(h)) _abilities[i] = kit.Abilities[i];
				else Console.WriteLine($"[Chaos] {Id}: slot {i + 1} unchanged, {h} isn't loaded on this map");
			}
		}
		// Timed events never inherit the editor's caps. Lash retains its three-slot preset.
		float normal = _normalCooldown?.Invoke(Config) ?? 0;
		_caps = WholeMatch && _fixedHero == null ? Config.HeroCopyCooldowns : [normal, normal, normal, 0];
		_hasCooldowns = _caps.Any(v => v > 0);
		_nextCooldownCheck = 0f;
		_cooldownSet.Clear();
		Console.WriteLine($"[Chaos] {Id}: base={hero ?? "original"} ({string.Join(", ", _abilities.Select(a => a ?? "keep"))})");
		Tick(pawns);
	}

	// Late joiners get the kit too; anyone mid-channel is retried on the next tick.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || (OwnKit(pawn) && !_maxLevel) || Kits.Excluded(pawn, Config)) continue;
			if (_kits.TryGetValue(slot, out var done) && done.Pawn == pawn.EntityHandle) continue;
			if (Kits.Busy(pawn)) continue;
			var (names, bits, stacks) = Kits.Snapshot(pawn);
			for (int i = 0; i < 4; i++)
				if (_abilities[i] == null) names[i] = null; // never touch this slot on apply or restore
			if (names.All(name => name == null)) continue;
			var kit = _kits[slot] = new Kit { Pawn = pawn.EntityHandle, Original = names, OriginalBits = bits, OriginalStacks = stacks };
			// Only the slots they have; the ultimate stays locked if they hadn't unlocked theirs.
			var target = new string?[4];
			for (int i = 0; i < 4; i++) target[i] = kit.Original[i] == null ? null : _abilities[i];
			var given = _maxLevel ? kit.OriginalBits.Select(_ => Kits.FullyUpgraded).ToArray() : kit.OriginalBits;
			Kits.Replace(pawn, target, given, Id);
		}
	}

	// ── per-slot cooldown caps ──

	private static readonly SchemaAccessor<float> _chargeStart = new("CCitadelBaseAbility"u8, "m_flChargeRechargeStart"u8);
	private static readonly SchemaAccessor<float> _chargeEnd = new("CCitadelBaseAbility"u8, "m_flChargeRechargeEnd"u8);
	// timer end last set, per ability entity and timer, so each use is adjusted once
	private readonly Dictionary<(uint, bool), float> _cooldownSet = new();
	private float _nextCooldownCheck;

	internal override bool FrameDue() => _hasCooldowns && GlobalVars.CurTime >= _nextCooldownCheck;
	public override bool WantsFrameTick => _hasCooldowns;

	/// <summary>Cap both cooldown and recharge without extending a shorter timer.</summary>
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (!_hasCooldowns || _abilities.Length == 0) return;
		float now = GlobalVars.CurTime;
		if (now < _nextCooldownCheck) return;
		_nextCooldownCheck = now + 0.1f;
		foreach (var pawn in pawns) {
			// A native owner can already have exactly this kit and require no swap.
			bool applied = _kits.TryGetValue(SlotOf(pawn), out var kit) && kit.Pawn == pawn.EntityHandle;
			if (!applied && (!OwnKit(pawn) || Kits.Excluded(pawn, Config))) continue;
			for (int i = 0; i < 4; i++) {
				float length = _caps[i];
				if (length <= 0) continue;
				if (pawn.AbilityComponent.GetAbilityBySlot(Kits.Slots[i]) is not { IsValid: true } a
					|| (_abilities[i] != null && a.AbilityName != _abilities[i])) continue;
				Fix(a.EntityHandle, false, a.CooldownStart, a.CooldownEnd, length, now, v => a.CooldownEnd = v);
				Fix(a.EntityHandle, true, _chargeStart.Get(a.Handle), _chargeEnd.Get(a.Handle), length, now, v => _chargeEnd.Set(a.Handle, v));
			}
		}
	}

	/// <summary>
	/// A timer already ending sooner is left alone: no_cooldown caps them at 0.1 s, and moving it
	/// back to 0.5 s each time had Lash's grapple charges refilling over and over.
	/// </summary>
	private void Fix(uint entity, bool charge, float start, float end, float length, float now, Action<float> set) {
		if (end <= now || end <= start) return;
		if (_cooldownSet.TryGetValue((entity, charge), out var last) && Math.Abs(last - end) < 0.01f) return;
		float fixedEnd = start + length;
		if (fixedEnd < end) set(fixedEnd);
		_cooldownSet[(entity, charge)] = Math.Min(fixedEnd, end);
	}

	public override void OnPlayerLeft(int slot) => _kits.Remove(slot);

	public override void End() {
		foreach (var (slot, kit) in _kits) {
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid || pawn.EntityHandle != kit.Pawn) continue;
			var bits = _maxLevel ? kit.OriginalBits : Kits.CurrentBits(pawn, kit.OriginalBits);
			Kits.Replace(pawn, kit.Original, bits, Id, kit.OriginalStacks);
		}
		_kits.Clear();
		_abilities = [];
		_hasCooldowns = false;
	}

	/// <summary>Already has exactly the kit being handed out.</summary>
	private bool OwnKit(CCitadelPlayerPawn pawn) =>
		HeroName(pawn) is { } h && HeroKits.All.TryGetValue(h, out var kit) && kit.Abilities.SequenceEqual(_abilities);

	private static string? HeroName(CCitadelPlayerPawn pawn) {
		try {
			return pawn.HeroID.ToHeroName();
		} catch (KeyNotFoundException) {
			return null;
		}
	}

	private static string HeroDisplay(string hero) => HeroKits.All.TryGetValue(hero, out var kit) ? kit.Name : hero;
}
