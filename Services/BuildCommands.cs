using System;
using System.Collections.Generic;
using AutomaticPvPSwitch.Hooks;
using Il2CppInterop.Runtime;
using ProjectM;
using ProjectM.Network;
using ProjectM.Shared;
using Unity.Collections;
using Unity.Entities;
using VampireCommandFramework;

namespace AutomaticPvPSwitch.Services;

public static class BuildCommands
{
    private static readonly Dictionary<ulong, DateTime> _lastSwitchTime = new();
    private const int SWITCH_COOLDOWN_SECONDS = 10;

    [Command("pvp", description: "Switch to PvP build. Use '.pvp save' to save current abilities as PvP build.", adminOnly: false)]
    public static void PvpCommand(ChatCommandContext ctx, string action = null)
    {
        HandleBuildCommand(ctx, "pvp", action);
    }

    [Command("pvpswitch", description: "Admin: globally enable/disable automatic PvP build switching.", adminOnly: true)]
    public static void PvpSwitchCommand(ChatCommandContext ctx, string action = null, string playerName = null)
    {
        if (action != null && action.Equals("enable", StringComparison.OrdinalIgnoreCase))
        {
            BuildStorage.SetGlobalEnabled(true);
            ctx.Reply("AutomaticPvPSwitch: <color=#00FF00>enabled</color>");
            Plugin.Logger.LogInfo("[PvPSwitch] Globally enabled by admin.");
        }
        else if (action != null && action.Equals("disable", StringComparison.OrdinalIgnoreCase))
        {
            BuildStorage.SetGlobalEnabled(false);
            ctx.Reply("AutomaticPvPSwitch: <color=#FF0000>disabled</color>");
            Plugin.Logger.LogInfo("[PvPSwitch] Globally disabled by admin.");
        }
        else if (action != null && action.Equals("reset", StringComparison.OrdinalIgnoreCase))
        {
            BuildStorage.ResetAllBuilds();
            ctx.Reply("AutomaticPvPSwitch: all builds <color=#FF0000>reset</color>.");
        }
        else if (action != null && action.Equals("resetplayer", StringComparison.OrdinalIgnoreCase))
        {
            ResetPlayer(ctx, playerName);
        }
        else
        {
            var status = BuildStorage.GlobalEnabled
                ? "<color=#00FF00>enabled</color>"
                : "<color=#FF0000>disabled</color>";
            ctx.Reply($"AutomaticPvPSwitch: {status}. Use '.pvpswitch enable/disable/reset/resetplayer'.");
        }
    }

    [Command("pve", description: "Switch to PvE build. Use '.pve save' to save current abilities as PvE build.", adminOnly: false)]
    public static void PveCommand(ChatCommandContext ctx, string action = null)
    {
        HandleBuildCommand(ctx, "pve", action);
    }

    private static void HandleBuildCommand(ChatCommandContext ctx, string mode, string action)
    {
        try
        {
            var world = FindServerWorld();
            if (world == null)
            {
                ctx.Reply("Error: Server world not found.");
                return;
            }

            var em = world.EntityManager;
            var userEntity = ctx.Event.SenderUserEntity;
            var user = em.GetComponentData<User>(userEntity);
            var platformId = user.PlatformId;
            var charEntity = user.LocalCharacter._Entity;

            if (charEntity == Entity.Null)
            {
                ctx.Reply("Error: Character entity not found.");
                return;
            }

            if (action != null && action.Equals("save", StringComparison.OrdinalIgnoreCase))
            {
                SaveBuild(ctx, em, charEntity, platformId, mode);
            }
            else if (action != null && action.Equals("enable", StringComparison.OrdinalIgnoreCase))
            {
                BuildStorage.SetAutoEnabled(platformId, true);
                ctx.Reply("Auto-switch: <color=#00FF00>enabled</color>");
            }
            else if (action != null && action.Equals("disable", StringComparison.OrdinalIgnoreCase))
            {
                BuildStorage.SetAutoEnabled(platformId, false);
                ctx.Reply("Auto-switch: <color=#FF0000>disabled</color>");
            }
            else
            {
                LoadBuild(ctx, em, charEntity, platformId, mode);
            }
        }
        catch (Exception ex)
        {
            ctx.Reply($"Error: {ex.Message}");
            Plugin.Logger.LogError($"[BuildCommands] {mode}: {ex}");
        }
    }

    private static void SaveBuild(ChatCommandContext ctx, EntityManager em, Entity charEntity,
        ulong platformId, string mode)
    {
        var build = AbilityHelper.ReadCurrentBuild(em, charEntity);

        if (build.IsEmpty)
        {
            ctx.Reply("No abilities found on your bar. Make sure you have spells equipped.");
            return;
        }

        BuildStorage.SaveBuild(platformId, mode, build);
        ctx.Reply($"{mode.ToUpperInvariant()} build saved.");
    }

    private static void LoadBuild(ChatCommandContext ctx, EntityManager em, Entity charEntity,
        ulong platformId, string mode)
    {
        if (PvPBuffDetector.HasPvPBuff(em, charEntity))
        {
            ctx.Reply("Can't switch build while PvP debuff is active.");
            return;
        }

        if (_lastSwitchTime.TryGetValue(platformId, out var lastSwitch))
        {
            var elapsed = (DateTime.UtcNow - lastSwitch).TotalSeconds;
            if (elapsed < SWITCH_COOLDOWN_SECONDS)
            {
                var remaining = (int)Math.Ceiling(SWITCH_COOLDOWN_SECONDS - elapsed);
                ctx.Reply($"Cooldown: {remaining}s remaining.");
                return;
            }
        }

        var build = BuildStorage.GetBuild(platformId, mode);

        if (build == null || build.IsEmpty)
        {
            ctx.Reply($"No {mode.ToUpperInvariant()} build saved. Use '.{mode} save' first.");
            return;
        }

        bool changed = AbilityHelper.ApplyBuild(em, charEntity, build, platformId);

        if (changed)
        {
            _lastSwitchTime[platformId] = DateTime.UtcNow;
            ctx.Reply($"Switched to {mode.ToUpperInvariant()} build.");
        }
        else
        {
            ctx.Reply($"Already using {mode.ToUpperInvariant()} build (no changes needed).");
        }
    }

    private static void ResetPlayer(ChatCommandContext ctx, string playerName)
    {
        if (string.IsNullOrEmpty(playerName))
        {
            ctx.Reply("Usage: .pvpswitch resetplayer <playerName>");
            return;
        }

        try
        {
            var world = FindServerWorld();
            if (world == null) { ctx.Reply("Error: Server world not found."); return; }

            var em = world.EntityManager;
            var userType = new ComponentType(Il2CppType.Of<User>(), ComponentType.AccessMode.ReadOnly);
            var builder = new EntityQueryBuilder(Allocator.Temp).AddAll(userType);
            var query = em.CreateEntityQuery(ref builder);
            builder.Dispose();
            var entities = query.ToEntityArray(Allocator.Temp);

            try
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    var user = em.GetComponentData<User>(entities[i]);
                    if (!user.CharacterName.ToString().Equals(playerName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var platformId = user.PlatformId;
                    var charEntity = user.LocalCharacter._Entity;

                    BuildStorage.RemovePlayer(platformId);
                    _lastSwitchTime.Remove(platformId);

                    int removed = 0;
                    if (charEntity != Entity.Null && user.IsConnected)
                        removed = RemoveVBloodAbilities(em, charEntity);

                    ctx.Reply(removed > 0
                        ? $"Player '{playerName}': builds cleared, {removed} abilities removed."
                        : $"Player '{playerName}': builds cleared.");

                    Plugin.Logger.LogInfo($"[PvPSwitch] Admin reset player '{playerName}' (pid={platformId}).");
                    return;
                }
            }
            finally
            {
                entities.Dispose();
            }

            ctx.Reply($"Player '{playerName}' not found.");
        }
        catch (Exception ex)
        {
            ctx.Reply($"Error: {ex.Message}");
            Plugin.Logger.LogError($"[PvPSwitch] resetplayer: {ex}");
        }
    }

    private static int RemoveVBloodAbilities(EntityManager em, Entity charEntity)
    {
        if (!em.HasBuffer<VBloodAbilityBuffEntry>(charEntity))
            return 0;

        var buffer = em.GetBuffer<VBloodAbilityBuffEntry>(charEntity);
        var toRemove = new List<Stunlock.Core.PrefabGUID>(buffer.Length);

        for (int i = 0; i < buffer.Length; i++)
        {
            var abilityGuid = buffer[i].ActiveAbility;
            if (abilityGuid._Value != 0)
                toRemove.Add(abilityGuid);
        }

        foreach (var prefab in toRemove)
        {
            try
            {
                VBloodAbilityUtilities.TryRemoveVBloodAbility(em, charEntity, prefab);
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogWarning($"[BuildCommands] TryRemoveVBloodAbility failed for {prefab._Value}: {ex.Message}");
            }
        }

        return toRemove.Count;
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
}
