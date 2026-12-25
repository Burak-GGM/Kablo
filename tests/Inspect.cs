using System;
using System.Linq;
using System.Reflection;

namespace Kablo
{
    // This tool only reads local state. No admin helper, sharing changes or traffic.
    internal static class Inspect
    {
        [STAThread]
        static int Main()
        {
            try
            {
                var v = NetworkView.Read();
                foreach (var n in v.All.Where(x => x.Physical))
                    Console.WriteLine("{0} | {1} | {2} | {3} | {4} | DHCP={5} | up={6} | default={7}",
                        n.Name, n.Description, n.Index, n.Ip, n.SpeedLabel, n.Dhcp, n.Up, n.Index == v.Route);
                Console.WriteLine("SharedAccess={0} | hotspot={1} | scope={2} | backup={3}", v.SharingService,
                    v.Hotspot, v.Gateway, v.Saved != null);
                Console.WriteLine("Preflight: " + (v.BlockReason() ?? "OK"));
                if (v.Active)
                {
                    var peer = Cable.Detect(v);
                    Console.WriteLine("Wired IPv4: {0} ({1})", peer.Address ?? "none", peer.Source);
                }
                if (v.BlockReason() == null)
                {
                    var b = Backup.Parse(Backup.Capture(v).Serialize());
                    Console.WriteLine("Read-only backup preview: {0} {1} {2} DNS entries. Matches={3}",
                        b.Ip, b.Mask, b.Dns.Length, b.Restored(v.Lan));
                }
                Console.WriteLine("External dependencies: " + string.Join(", ",
                    Assembly.GetExecutingAssembly().GetReferencedAssemblies().Select(a => a.Name)));
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
        }
    }
}
