using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class SpeedLinkTests
{
    private static int _checks;

    private static void Check(bool ok, string what)
    {
        _checks++;
        if (!ok) throw new Exception("FAIL: " + what);
    }

    public static int Main()
    {
        // As the launcher writes it, see game_speed.rs.
        SpeedLink link = SpeedLink.Read("from=launcher\non=1\nspeed=3.50\nstep=0.25\ntoggle=LeftControl\nfaster=Alt+Equals\nslower=Ctrl+Shift+F5\nhold=\n");
        Check(link.FromLauncher && link.On == true && link.Speed == 3.5f && link.Step == .25f && link.System == null, "switch, speed, and nothing about the way");
        Check(link.Keys[0] == "LeftControl" && link.Keys[1] == "Alt+Equals" && link.Keys[2] == "Ctrl+Shift+F5" && link.Keys[3] == "", "keys");

        SpeedLink same = SpeedLink.Read(link.Write());
        Check(same.FromLauncher && same.On == true && same.Speed == 3.5f && same.Step == .25f && same.System == false && string.Join("|", same.Keys) == string.Join("|", link.Keys), "there and back");
        Check(!SpeedLink.Read(new SpeedLink { On = false, Speed = 2f, System = true }.Write()).FromLauncher, "what the game writes is not taken over again");
        Check(new SpeedLink { Speed = 2f }.Write().Contains("speed=2.00\n"), "always with a dot");

        SpeedLink odd = SpeedLink.Read("\uFEFFfrom = launcher\r\non=maybe\r\nspeed=101\r\nstep=11\r\nengine=magic\r\nnonsense\r\n=\r\nhold = F6\r\n");
        Check(odd.FromLauncher && odd.On == null && odd.Speed == null && odd.Step == null && odd.System == null && odd.Keys[3] == "F6" && odd.Keys[0] == null, "a line that makes no sense changes nothing");
        foreach (string speed in new[] { "0", "-1", "NaN", "1e1", "2,5", "" }) Check(SpeedLink.Read("speed=" + speed).Speed == null, "not a speed: " + speed);
        Check(SpeedLink.Read("speed=100.00\nstep=0.05").Speed == 100f && SpeedLink.Read("step=0.05").Step == .05f && SpeedLink.Read("step=0.04").Step == null, "as far as they go");
        Check(!SpeedLink.Read(null).FromLauncher && !SpeedLink.Read("").FromLauncher, "no file");

        Check(SpeedLink.Split("Ctrl+Alt+F5", out string key, out List<string> with) && key == "F5" && string.Join(",", with) == "Ctrl,Alt", "with two others");
        Check(SpeedLink.Split("", out key, out with) && key == "" && with.Count == 0, "no key");
        Check(!SpeedLink.Split("Win+F5", out _, out _) && !SpeedLink.Split("Ctrl+Ctrl+F5", out _, out _) && !SpeedLink.Split("Ctrl+", out _, out _), "not a key");
        Console.WriteLine("SpeedLinkTests: PASS (" + _checks + " checks)");
        return 0;
    }
}
