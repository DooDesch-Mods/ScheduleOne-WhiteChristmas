using MelonLoader;

namespace WhiteChristmas;

/// <summary>Switches for the parts of winter that a player may not want. All but the fog are on by default.</summary>
internal static class Options
{
    internal enum Sale { Season, Always, Never }

    private static MelonPreferences_Entry<Sale> _shop = null!;
    private static MelonPreferences_Entry<bool> _christmas = null!, _fog = null!, _tree = null!, _gifts = null!, _lights = null!, _quests = null!, _ice = null!, _days = null!, _yellow = null!, _santa = null!, _fire = null!, _bright = null!, _rolling = null!;

    internal static void Init()
    {
        var cat = MelonPreferences.CreateCategory("WhiteChristmas");
        _christmas = cat.CreateEntry("Christmas", true, "Christmas", "Off: only the winter stays, without tree, gifts, fairy lights, Santa, hats and music. In co-op the host decides about gifts and Santa.");
        _fog = cat.CreateEntry("WinterFog", false, "Winter fog", "Fog between the houses, sometimes thicker and sometimes thinner.");
        _tree = cat.CreateEntry("ChristmasTree", true, "Christmas tree", "The big tree on the town square. The gifts lie under it, so they go with it.");
        _gifts = cat.CreateEntry("Gifts", true, "Gifts", "Gifts under the tree. In co-op the host decides.");
        _lights = cat.CreateEntry("FairyLights", true, "Fairy lights", "Strings of lights between poles and along roofs.");
        _quests = cat.CreateEntry("Quests", true, "Quests", "The three winter quests. Their progress is kept while they are off.");
        _ice = cat.CreateEntry("Ice", true, "Ice", "Frozen water that carries you.");
        _days = cat.CreateEntry("ShortDays", true, "Short days", "Sunrise at 8:00 and sunset at 16:30.");
        _yellow = cat.CreateEntry("YellowSnow", true, "Yellow snow", "Yellow patches in the snow and their quest.");
        _rolling = cat.CreateEntry("RollingSnowballs", true, "Rolling snowballs", "Snowballs that land in the snow stay there and can be rolled into snowmen. Off: they burst. In co-op everybody needs the same setting.");
        _santa = cat.CreateEntry("Santa", true, "Santa", "Santa flies over the town at 22:00 from December 24 to 26. In co-op the host decides.");
        _fire = cat.CreateEntry("Fireworks", true, "Fireworks", "Fireworks in both hardware stores, and the show at New Year. In co-op the host decides about the show.");
        _shop = cat.CreateEntry("FireworkShop", Sale.Season, "Firework shop", "Season: the hardware stores sell fireworks while it is winter. Always: all year, also without snow. Never: not at all. In co-op everybody needs the same setting.");
        _bright = cat.CreateEntry("BrightFlashes", true, "Bright flashes", "Fireworks turn the screen white for a moment. Off: a faint flash and no sudden daylight.");
    }

    internal static bool Bright => _bright.Value;
    /// <summary>Everything that belongs to the feast and not to the winter.</summary>
    internal static bool Christmas => _christmas.Value;
    internal static bool Fog => _fog.Value;
    internal static bool Tree => Christmas && _tree.Value;
    internal static bool Gifts => _gifts.Value && Tree;
    internal static bool Lights => Christmas && _lights.Value;
    internal static bool Quests => _quests.Value;
    internal static bool Ice => _ice.Value;
    internal static bool Days => _days.Value;
    internal static bool Yellow => _yellow.Value;
    internal static bool Rolling => _rolling.Value;
    internal static bool Santa => Christmas && _santa.Value;
    internal static bool Fireworks => _fire.Value;
    internal static bool Shop => _fire.Value && _shop.Value != Sale.Never;
    /// <summary>Fireworks are sold and burn without winter, too.</summary>
    internal static bool ShopAllYear => _fire.Value && _shop.Value == Sale.Always;

    /// <summary>All switches in one number, to notice a change while the game runs.</summary>
    internal static int State => (Tree ? 1 : 0) | (Gifts ? 2 : 0) | (Lights ? 4 : 0) | (Quests ? 8 : 0) | (Ice ? 16 : 0) | (Days ? 32 : 0) | (Yellow ? 64 : 0) | (Santa ? 128 : 0) | (Fireworks ? 256 : 0) | (Fog ? 512 : 0) | (Christmas ? 1024 : 0) | (int)_shop.Value << 11 | (Rolling ? 1 << 16 : 0);

    internal static string Describe()
    {
        var off = new (string Name, bool On)[]
            { ("Christmas", Christmas), ("tree", Tree), ("gifts", Gifts), ("fairy lights", Lights), ("quests", Quests), ("ice", Ice), ("short days", Days), ("yellow snow", Yellow), ("rolling snowballs", Rolling), ("Santa", Santa), ("fireworks", Fireworks) }
            .Where(o => !o.On).Select(o => o.Name).ToArray();
        return (off.Length == 0 ? "everything on" : "switched off: " + string.Join(", ", off)) + (Fog ? ", winter fog" : "") + ", firework shop " + _shop.Value;
    }

#if DEBUG
    internal static string SetShop(string when)
    {
        if (Enum.TryParse(when, true, out Sale sale)) _shop.Value = sale;
        return Describe();
    }

    /// <summary>Turns a switch by its name in the preferences, for this run only unless something saves them.</summary>
    internal static string Set(string name, bool on)
    {
        var entry = new[] { _christmas, _fog, _tree, _gifts, _lights, _quests, _ice, _days, _yellow, _santa, _fire, _bright, _rolling }.FirstOrDefault(e => e.Identifier.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (entry == null) return "no switch " + name + "; " + Describe();
        entry.Value = on;
        return Describe();
    }
#endif
}
