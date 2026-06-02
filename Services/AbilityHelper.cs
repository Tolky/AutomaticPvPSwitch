using System;
using AutomaticPvPSwitch.Models;
using Il2CppInterop.Runtime;
using ProjectM;
using ProjectM.Shared;
using Stunlock.Core;
using Unity.Entities;

namespace AutomaticPvPSwitch.Services;

public static class AbilityHelper
{
    private const int BAR_TRAVEL = 2;
    private const int BAR_SPELL1 = 5;
    private const int BAR_SPELL2 = 6;
    private const int BAR_ULTIMATE = 7;

    public static PlayerBuild ReadCurrentBuild(EntityManager em, Entity charEntity)
    {
        var build = new PlayerBuild();

        if (!em.HasBuffer<AbilityGroupSlotBuffer>(charEntity))
            return build;

        var buffer = em.GetBuffer<AbilityGroupSlotBuffer>(charEntity);
        int barIdx = 0;

        for (int i = 0; i < buffer.Length; i++)
        {
            var slot = buffer[i];
            if (!slot.ShowOnBar) continue;

            if (barIdx == BAR_TRAVEL || barIdx == BAR_SPELL1 ||
                barIdx == BAR_SPELL2 || barIdx == BAR_ULTIMATE)
            {
                int guid = ReadSlotAbilityPrefab(em, slot);
                switch (barIdx)
                {
                    case BAR_TRAVEL:   build.Travel = guid;   break;
                    case BAR_SPELL1:   build.Spell1 = guid;   break;
                    case BAR_SPELL2:   build.Spell2 = guid;   break;
                    case BAR_ULTIMATE: build.Ultimate = guid;  break;
                }
            }

            barIdx++;
            if (barIdx > BAR_ULTIMATE) break;
        }

        return build;
    }

    public static bool ApplyBuild(EntityManager em, Entity charEntity, PlayerBuild build, ulong platformId)
    {
        if (build == null || build.IsEmpty)
            return false;

        var world = FindServerWorld();
        if (world == null) return false;

        var debugSystem = world.GetExistingSystemManaged<DebugEventsSystem>();
        if (debugSystem == null)
        {
            Plugin.Logger.LogWarning("[AbilityHelper] Could not get DebugEventsSystem");
            return false;
        }
        var bssd = BuffUtility.BuffSpawnerSystemData.Create(debugSystem);

        var pcs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (pcs == null)
        {
            Plugin.Logger.LogWarning("[AbilityHelper] Could not get PrefabCollectionSystem");
            return false;
        }
        var prefabMap = pcs._PrefabLookupMap;

        int modified = 0;
        var current = ReadCurrentBuild(em, charEntity);

        if (build.Spell1 != 0 && build.Spell1 != current.Spell1)
        {
            if (ApplyAbility(em, bssd, prefabMap, charEntity, build.Spell1, true, "Spell1"))
                modified++;
        }
        if (build.Spell2 != 0 && build.Spell2 != current.Spell2)
        {
            if (ApplyAbility(em, bssd, prefabMap, charEntity, build.Spell2, false, "Spell2"))
                modified++;
        }
        if (build.Ultimate != 0 && build.Ultimate != current.Ultimate)
        {
            if (ApplyAbility(em, bssd, prefabMap, charEntity, build.Ultimate, true, "Ultimate"))
                modified++;
        }
        if (build.Travel != 0 && build.Travel != current.Travel)
        {
            if (ApplyAbility(em, bssd, prefabMap, charEntity, build.Travel, true, "Travel"))
                modified++;
        }

        return modified > 0;
    }

    private static bool ApplyAbility(EntityManager em, BuffUtility.BuffSpawnerSystemData bssd,
        PrefabLookupMap prefabMap, Entity charEntity, int abilityGuid, bool primarySlot, string label)
    {
        var prefab = new PrefabGUID(abilityGuid);

        if (!prefabMap.AssetDataLookup.ContainsKey(prefab))
        {
            Plugin.Logger.LogWarning(
                $"[AbilityHelper] {label}: PrefabGUID {abilityGuid} not found in game data, skipping.");
            return false;
        }

        if (!IsAbilityUnlocked(em, charEntity, prefab, prefabMap))
        {
            Plugin.Logger.LogInfo(
                $"[AbilityHelper] {label}: {ResolveNameFromMap(prefabMap, abilityGuid)} not unlocked, skipping.");
            return false;
        }

        try
        {
            var result = VBloodAbilityUtilities.TryApplyVBloodAbility(
                em, bssd, prefabMap, charEntity, prefab,
                VBloodAbilityApplyType.RemovePreviousOnSlot, primarySlot);

            Plugin.Logger.LogInfo(
                $"[AbilityHelper] {label}: {ResolveNameFromMap(prefabMap, abilityGuid)} result={result}");

            return result == ApplyVBloodAbilityResult.Success;
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError(
                $"[AbilityHelper] {label} failed: {ex.Message}");
            return false;
        }
    }

    private static readonly string[] SpellSchoolPrefixes = {
        "AB_Blood_", "AB_Unholy_", "AB_Chaos_", "AB_Illusion_", "AB_Frost_", "AB_Storm_"
    };

    private static bool IsAbilityUnlocked(EntityManager em, Entity charEntity,
        PrefabGUID ability, PrefabLookupMap prefabMap)
    {
        try
        {
            if (!IsSpellSchoolAbility(prefabMap, ability))
                return true;

            Entity mapperEntity = charEntity;
            if (!em.HasComponent<ProgressionMapper>(charEntity))
            {
                if (!em.HasComponent<PlayerCharacter>(charEntity))
                    return true;
                mapperEntity = em.GetComponentData<PlayerCharacter>(charEntity).UserEntity;
                if (mapperEntity == Entity.Null || !em.HasComponent<ProgressionMapper>(mapperEntity))
                    return true;
            }

            var progressionEntity = em.GetComponentData<ProgressionMapper>(mapperEntity)
                .ProgressionEntity._Entity;

            if (progressionEntity == Entity.Null || !em.Exists(progressionEntity))
                return true;

            if (!em.HasBuffer<UnlockedSpellBookAbility>(progressionEntity))
                return true;

            var buffer = em.GetBuffer<UnlockedSpellBookAbility>(progressionEntity);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i].Ability._Value == ability._Value)
                    return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogWarning($"[AbilityHelper] IsAbilityUnlocked check failed: {ex.Message}");
            return true;
        }
    }

    private static bool IsSpellSchoolAbility(PrefabLookupMap prefabMap, PrefabGUID ability)
    {
        try
        {
            if (!prefabMap.AssetDataLookup.TryGetValue(ability, out var assetData))
                return false;

            var name = assetData.AssetName.ToString();
            foreach (var prefix in SpellSchoolPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                    return true;
            }

            if (name.IndexOf("VeilOf", StringComparison.Ordinal) >= 0)
                return true;

            if (name.StartsWith("AB_", StringComparison.Ordinal) &&
                !name.StartsWith("AB_Vampire_", StringComparison.Ordinal) &&
                !name.StartsWith("AB_Interact_", StringComparison.Ordinal))
            {
                Plugin.Logger.LogWarning(
                    $"[AbilityHelper] Unknown spell school prefix for: {name} - may need to add to SpellSchoolPrefixes");
            }
        }
        catch { }
        return false;
    }

    private static string ResolveNameFromMap(PrefabLookupMap prefabMap, int guidHash)
    {
        try
        {
            if (prefabMap.AssetDataLookup.TryGetValue(new PrefabGUID(guidHash), out var assetData))
            {
                var name = assetData.AssetName.ToString();
                if (!string.IsNullOrEmpty(name))
                    return CleanAbilityName(name);
            }
        }
        catch { }
        return $"#{guidHash}";
    }

    private static int ReadSlotAbilityPrefab(EntityManager em, AbilityGroupSlotBuffer slot)
    {
        var slotEntity = slot.GroupSlotEntity._Entity;
        if (slotEntity == Entity.Null) return 0;

        if (!em.HasComponent<AbilityGroupSlot>(slotEntity))
            return 0;

        var ags = em.GetComponentData<AbilityGroupSlot>(slotEntity);
        var stateEntity = ags.StateEntity._Entity;

        if (stateEntity != Entity.Null && em.HasComponent<PrefabGUID>(stateEntity))
        {
            return em.GetComponentData<PrefabGUID>(stateEntity)._Value;
        }

        return ags.GroupGuid._Value._Value;
    }

    private static World FindServerWorld()
    {
        foreach (var w in World.All)
        {
            if (w != null && w.Name == "Server")
                return w;
        }
        return null;
    }

    public static string ResolveName(int guidHash)
    {
        if (guidHash == 0) return "(empty)";

        try
        {
            foreach (var w in World.All)
            {
                if (w == null || w.Name != "Server") continue;

                var pcsType = Il2CppType.Of<PrefabCollectionSystem>();
                var pcsManaged = w.GetExistingSystemManaged(pcsType);
                if (pcsManaged == null) continue;

                var pcs = pcsManaged.TryCast<PrefabCollectionSystem>();
                if (pcs == null) continue;

                var lookup = pcs._PrefabLookupMap.AssetDataLookup;
                if (lookup.TryGetValue(new PrefabGUID(guidHash), out var assetData))
                {
                    var name = assetData.AssetName.ToString();
                    if (!string.IsNullOrEmpty(name))
                        return CleanAbilityName(name);
                }
            }
        }
        catch { }

        return $"#{guidHash}";
    }

    private static string CleanAbilityName(string raw)
    {
        if (raw.StartsWith("AB_Vampire_", StringComparison.Ordinal))
            raw = raw.Substring("AB_Vampire_".Length);
        else if (raw.StartsWith("AB_", StringComparison.Ordinal))
            raw = raw.Substring("AB_".Length);

        var abIdx = raw.IndexOf("_AbilityGroup", StringComparison.OrdinalIgnoreCase);
        if (abIdx > 0) raw = raw[..abIdx];

        return raw.Replace('_', ' ');
    }
}
