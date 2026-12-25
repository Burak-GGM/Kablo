using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Kablo
{
    internal enum Evidence { Waiting, Session, Recent, Cached, Ambiguous }

    internal sealed class Peer
    {
        internal readonly string Address;
        internal readonly Evidence Source;
        internal Peer(Evidence source, string address = null)
        {
            Address = address;
            Source = source;
        }
    }

    // Passive only. On a direct cable the single peer is assumed to be the console.
    // These local tables cannot identify the device's manufacturer or authenticate it.
    internal static class Cable
    {
        // Windows x64 MIB_IPNET_ROW2. The address union is a 28-byte SOCKADDR_INET.
        [StructLayout(LayoutKind.Explicit, Size = 88)]
        internal struct Neighbor
        {
            [FieldOffset(0)] internal ushort Family;
            [FieldOffset(4)] internal uint IPv4;
            [FieldOffset(28)] internal int Interface;
            [FieldOffset(72)] internal int PhysicalLength;
            [FieldOffset(76)] internal int State;
            [FieldOffset(80)] internal byte Flags;
        }

        [DllImport("iphlpapi.dll")]
        static extern int GetIpNetTable2(ushort family, out IntPtr table);
        [DllImport("iphlpapi.dll")]
        static extern void FreeMibTable(IntPtr table);

        static bool OnCable(string ip, string gateway)
        {
            if (!V4.Valid(ip) || ip == gateway || !V4.Overlaps(ip, "255.255.255.0", gateway)) return false;
            byte host = IPAddress.Parse(ip).GetAddressBytes()[3];
            return host != 0 && host != 255;
        }

        internal static Peer Detect(NetworkView view)
        {
            if (!view.Active) return new Peer(Evidence.Waiting);
            var active = new HashSet<string>();
            try
            {
                var ip = IPAddress.Parse(view.Gateway);
                foreach (var t in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections())
                    if (t.State == TcpState.Established && t.LocalEndPoint.Address.Equals(ip))
                        active.Add(t.RemoteEndPoint.Address.ToString());
            }
            catch (NetworkInformationException) { } // Neighbor data may still be available.
            catch (UnauthorizedAccessException) { }

            var entries = new List<Neighbor>();
            IntPtr table;
            if (GetIpNetTable2(2, out table) == 0 && table != IntPtr.Zero)
            {
                try
                {
                    int count = Marshal.ReadInt32(table);
                    int stride = Marshal.SizeOf(typeof(Neighbor));
                    // The first row is aligned on an 8-byte boundary on x64.
                    for (int i = 0; i < count; ++i)
                    {
                        var ptr = IntPtr.Add(table, checked(8 + i * stride));
                        if (Marshal.ReadInt32(ptr, 28) == view.Lan.Index)
                            entries.Add((Neighbor)Marshal.PtrToStructure(ptr, typeof(Neighbor)));
                    }
                }
                finally { FreeMibTable(table); }
            }
            return Select(view.Lan.Index, view.Gateway, active, entries);
        }

        internal static Peer Select(int index, string gateway, IEnumerable<string> sessions,
                                    IEnumerable<Neighbor> neighbors)
        {
            var active = new HashSet<string>(sessions.Where(ip => OnCable(ip, gateway)));
            var recent = new HashSet<string>();
            var cached = new HashSet<string>();
            foreach (var row in neighbors)
            {
                if (row.Family != 2 || row.Interface != index || row.PhysicalLength != 6 ||
                    (row.Flags & 3) != 0 || row.State < 2 || row.State > 5) continue;
                string address = new IPAddress(BitConverter.GetBytes(row.IPv4)).ToString();
                if (!OnCable(address, gateway)) continue;
                // NL_NEIGHBOR_STATE: Reachable (5) or Delay (3) means recent traffic.
                if (row.State == 5 || row.State == 3) recent.Add(address);
                else cached.Add(address); // Stale or Probe
            }
            if (active.Count > 1 || recent.Count > 1 ||
                (active.Count == 1 && recent.Count == 1 && !recent.SetEquals(active)))
                return new Peer(Evidence.Ambiguous);
            if (active.Count == 1) return new Peer(Evidence.Session, active.Single());
            if (recent.Count == 1) return new Peer(Evidence.Recent, recent.Single());
            if (cached.Count == 1) return new Peer(Evidence.Cached, cached.Single());
            return new Peer(cached.Count > 1 ? Evidence.Ambiguous : Evidence.Waiting);
        }
    }
}
