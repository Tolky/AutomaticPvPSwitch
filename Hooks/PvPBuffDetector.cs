using System;
using AutomaticPvPSwitch.Services;
using HookDOTS.API.Attributes;
using ProjectM;
using ProjectM.Network;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;

namespace AutomaticPvPSwitch.Hooks;

public static class PvPBuffDetector
{
    private const int PVP_COMBAT_BUFF = 697095869; // Buff_InCombat_PvPVampire

    private static World _serverWorld;
    private static BuffSystem_Spawn_Server _system;
    private static bool _logged;

    [EcsSystemUpdatePrefix(typeof(BuffSystem_Spawn_Server))]
    public static void Prefix()
    {
        if (!BuildStorage.GlobalEnabled) return;
        if (BuildStorage.PvpBuildCount == 0) return;

        var system = GetSystem();
        if (system == null) return;

        if (!_logged)
        {
            Plugin.Logger.LogInfo("[PvPBuffDetector] HookDOTS prefix active on BuffSystem_Spawn_Server.");
            _logged = true;
        }

        EntityQuery query;
        try { query = system.__query_401358634_0; }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[PvPBuffDetector] Spawn query unavailable (game update?): {ex.Message}");
            return;
        }
        if (query.IsEmpty) return;

        var em = _serverWorld.EntityManager;
        NativeArray<Entity> spawnedBuffs = default;
        try
        {
            spawnedBuffs = query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < spawnedBuffs.Length; i++)
            {
                var buffEntity = spawnedBuffs[i];

                if (!em.HasComponent<PrefabGUID>(buffEntity)) continue;
                if (em.GetComponentData<PrefabGUID>(buffEntity)._Value != PVP_COMBAT_BUFF) continue;
                if (!em.HasComponent<EntityOwner>(buffEntity)) continue;

                var owner = em.GetComponentData<EntityOwner>(buffEntity).Owner;
                TrySwitchToPvP(em, owner);
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[PvPBuffDetector] {ex}");
        }
        finally
        {
            if (spawnedBuffs.IsCreated)
                spawnedBuffs.Dispose();
        }
    }

    private static void TrySwitchToPvP(EntityManager em, Entity charEntity)
    {
        if (charEntity == Entity.Null || !em.Exists(charEntity)) return;
        if (!em.HasComponent<PlayerCharacter>(charEntity)) return;

        var userEntity = em.GetComponentData<PlayerCharacter>(charEntity).UserEntity;
        if (userEntity == Entity.Null || !em.Exists(userEntity)) return;

        var user = em.GetComponentData<User>(userEntity);
        if (!user.IsConnected) return;

        var platformId = user.PlatformId;
        if (!BuildStorage.IsAutoEnabled(platformId)) return;

        var build = BuildStorage.GetBuild(platformId, "pvp");
        if (build == null || build.IsEmpty) return;

        if (AbilityHelper.ApplyBuild(em, charEntity, build, platformId))
            Plugin.Logger.LogInfo($"[PvPBuffDetector] Auto-switched {user.CharacterName} to PvP build.");
    }

    public static bool HasPvPBuff(EntityManager em, Entity charEntity)
    {
        if (!em.HasBuffer<BuffBuffer>(charEntity)) return false;

        var buffs = em.GetBuffer<BuffBuffer>(charEntity);
        for (int i = 0; i < buffs.Length; i++)
        {
            if (buffs[i].PrefabGuid._Value == PVP_COMBAT_BUFF)
                return true;
        }
        return false;
    }

    private static BuffSystem_Spawn_Server GetSystem()
    {
        if (_serverWorld != null && _serverWorld.IsCreated && _system != null)
            return _system;

        _serverWorld = null;
        _system = null;

        foreach (var w in World.All)
        {
            if (w != null && w.IsCreated && w.Name == "Server")
            {
                _serverWorld = w;
                break;
            }
        }
        if (_serverWorld == null) return null;

        _system = _serverWorld.GetExistingSystemManaged<BuffSystem_Spawn_Server>();
        return _system;
    }
}
