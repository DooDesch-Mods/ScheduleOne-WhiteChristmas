#if DEBUG
using System.Collections;
using Il2CppScheduleOne.Skating;
using MelonLoader;

namespace WhiteChristmas.Debugging;

/// <summary>Moves the local player for a check, on foot or on the board in the hand.</summary>
internal static class Driver
{
    private static object? _walk;

    internal static void Init()
    {
        DevConsole.Add("walk", "<x> <z> [m/s] walks the player there in a straight line, off stops", a =>
        {
            if (_walk != null) { MelonCoroutines.Stop(_walk); _walk = null; }
            if (DevConsole.Arg(a, 0) == "off") return;
            _walk = MelonCoroutines.Start(Walk(new Vector2(DevConsole.Number(a, 0, 0), DevConsole.Number(a, 1, 0)), DevConsole.Number(a, 2, 3.25f)));
        });
        DevConsole.Add("ride", "<km/h> <s> mounts the board in the hand and rolls ahead; without numbers dismounts", a =>
        {
            var board = Object.FindObjectOfType<Skateboard_Equippable>();
            if (board == null) { DevConsole.Say("there is no board in the hand"); return; }
            if (a.Length == 0) { if (board.IsRiding) board.Dismount(); return; }
            MelonCoroutines.Start(Ride(board, DevConsole.Number(a, 0, 15f) / 3.6f, DevConsole.Number(a, 1, 2f)));
        });
    }

    private static IEnumerator Walk(Vector2 to, float speed)
    {
        var body = PlayerSingleton<PlayerMovement>.Instance.Controller;
        float until = Time.time + 60f;
        while (Time.time < until && body != null)
        {
            Vector3 at = body.transform.position;
            var way = new Vector2(to.x - at.x, to.y - at.z);
            if (way.magnitude < 0.2f) break;
            way = way.normalized * Mathf.Min(speed * Time.deltaTime, way.magnitude);
            body.Move(new Vector3(way.x, 0, way.y));
            yield return null;
        }
        _walk = null;
        DevConsole.Say($"walked to {Player.Local.PlayerBasePosition}");
    }

    private static IEnumerator Ride(Skateboard_Equippable held, float speed, float seconds)
    {
        if (!held.IsRiding) held.Mount();
        yield return new WaitForSeconds(0.5f);
        var board = held.ActiveSkateboard;
        if (board == null) { DevConsole.Say("the board did not come up"); yield break; }
        DevConsole.Say($"rides {board.gameObject.name}");
        for (float until = Time.time + seconds; Time.time < until && board != null; )
        {
            var ahead = Vector3.ProjectOnPlane(board.transform.forward, Vector3.up).normalized * speed;
            board.Rb.velocity = new Vector3(ahead.x, board.Rb.velocity.y, ahead.z);
            yield return null;
        }
        DevConsole.Say($"rode to {Player.Local.PlayerBasePosition}");
    }
}
#endif
