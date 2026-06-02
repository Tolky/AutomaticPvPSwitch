namespace AutomaticPvPSwitch.Models;

public class PlayerBuild
{
    public int Spell1 { get; set; }
    public int Spell2 { get; set; }
    public int Ultimate { get; set; }
    public int Travel { get; set; }

    public bool IsEmpty => Spell1 == 0 && Spell2 == 0 && Ultimate == 0 && Travel == 0;
}

public class PlayerData
{
    public PlayerBuild Pvp { get; set; }
    public PlayerBuild Pve { get; set; }
    public bool AutoEnabled { get; set; } = true;
}
