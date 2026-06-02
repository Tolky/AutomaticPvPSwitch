using System.Reflection;
using AutomaticPvPSwitch.Services;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace AutomaticPvPSwitch;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
[BepInDependency("gg.deca.VampireCommandFramework")]
[BepInDependency("HookDOTS.API")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;

    private HookDOTS.API.HookDOTS _hookDOTS;

    public override void Load()
    {
        Logger = Log;

        BuildStorage.Init(Paths.ConfigPath);
        VampireCommandFramework.CommandRegistry.RegisterAll(Assembly.GetExecutingAssembly());

        _hookDOTS = new HookDOTS.API.HookDOTS(MyPluginInfo.PLUGIN_GUID, Log);
        _hookDOTS.RegisterAnnotatedHooks();

        Log.LogInfo($"AutomaticPvPSwitch {MyPluginInfo.PLUGIN_VERSION} loaded.");
    }

    public override bool Unload()
    {
        Log.LogInfo("AutomaticPvPSwitch unloaded.");
        return true;
    }
}
