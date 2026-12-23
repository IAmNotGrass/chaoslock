using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock.Events;

// Effects belong to their cast, not the event's 30-second selection window.
// Never reapply a dispelled effect or resurrect a cancelled channel.
internal sealed class UnlimitedEffects {
	private static readonly SchemaAccessor<float> Duration = new("CBaseModifier"u8, "m_flDuration"u8);
	private static readonly SchemaAccessor<uint> Source = new("CBaseModifier"u8, "m_hAbility"u8);
	private static readonly SchemaAccessor<int> Serial = new("CBaseModifier"u8, "m_nSerialNumber"u8);
	private static readonly SchemaAccessor<float> ChannelStart = new("CCitadelBaseAbility"u8, "m_flChannelStartTime"u8);
	private readonly record struct Effect(uint Owner, string Name, int Serial);
	private readonly HashSet<(uint Owner, string Name)> _pending = new();
	private readonly HashSet<Effect> _live = new();
	private readonly Dictionary<uint, (CCitadelPlayerPawn Caster, CCitadelBaseAbility Ability, float LoopStart)> _channels = new();
	private readonly Dictionary<Effect, uint> _timed = new();
	private readonly Dictionary<uint, float> _towers = new();
	private readonly Dictionary<(uint Owner, string Name), Effect> _structures = new();
	private static readonly SchemaAccessor<float> TowerSpawn = new("CNPC_ShieldedSentry"u8, "m_flSpawnTime"u8);
	private static readonly SchemaAccessor<float> TowerLife = new("CNPC_ShieldedSentry"u8, "m_flLifeTime"u8);
	private static readonly SchemaAccessor<float> DomeEnd = new("CCitadel_Ability_IceDome"u8, "m_flDomeEndTime"u8);
	private static readonly SchemaAccessor<float> FormEnd = new("CCitadel_Ability_InfinitySlash"u8, "m_flBuffEndTime"u8);
	private float _pruneAt;

	// A later cast can come after the event or after a cooldown reset. Remove
	// the previous placement only when the new one is actually being created.
	internal void ReplaceStructure(AddModifierEvent args) {
		if (_structures.Count == 0 || args.ModifierVData?.Name is not { } name ||
			name is not (UnlimitedPolicy.Wall or UnlimitedPolicy.Dome) ||
			args.ModifierProperty.Owner is not { IsValid: true } owner) return;
		if (!_structures.Remove((owner.EntityHandle, name), out var old)) return;
		_live.Remove(old);
		_timed.Remove(old);
		Find(old, true);
	}

	internal void OnAdd(AddModifierEvent args) {
		if (args.ModifierVData?.Name is not { } name || args.ModifierParams is not { } parameters ||
			args.ModifierProperty.Owner is not { IsValid: true } owner ||
			!UnlimitedPolicy.Extend(name, owner.DesignerName)) return;
		if (name == UnlimitedPolicy.HighAlert) {
			// Replace only this shield. Other sources of barrier must survive a recast.
			var old = owner.ModifierProp?.Modifiers.FirstOrDefault(m => m.SubclassVData?.Name == name);
			if (old != null) owner.RemoveModifier(old);
		}
		if (name != UnlimitedPolicy.Tower) parameters.SetFloat("duration", -1f);
		_pending.Add((owner.EntityHandle, name));
	}

	// The hook runs before the modifier exists. Resolve it on the next tick.
	private void Capture() {
		foreach (var (handle, name) in _pending) {
			if (CBaseEntity.FromHandle(handle) is not { IsValid: true, ModifierProp: { } prop } owner) continue;
			foreach (var mod in prop.Modifiers) {
				if (mod.SubclassVData?.Name != name || Duration.Get(mod.Handle) >= 0f) continue;
				var key = new Effect(handle, name, Serial.Get(mod.Handle));
				if (name == UnlimitedPolicy.Tower) {
					_towers.TryAdd(handle, TowerLife.Get(owner.Handle));
					RefreshTower(owner, GlobalVars.CurTime);
					continue;
				}
				_live.Add(key);
				if (name is UnlimitedPolicy.Wall or UnlimitedPolicy.Dome)
					_structures[(handle, name)] = key;
				if (name is UnlimitedPolicy.Flurry or UnlimitedPolicy.Dome or UnlimitedPolicy.ShadowForm)
					_timed[key] = Source.Get(mod.Handle);
			}
		}
		_pending.Clear();
	}

	// Only move the expiry. Health, deployment and destruction remain native.
	private static void RefreshTower(CBaseEntity tower, float now) {
		float age = Math.Max(0, now - TowerSpawn.Get(tower.Handle));
		if (TowerLife.Get(tower.Handle) < age + 60f) TowerLife.Set(tower.Handle, age + 3600f);
	}

	private static bool Find(Effect key, bool remove) {
		if (CBaseEntity.FromHandle(key.Owner) is not { IsValid: true } owner) return false;
		var mod = owner.ModifierProp?.Modifiers.FirstOrDefault(m =>
			Serial.Get(m.Handle) == key.Serial && m.SubclassVData?.Name == key.Name && Duration.Get(m.Handle) < 0f);
		if (mod == null) return false;
		if (remove) owner.RemoveModifier(mod);
		return true;
	}

	private static CCitadelBaseAbility? TimedAbility(Effect key, uint source) {
		var caster = CBaseEntity.FromHandle(key.Owner)?.As<CCitadelPlayerPawn>();
		var ability = caster?.AbilityComponent.FindAbilityByName(key.Name switch {
			UnlimitedPolicy.Flurry => "ability_bullet_flurry",
			UnlimitedPolicy.Dome => "ability_ice_dome",
			_ => "citadel_ability_infinity_slash"
		});
		return ability is { IsValid: true } && ability.EntityHandle == source ? ability : null;
	}

	internal bool HasWork => _pending.Count != 0 || _live.Count != 0 || _channels.Count != 0 || _timed.Count != 0 || _towers.Count != 0;

	internal void Tick() {
		if (_pending.Count != 0) Capture();
		if (_live.Count == 0 && _channels.Count == 0 && _timed.Count == 0 && _towers.Count == 0) return;
		float now = GlobalVars.CurTime;
		foreach (var (id, pair) in _channels) {
			var ability = pair.Ability;
			if (!pair.Caster.IsValid || !pair.Caster.IsAlive || !ability.IsValid || !ability.IsChanneling) {
				_channels.Remove(id);
				continue;
			}
			float start = ChannelStart.Get(ability.Handle);
			float next = UnlimitedPolicy.ExtendChannel(start, now, pair.LoopStart);
			if (next != start) ChannelStart.Set(ability.Handle, next);
		}
		foreach (var (key, handle) in _timed) {
			var ability = TimedAbility(key, handle);
			if (ability == null || !Find(key, false)) {
				_timed.Remove(key);
				continue;
			}
			// Keep the live clock ahead without restarting the cast. Never touch
			// an ended timer, or the game would be unable to cancel the effect.
			if (key.Name == UnlimitedPolicy.Flurry) {
				var end = SchemaObject.At<Schema.CCitadel_Ability_BulletFlurry>(ability.Handle).m_flFlurryEndTime;
				if (end.m_flTime > now && end.m_flTime < now + 1) end.m_flTime = now + 5;
			} else {
				var field = key.Name == UnlimitedPolicy.Dome ? DomeEnd : FormEnd;
				float end = field.Get(ability.Handle);
				if (end > now && end < now + 1) field.Set(ability.Handle, now + 5);
			}
		}
		if (now < _pruneAt) return;
		_pruneAt = now + 5;
		_live.RemoveWhere(key => !Find(key, false));
		foreach (var (id, effect) in _structures)
			if (!_live.Contains(effect)) _structures.Remove(id);
		foreach (uint id in _towers.Keys) {
			if (CBaseEntity.FromHandle(id) is { IsValid: true, IsAlive: true } tower) RefreshTower(tower, now);
			else _towers.Remove(id);
		}
	}

	internal void MaintainChannel(CCitadelPlayerPawn caster, CCitadelBaseAbility ability) {
		if (!_channels.ContainsKey(ability.EntityHandle))
			_channels.Add(ability.EntityHandle, (caster, ability, UnlimitedPolicy.ChannelLoopStart(ability.AbilityName)));
	}

	internal void EndWindow() {
		Capture();
		foreach (var key in _live.Where(k => UnlimitedPolicy.EndsWithEvent(k.Name)).ToArray()) {
			if (key.Name == UnlimitedPolicy.ShadowForm && _timed.TryGetValue(key, out var source) &&
				TimedAbility(key, source) is { } ability && Find(key, false))
				FormEnd.Set(ability.Handle, GlobalVars.CurTime);
			_timed.Remove(key);
			_live.Remove(key);
			Find(key, true);
		}
	}

	internal void Reset() {
		Capture();
		foreach (var (id, lifetime) in _towers)
			if (CBaseEntity.FromHandle(id) is { IsValid: true } tower) TowerLife.Set(tower.Handle, lifetime);
		foreach (var key in _live) Find(key, true);
		_live.Clear();
		_timed.Clear();
		_towers.Clear();
		_structures.Clear();
		_channels.Clear();
		_pruneAt = 0;
	}
}
