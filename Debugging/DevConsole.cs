using DooDesch.Compat;
#if DEBUG
using HarmonyLib;
using WhiteChristmas.Snow;
using GameConsole = Il2CppScheduleOne.Console;

namespace WhiteChristmas.Debugging;

/// <summary>Dev console command <c>wc</c>. Answers go to the MelonLoader log. Compiled out of Release.</summary>
internal static class DevConsole
{
    private static readonly SortedDictionary<string, (string Help, Action<string[]> Run)> Commands = new();
    private static int _frame = -1;
    private static string _line = "";

    private static string WeatherSounds()
    {
        var found = Object.FindObjectsOfType<AudioSource>()
            .Where(a => a != null && a.isPlaying)
            .Select(a => (a.name, Clip: a.clip != null ? a.clip.name : "-", a.mute, a.volume, Top: a.transform.root.name))
            .Where(a => (a.name + a.Clip + a.Top).ToLowerInvariant() is var t && (t.Contains("rain") || t.Contains("drip") || t.Contains("hail") || t.Contains("thunder") || t.Contains("wind") || t.Contains("weather") || t.Contains("environment")))
            .Select(a => $"{a.name} | {a.Clip} | {(a.mute ? "muted" : "audible")} {a.volume:0.00} | {a.Top}").ToList();
        return $"{found.Count} weather sound(s)\n" + string.Join("\n", found.Take(30));
    }

    internal static void Add(string name, string help, Action<string[]> run) => Commands[name] = (help, run);

    internal static void Init()
    {
        Add("help", "lists the commands", _ => Help());
        Add("winter", "on | off | auto", a => { Season.Forced = Arg(a, 0) switch { "on" => true, "off" => false, _ => null }; Say(Season.Describe()); });
        Add("option", "[name] [on|off] the switches of the preferences", a => Say(Options.Set(Arg(a, 0), Arg(a, 1) != "off")));
        Add("shop", "season | always | never when the stores sell fireworks", a => Say(Options.SetShop(Arg(a, 0))));
        Add("snow", "state of the snow", _ => Say(SnowField.Describe() + " | " + Tracks.Describe() + $" | snowfall {Snowfall.Describe()}"));
        Add("squall", "[0..1] holds the storm in a lull (0) or a squall (1); without a number it comes and goes again",
            a => { Snowfall.Held = a.Length == 0 ? null : Mathf.Clamp01(Number(a, 0, 1f)); Say("snowfall " + Snowfall.Describe()); });
        Add("hands", "[scoop|throw|sniff] does what the key does and says what is in the hand", a => Say(Snowballs.Hands.Do(Arg(a, 0))));
        Add("arms", "[load] [x y z] rests the arm there and tells where the ball is", a => Say(Snowballs.Hands.Arms(a)));
        Add("burst", "[metres] [yellow] lets a snowball burst that far in front of the eyes", a => Snowballs.Balls.BurstAhead(Number(a, 0, 3f), Arg(a, 1) == "yellow"));
        Add("splat", "[yellow] bursts a snowball on the closest wall", a => Say(Snowballs.Balls.BurstOnWall(Arg(a, 0) == "yellow")));
        Add("throw", "[power 0..1] [size 1..1.8] throws a snowball where you look", a => Snowballs.Hands.ThrowNow(Number(a, 0, 0.6f), Number(a, 1, 1f)));
        Add("atme", "the nearest NPC throws at you", _ => Nearest(n => Snowballs.Reactions.ThrowAt(n, Player.Local)));
        Driver.Init();
        Rolls.Init();
        Add("hit", "[times] [officer] hits the nearest NPC or officer with your snowballs", a => Nearest(n =>
        {
            for (int i = 0; i < (int)Number(a, 0, 1); i++)
                Net.Bus.ToHost("ball.hit", new Snowballs.Balls.NpcHit { Npc = n.ObjectId, Dx = 0, Dz = 1, Size = 1f });
        }, Arg(a, 1) == "officer"));
        Add("grudges", "who is angry about snowballs", _ => Say(Snowballs.Reactions.Describe()));
        Add("sniff", "[yellow] takes snow up the nose", a => Snowballs.Sniff.Take(Arg(a, 0) == "yellow"));
        Add("yellow", "the nearest yellow patch", _ => Say(Snowballs.YellowSnow.Describe()));
        Add("quests", "winter quest progress", _ => Say(Quests.Questline.Describe()));
        Add("lights", "counts of the fairy lights", _ => Say(Festive.Lights.Describe()));
        Add("hats", "who wears a santa hat", _ => Say(Festive.Hats.Describe()));
        Add("bells", "plays jingle, carol and ding", _ => Say(Festive.Bells.PlayAll()));
        Add("hide", "<name|=name> [show] switches every drawing with that in its name (= exactly that name) off, to measure its cost", a =>
        {
            int n = 0;
            string name = string.Join(" ", a.Where(x => x != "show"));
            foreach (var r in Object.FindObjectsOfType<Renderer>(true))
                if (name.Length > 0 && (name[0] == '=' ? r.name.Equals(name[1..], StringComparison.OrdinalIgnoreCase) : r.name.Contains(name, StringComparison.OrdinalIgnoreCase))) { r.forceRenderingOff = !a.Contains("show"); n++; }
            Say($"{n} drawings with '{name}' {(a.Contains("show") ? "shown" : "hidden")}");
        });
        Add("item", "<ids> which of these items the game knows", a =>
        {
            foreach (string id in a)
            {
                var item = Gifts.GiftItems.Definition(id);
                Say(item == null ? $"{id}: unknown" : $"{id}: {item.Name}, {(item.UsableInFilters ? "a" : "no")} storage filter");
            }
        });
        Add("cost", "what each part cost per frame since the last call", _ => Say("\n" + Core.Cost()));
        Add("draw", "[shader] [on|off] leaves out what one of the shaders of the mod draws; all means every one", a => Say(Draw(Arg(a, 0), Arg(a, 1) != "off")));
        Add("bench", "[width] [rounds] draws the view again and again with and without each shader; the fastest round counts", a =>
            MelonLoader.MelonCoroutines.Start(Bench((int)Number(a, 0, 2560f), (int)Number(a, 1, 25f))));
        Add("hear", "[seconds] [sound] [metres] [range] [near] how loud the game is, second by second; with a sound only that one, played that far ahead. crunch is a step of somebody else",
            a => MelonLoader.MelonCoroutines.Start(Hear((int)Number(a, 0, 5f), Arg(a, 1), Number(a, 2, 2f), Number(a, 3, 28f), Number(a, 4, 0f))));
        Add("sounds", "every sound source of the weather that is playing, with its clip and whether it is muted", _ => Say(WeatherSounds()));
        Add("rooms", "the rooms of the game that keep the snow out, and whether one holds you", _ =>
        {
            var rooms = Snow.Cover.Rooms();
            Vector3 me = Player.Local.transform.position + Vector3.up;
            var mine = rooms.Where(r => r.WithinEnclosure(me)).Select(r => r.name).ToList();
            Say($"{rooms.Count} rooms, you are {(mine.Count > 0 ? "in " + string.Join(", ", mine) : "outside")}\n" + string.Join("\n",
                rooms.OrderBy(r => (r.transform.position - me).sqrMagnitude).Take(8).Select(r => FormattableString.Invariant(
                    $"{r.name} at {r.transform.TransformPoint(r.Center).ToString("F1")} size {Vector3.Scale(r.Size, r.transform.lossyScale).ToString("F1")}"))));
        });
        Add("steps", "<0..1> loudness of the snow steps", a => Say(Season.SetSteps(Number(a, 0, 1f))));
        Add("breathe", "[seconds] everybody around breathes out at once, or without a break for that long", a =>
        {
            if (float.TryParse(Arg(a, 0), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s)) Festive.Breath.Hold(s);
            Say(Festive.Breath.Now());
        });
        Add("scale", "<0.5..2> render scale without a frame limit, to load the graphics card", a =>
        {
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.Cast<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>();
            urp.renderScale = Number(a, 0, 1f);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Say($"render scale {urp.renderScale:0.00} of {Screen.width} x {Screen.height}");
        });
        Add("old", "[on|off] the costly paths as in 1.1.0", a => { Snow.SnowField.Unthrottled = Arg(a, 0) != "off"; Say($"unthrottled: {Snow.SnowField.Unthrottled}"); });
        Add("storm", "<s> reports a changed building twice a second, as a mod that keeps building does", a =>
            MelonLoader.MelonCoroutines.Start(Storm(Number(a, 0, 10f))));
        Add("follow", "[on|off] snow follows what is built", a => { Snow.SnowField.Follows = a.Length == 0 || a[0] != "off"; Say($"snow follows buildings: {Snow.SnowField.Follows}"); });
        Add("probe", "<x> <z> [m] ground, sky, cover on a line of 24 spots towards the east", a => Say("\n" + Snow.SnowField.Probe(Number(a, 0, 0), Number(a, 1, 0), Number(a, 2, 6))));
        Add("rim", "<1|0> rounds the snow off towards closed floor, to compare", a => { Snow.SnowField.Rim(Number(a, 0, 0) > 0.5f); Say("rim " + Number(a, 0, 0)); });
        Add("seal", "<1|0> closes doorways between rooms and keeps snow from below the ground, to compare", a =>
        {
            bool on = Number(a, 0, 1) > 0.5f;
            Snow.Cover.Seal = on ? 0.45f : 0f;
            Snow.Snowfall.UnderRule = on;
            Snow.SnowField.Rim(Shader.GetGlobalFloat("_WC_Rim") > 0.5f);
            Say("seal " + (on ? 1 : 0));
        });
        Add("lid", "<x> <y> <z> <1 open, 0 shut> moves the manhole lid there", a => Say(Snow.Shafts.Move(new Vector3(Number(a, 0, 0), Number(a, 1, 0), Number(a, 2, 0)), Number(a, 3, 0) > 0.5f)));
        Add("near", "<x> <y> <z> [m] what is drawn there", a => Say("\n" + Snow.Coats.Around(new Vector3(Number(a, 0, 0), Number(a, 1, 0), Number(a, 2, 0)), Number(a, 3, 1), Snow.SnowField.Surfaces)));
        Add("cars", "how much snow the cars have lost", _ => Say("\n" + Snow.Coats.DescribeCars(PlayerSingleton<PlayerCamera>.Instance.transform.position)));
        Add("push", "<km/h> <s> drives the closest car", a => Say(Snow.Coats.Push(PlayerSingleton<PlayerCamera>.Instance.transform.position, Number(a, 0, 40), Number(a, 1, 2))));
        Add("homes", "every property and where its rooms are", _ => Say("\n" + Snow.SnowField.Homes()));
        Add("indoors", "<x> <z> <x> <z> covered ground in there and how much of it the snow reaches", a => Say(Snow.SnowField.Indoors(Number(a, 0, 0), Number(a, 1, 0), Number(a, 2, 0), Number(a, 3, 0))));
        Add("loose", "[on|off] things that can be pushed; off keeps their snow on", a =>
        {
            if (Arg(a, 0) != "") Snow.Coats.Shakes = Arg(a, 0) != "off";
            Say("\n" + Snow.Coats.DescribeLoose(PlayerSingleton<PlayerCamera>.Instance.transform.position));
        });
        Add("knock", "<name> <m/s> knocks the closest loose thing with that name", a => Say(Snow.Coats.Knock(PlayerSingleton<PlayerCamera>.Instance.transform.position, Arg(a, 0), Number(a, 1, 3))));
        Add("flats", "large flat models around that are not ground", _ => Say("\n" + Snow.Coats.Flats(PlayerSingleton<PlayerCamera>.Instance.transform.position)));
        Add("glare", "[limit] sunlight up to which snow stays fully bright", a => Say(Glare.Describe(Number(a, 0, 0f))));
        Add("dent", "a round dent at the player", _ => Tracks.Dent(Player.Local.transform.position, 0.6f, 1f, 1f));
        Add("intro", "[skip] the state of the opening of a new game; skip moves it on by one step as holding jump does", a => Say(Intro(Arg(a, 0) == "skip")));
    }

    private static string Intro(bool skip)
    {
        if (!Singleton<Il2CppScheduleOne.Cutscenes.IntroManager>.InstanceExists) return "intro: none";
        var intro = Singleton<Il2CppScheduleOne.Cutscenes.IntroManager>.Instance;
        var anim = intro.Anim;
        if (skip && anim.isPlaying)
        {
            var clip = anim.clip;
            var events = clip.events;
            int next = intro.CurrentStep + 1;
            var state = anim[clip.name];
            state.time = next < events.Length ? events[next].time : clip.length - 0.1f;
            if (next < events.Length) intro.CurrentStep = next;
        }
        return $"intro: playing {intro.IsPlaying}, active {intro.gameObject.activeInHierarchy}, film {anim.isPlaying}, step {intro.CurrentStep}";
    }

    private static System.Collections.IEnumerator Storm(float seconds)
    {
        float until = Time.unscaledTime + seconds, next = 0f;
        while (Time.unscaledTime < until)
        {
            if (Time.unscaledTime >= next) { next = Time.unscaledTime + 0.5f; SnowField.Changed("the storm test"); }
            yield return null;
        }
        Say("storm over");
    }

    internal static string Arg(string[] a, int i) => i < a.Length ? a[i].ToLowerInvariant() : "";
    internal static float Number(string[] a, int i, float otherwise) =>
        i < a.Length && float.TryParse(a[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : otherwise;
    internal static void Say(string text) => Core.Log.Msg("[wc] " + text);

    internal static void Nearest(Action<Il2CppScheduleOne.NPCs.NPC> then, bool officer = false)
    {
        Il2CppScheduleOne.NPCs.NPC? best = null;
        float near = float.MaxValue;
        var all = Il2CppScheduleOne.NPCs.NPCManager.NPCRegistry;
        for (int i = 0; i < all.Count; i++)
        {
            var n = all[i];
            if (n == null || !n.gameObject.activeInHierarchy || !n.IsConscious || n.isInBuilding || n.IsInVehicle) continue;
            if (officer && n.TryCast<Il2CppScheduleOne.Police.PoliceOfficer>() == null) continue;
            float d = (n.transform.position - Player.Local.transform.position).sqrMagnitude;
            if (d < near) { near = d; best = n; }
        }
        if (best == null) { Say("no NPC around"); return; }
        Say($"{GameCompat.NpcFullName(best)}, {Mathf.Sqrt(near):0.0} m away at {best.transform.position}");
        then(best);
    }

    // Read at the listener, so neither the volume of the program nor a recorder has a say in it.
    private static System.Collections.IEnumerator Hear(int seconds, string sound, float metres, float range, float near)
    {
        var muted = new List<AudioSource>();
        if (sound.Length > 0)
        {
            foreach (var source in Object.FindObjectsOfType<AudioSource>(true))
                if (!source.mute) { source.mute = true; muted.Add(source); }
            var eye = PlayerSingleton<PlayerCamera>.Instance.transform;
            Vector3 at = eye.position + eye.forward * metres;
            var before = Sounds.Latest;
            if (sound == "crunch") Festive.Steps.Crunch(at, false);
            else Sounds.Play(sound, at, 1f, 1f, range, near);
            if (Sounds.Latest != null && (Sounds.Latest != before || Season.StepVolume > 0f)) Sounds.Latest.mute = false;
        }
        var heard = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(1024);
        var said = new List<string>();
        for (int s = 0; s < seconds; s++)
        {
            double sum = 0;
            int count = 0;
            for (float end = Time.unscaledTime + 1f; Time.unscaledTime < end;)
            {
                AudioListener.GetOutputData(heard, 0);
                foreach (float v in heard) sum += v * v;
                count += heard.Length;
                yield return null;
            }
            said.Add(Math.Sqrt(sum / Math.Max(1, count)).ToString("0.00000", System.Globalization.CultureInfo.InvariantCulture));
        }
        foreach (var source in muted) if (source != null) source.mute = false;
        Say($"heard {seconds}: {string.Join(" ", said)} | listener volume {AudioListener.volume:0.00}, paused {AudioListener.pause}, game volume {Sounds.GameVolume():0.00}");
    }

    // Other programs on the machine only ever make a round slower, so the fastest one is what the picture costs.
    private static System.Collections.IEnumerator Bench(int wide, int rounds)
    {
        var parts = new[] { "none", "Snow", "SnowEdge", "Coat", "CoatFar", "Fir", "Plant", "Glow", "Flakes", "StormFlakes", "StormHaze", "all" };
        var best = parts.ToDictionary(p => p, _ => double.MaxValue);
        var target = new RenderTexture(wide, wide * 9 / 16, 32, RenderTextureFormat.DefaultHDR);
        var pixel = new Texture2D(1, 1, TextureFormat.RGBAHalf, false);
        var cam = PlayerSingleton<PlayerCamera>.Instance.Camera;
        for (int round = 0; round < rounds; round++)
        {
            foreach (string part in parts)
            {
                if (part != "none") Draw(part, false);
                var before = cam.targetTexture;
                cam.targetTexture = target;
                try
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        cam.Render();
                        // Reading a pixel back waits until the graphics card is done.
                        RenderTexture.active = target;
                        pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                        RenderTexture.active = null;
                        // The first picture also waits for what the game itself had drawn.
                        if (i > 0) best[part] = Math.Min(best[part], watch.Elapsed.TotalMilliseconds);
                    }
                }
                finally { cam.targetTexture = before; if (part != "none") Draw(part, true); }
                yield return null;
            }
        }
        Object.Destroy(target);
        Object.Destroy(pixel);
        Say($"bench {wide}: {best["none"]:0.00} ms; costs " + string.Join(", ", parts.Skip(1).Select(p => $"{p} {best["none"] - best[p]:0.00}")));
    }

    private static string Draw(string shader, bool on)
    {
        var seen = new Dictionary<string, int>();
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
        {
            string name = m.shader == null ? "" : m.shader.name;
            if (!name.StartsWith("WhiteChristmas/")) continue;
            name = name["WhiteChristmas/".Length..];
            seen[name] = seen.GetValueOrDefault(name) + 1;
            if (shader != "all" && shader != name) continue;
            foreach (string pass in new[] { "UniversalGBuffer", "UniversalForward", "SRPDefaultUnlit", "ShadowCaster" }) m.SetShaderPassEnabled(pass, on);
        }
        return string.Join(", ", seen.Select(p => $"{p.Key} {p.Value}")) + $" | {shader} {(on ? "drawn" : "left out")}";
    }

    private static void Help()
    {
        foreach (var (name, c) in Commands) Say($"wc {name} - {c.Help}");
    }

    private static bool Dispatch(string[] parts)
    {
        if (parts.Length == 0) return false;
        string head = parts[0].ToLowerInvariant();
        if (head != "wc" && head != "wchelp") return false;
        // Both overloads of SubmitCommand can fire for one submission.
        string line = string.Join(" ", parts);
        if (Time.frameCount == _frame && line == _line) return true;
        _frame = Time.frameCount; _line = line;
        string name = head == "wchelp" || parts.Length < 2 ? "help" : parts[1].ToLowerInvariant();
        if (!Commands.TryGetValue(name, out var command)) { Say("unknown command " + name); Help(); return true; }
        try { command.Run(parts.Skip(2).ToArray()); }
        catch (Exception e) { Core.Log.Error($"[wc] {name} failed: {e}"); }
        return true;
    }

    [HarmonyPatch(typeof(GameConsole), nameof(GameConsole.SubmitCommand), typeof(string))]
    private static class TextPatch
    {
        private static bool Prefix(string __0) =>
            string.IsNullOrWhiteSpace(__0) || !Dispatch(__0.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
    }

    [HarmonyPatch(typeof(GameConsole), nameof(GameConsole.SubmitCommand), typeof(Il2CppSystem.Collections.Generic.List<string>))]
    private static class ListPatch
    {
        private static bool Prefix(Il2CppSystem.Collections.Generic.List<string> __0)
        {
            if (__0 == null || __0.Count == 0) return true;
            var parts = new string[__0.Count];
            for (int i = 0; i < parts.Length; i++) parts[i] = __0[i];
            return !Dispatch(parts);
        }
    }
}
#endif
