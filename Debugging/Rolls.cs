#if DEBUG
using WhiteChristmas.Rolling;
using Known = WhiteChristmas.Rolling.Rolls;

namespace WhiteChristmas.Debugging;

/// <summary>Console commands for the rolled balls and snowmen.</summary>
internal static class Rolls
{
    internal static void Init()
    {
        DevConsole.Add("balls", "all rolled balls and snowmen", _ => DevConsole.Say(Known.Describe()));
        DevConsole.Add("pushing", "what the hands do on a ball", _ => DevConsole.Say(Push.Describe()));
        DevConsole.Add("roll", "<radius> [metres ahead] [m/s away] [aside] lays a ball down in front of the player", a =>
        {
            Vector3 look = PlayerSingleton<PlayerCamera>.Instance.transform.forward;
            look = new Vector3(look.x, 0f, look.z).normalized;
            float r = DevConsole.Number(a, 0, 0.3f);
            Vector3 at = Player.Local.PlayerBasePosition + look * DevConsole.Number(a, 1, 1.5f + r) + new Vector3(look.z, 0f, -look.x) * DevConsole.Number(a, 3, 0f);
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore)) at = hit.point;
            int id = Known.Set(0, at + Vector3.up * (r + 0.02f), look * DevConsole.Number(a, 2, 0f), r, true);
            DevConsole.Say($"ball {id}");
        });
        DevConsole.Add("smash", "[damage] hits the closest ball, as a fist or a bullet would", a =>
        {
            var r = Nearest();
            if (r == null) { DevConsole.Say("no ball"); return; }
            Vector3 way = (r.At - PlayerSingleton<PlayerCamera>.Instance.transform.position).normalized;
            r.Body.GetComponent<Il2CppScheduleOne.Combat.PhysicsDamageable>().SendImpact(new Il2CppScheduleOne.Combat.Impact(r.At - way * r.Radius, way, 200f, DevConsole.Number(a, 0, 40f),
                Il2CppScheduleOne.Combat.EImpactType.Punch, Player.Local.NetworkObject));
            DevConsole.Say(Known.Describe());
        });
        DevConsole.Add("man", "<radius of the lowest ball> [metres ahead] [aside] [hat] builds a snowman in front of the player", a =>
        {
            Vector3 look = PlayerSingleton<PlayerCamera>.Instance.transform.forward;
            look = new Vector3(look.x, 0f, look.z).normalized;
            float r = DevConsole.Number(a, 0, 0.5f);
            Snowman.ForcedHat = a.Length > 3 ? a[3] : null;
            Vector3 at = Player.Local.PlayerBasePosition + look * DevConsole.Number(a, 1, 3f) + new Vector3(look.z, 0f, -look.x) * DevConsole.Number(a, 2, 0f);
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore)) at = hit.point;
            var ids = new List<int>();
            foreach (float share in new[] { 1f, 0.74f, 0.52f }) ids.Add(Known.Set(0, at + Vector3.up * (r * share + ids.Count * r), Vector3.zero, r * share, false, true));
            Snowman.Announce(new Snowman.ManState { Id = 1000 + ids[0], Seed = ids[0], Balls = ids, X = at.x, Y = at.y, Z = at.z, Yaw = Mathf.Atan2(-look.x, -look.z) * Mathf.Rad2Deg });
        });
        DevConsole.Add("palms", "<spread> <lowest> places the own hands on the ball", a =>
        {
            Push.Spread = DevConsole.Number(a, 0, Push.Spread);
            Push.Lowest = DevConsole.Number(a, 1, Push.Lowest);
            DevConsole.Say(FormattableString.Invariant($"hands {Push.Spread} apart, down to {Push.Lowest}"));
        });
        DevConsole.Add("bowl", "[radius] [m/s] rolls a ball into the nearest NPC", a => DevConsole.Nearest(n =>
        {
            float r = DevConsole.Number(a, 0, 0.6f);
            Vector3 way = n.transform.forward;
            int id = Known.Set(0, n.transform.position - way * (r + 1.6f) + Vector3.up * (r + 0.1f), way * DevConsole.Number(a, 1, 5f), r, true);
            DevConsole.Say($"ball {id}");
        }));
        DevConsole.Add("roadblock", "[radius] lays a ball in the way of the closest car that drives", a =>
        {
            float r = DevConsole.Number(a, 0, 0.6f);
            Vector3 eye = PlayerSingleton<PlayerCamera>.Instance.transform.position;
            Il2CppScheduleOne.Vehicles.LandVehicle? best = null;
            var all = NetworkSingleton<Il2CppScheduleOne.Vehicles.VehicleManager>.Instance.AllVehicles;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].VelocityCalculator.Velocity.magnitude > 4f && (best == null || (all[i].transform.position - eye).sqrMagnitude < (best.transform.position - eye).sqrMagnitude)) best = all[i];
            if (best == null) { DevConsole.Say("no car drives"); return; }
            Vector3 way = best.VelocityCalculator.Velocity;
            Vector3 at = best.transform.position + way.normalized * (r + 3.5f + way.magnitude * 0.5f);
            int id = Known.Set(0, at + Vector3.up * r, Vector3.zero, r, true);
            DevConsole.Say(FormattableString.Invariant($"ball {id}, {best.name} comes with {way.magnitude * 3.6f:0} km/h, {(best.transform.position - eye).magnitude:0} m away"));
        });
        DevConsole.Add("clearballs", "takes all balls and snowmen away", _ =>
        {
            foreach (var r in Known.Known.Values.ToList())
            {
                if (r.Man != null) Snowman.BeforeBreak(r, Vector3.forward);
                Net.Bus.ToEveryone("roll.gone", r.Id);
            }
        });
        DevConsole.Add("face", "<degrees> [up] turns the player and the view", a =>
        {
            Player.Local.transform.rotation = Quaternion.Euler(0f, DevConsole.Number(a, 0, 0f), 0f);
            PlayerSingleton<PlayerCamera>.Instance.transform.localRotation = Quaternion.Euler(-DevConsole.Number(a, 1, 0f), 0f, 0f);
        });
    }

    private static Roll? Nearest() => Known.Known.Values.OrderBy(r => (r.At - PlayerSingleton<PlayerCamera>.Instance.transform.position).sqrMagnitude).FirstOrDefault();
}
#endif
