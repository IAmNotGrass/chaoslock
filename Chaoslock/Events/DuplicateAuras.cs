using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock.Events;

internal static class DuplicateAuras {
	private const string Heroic = "upgrade_dps_aura";
	private const string Hunter = "upgrade_bullet_armor_reduction_aura";
	private const string HeroicProvider = Heroic + "/heroic_armor_aura";
	private const string HunterProvider = Hunter + "/modifier_bullet_armor_reduction_aura";
	private readonly record struct Effect(uint Target, uint Item, string Name);
	private static readonly HashSet<uint> Holders = new();
	private static readonly Dictionary<Effect, nint> Added = new();
	private static readonly SchemaAccessor<uint> Source = new("CBaseModifier"u8, "m_hAbility"u8);
	private static float _nextUpdate;

	public static bool IsAura(string name) => name is Heroic or Hunter;
	public static void Track(CCitadelPlayerPawn pawn, bool duplicates) {
		if (duplicates) Holders.Add(pawn.EntityHandle);
		else Holders.Remove(pawn.EntityHandle);
	}

	internal static bool HasWork => Holders.Count != 0 || Added.Count != 0;

	public static void Update() {
		if (Holders.Count == 0 && Added.Count == 0) return;
		float now = GlobalVars.CurTime;
		if (now < _nextUpdate && _nextUpdate - now < 0.1f) return;
		_nextUpdate = now + 0.1f;
		var wanted = new HashSet<Effect>();
		foreach (uint holder in Holders.ToArray()) {
			var pawn = CBaseEntity.FromHandle<CCitadelPlayerPawn>(holder);
			if (pawn == null) { Holders.Remove(holder); continue; }
			if (!pawn.IsAlive) continue;
			var items = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && IsAura(a.AbilityName)).ToDictionary(a => a.EntityHandle);
			var providers = (pawn.ModifierProp?.Modifiers ?? []).Where(m => m.SubclassVData?.Name is HeroicProvider or HunterProvider)
				.GroupBy(m => m.SubclassVData!.Name);
			foreach (var group in providers) {
				var sources = group.Select(m => Source.Get(m.Handle)).ToHashSet();
				if (sources.Count < 2) continue;
				foreach (var provider in group) {
					if (!items.TryGetValue(Source.Get(provider.Handle), out var item)) continue;
					var data = SchemaObject.At<Schema.CModifierVData_BaseAura>(provider.SubclassVData!.Handle).m_modifierProvidedByAura;
					if (data == null) continue;
					foreach (var unit in SchemaObject.At<Schema.CBaseModifierAura>(provider.Handle).m_hAuraUnits) {
						if (unit != null && CBaseEntity.FromHandle(unit.EntityHandle) is { } target)
							EnsureRecipient(pawn, target, item, data, sources, wanted, group.Key == HunterProvider);
					}
				}
			}
		}
		foreach (var effect in Added.Keys.Except(wanted).ToArray()) Remove(effect);
	}

	private static void EnsureRecipient(CCitadelPlayerPawn pawn, CBaseEntity target, CCitadelBaseAbility item,
		Schema.CModifierVData data, HashSet<uint> sources, HashSet<Effect> wanted, bool hunter) {
		var key = new Effect(target.EntityHandle, item.EntityHandle, data.EntryName);
		var children = (target.ModifierProp?.Modifiers ?? []).Where(m => m.SubclassVData?.Name == key.Name).ToArray();
		// Follow the engine's chosen caster when multiple players bring the same aura.
		var native = children.FirstOrDefault(m => {
			uint source = Source.Get(m.Handle);
			return sources.Contains(source) && Added.GetValueOrDefault(key with { Item = source }) != m.Handle;
		});
		if (native == null) return;
		var current = children.FirstOrDefault(m => Source.Get(m.Handle) == key.Item);
		if (current == null) {
			current = DuplicateItemPassives.WithCopies([data], () => target.AddModifier(key.Name, caster: pawn, ability: item));
			if (current == null || children.Any(m => m.Handle == current.Handle)) return;
			Added[key] = current.Handle;
		}
		if (Added.GetValueOrDefault(key) != current.Handle) return;
		wanted.Add(key);
		if (hunter) {
			// The native recipient consults this provider when recalculating its isolation bonus.
			var recipient = SchemaObject.At<Schema.CCitadel_Modifier_HunterAuraTarget>(current.Handle);
			var original = SchemaObject.At<Schema.CCitadel_Modifier_HunterAuraTarget>(native.Handle);
			var link = SchemaObject.At<Schema.CModifierHandleBase>(recipient.m_AuraModifierHandle.Address);
			ulong provider = SchemaObject.At<Schema.CModifierHandleBase>(original.m_AuraModifierHandle.Address).m_hStableHandle;
			if (link.m_hStableHandle != provider) link.m_hStableHandle = provider;
			if (recipient.m_flDebuffScale != original.m_flDebuffScale) recipient.m_flDebuffScale = original.m_flDebuffScale;
		}
	}

	private static void Remove(Effect key) {
		nint handle = Added[key];
		Added.Remove(key);
		var target = CBaseEntity.FromHandle(key.Target);
		var mod = target?.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == handle &&
			Source.Get(m.Handle) == key.Item && m.SubclassVData?.Name == key.Name);
		if (mod != null) target!.RemoveModifier(mod);
	}

	internal static void ResetMap() {
		Added.Clear();
		Holders.Clear();
		_nextUpdate = 0;
	}

	public static void Unload() {
		foreach (var effect in Added.Keys.ToArray()) Remove(effect);
		ResetMap();
	}
}
