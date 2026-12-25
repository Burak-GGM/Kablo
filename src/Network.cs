using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Kablo
{
    internal static class V4
    {
        internal static bool Valid(string s)
        {
            IPAddress a;
            return IPAddress.TryParse(s, out a) && a.AddressFamily == AddressFamily.InterNetwork &&
                   a.ToString() == s;
        }

        static uint Number(string s)
        {
            byte[] b = IPAddress.Parse(s).GetAddressBytes();
            return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3];
        }

        internal static bool Private(string s)
        {
            if (!Valid(s)) return false;
            var b = IPAddress.Parse(s).GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                   (b[0] == 192 && b[1] == 168);
        }

        internal static bool ValidMask(string mask)
        {
            if (!Valid(mask)) return false;
            uint host = ~Number(mask);
            return host != uint.MaxValue && (host & (host + 1)) == 0;
        }

        // Windows full ICS normally assigns a /24 on the private interface.
        internal static bool Overlaps(string ip, string mask, string gateway)
        {
            uint common = Number(mask) & 0xFFFFFF00;
            return ((Number(ip) ^ Number(gateway)) & common) == 0;
        }
    }

    internal sealed class Nic
    {
        internal Guid Id;
        internal int Index;
        internal string Name, Description;
        internal bool Up, Physical, Wifi, Ethernet, Dhcp, HasGateway, Preferred;
        internal long Speed;
        internal string Ip = "", Mask = "";
        internal List<Tuple<string, string>> Addresses = new List<Tuple<string, string>>();

        internal string SpeedLabel
        {
            get
            {
                if (!Up) return L.Text("Cable unplugged", "Kablo bağlı değil");
                if (Speed <= 0) return L.Text("Connected", "Bağlı");
                return Speed >= 1000000000 ? (Speed / 1e9).ToString("0.#") + " Gbps"
                    : Math.Round(Speed / 1e6) + " Mbps";
            }
        }
    }

    internal sealed class NetworkView
    {
        internal List<Nic> All = new List<Nic>();
        internal string Gateway;
        internal int Route;
        internal Backup Saved;
        internal bool SharingService, Hotspot, Disabled;

        internal Nic Wifi
        {
            get
            {
                return All.FirstOrDefault(n => n.Physical && n.Wifi &&
                    (Saved == null ? n.Index == Route : n.Id == Saved.Source))
                    ?? All.FirstOrDefault(n => n.Physical && n.Wifi);
            }
        }

        internal Nic Lan
        {
            get
            {
                var cables = All.Where(n => n.Physical && n.Ethernet);
                if (Saved != null) return cables.FirstOrDefault(n => n.Id == Saved.Target);
                var online = cables.Where(n => n.Up).ToArray();
                if (online.Length > 1) return null;
                return online.FirstOrDefault() ?? cables.FirstOrDefault();
            }
        }

        internal bool Ready(Nic lan)
        {
            return lan != null && lan.Up && lan.Preferred && lan.Ip == Gateway &&
                lan.Mask == "255.255.255.0" && lan.Addresses.Count == 1 && SharingService;
        }

        internal bool Active
        {
            get { return Saved != null && Saved.Complete && Saved.SharedIp == Gateway && Ready(Lan); }
        }

        internal string BlockReason()
        {
            if (Saved != null) return L.Text("Restore the saved Ethernet settings first.", "Önce kaydedilmiş Ethernet ayarını geri yükle.");
            if (Disabled) return L.Text("Windows Internet Connection Sharing is disabled.", "Windows İnternet Bağlantısı Paylaşımı hizmeti devre dışı.");
            if (Hotspot) return L.Text("Turn off Windows mobile hotspot and try again.", "Windows mobil etkin noktasını kapatıp tekrar dene.");
            if (Wifi == null || !Wifi.Up || !Wifi.Preferred || !Wifi.HasGateway || Wifi.Index != Route)
                return L.Text("Connect the PC to Wi-Fi. Windows must use Wi-Fi for its default IPv4 route.", "Bilgisayarı Wi-Fi’a bağla. Varsayılan IPv4 çıkışı Wi-Fi olmalı.");
            if (Lan == null) return L.Text("Connect one physical Ethernet adapter directly to your PS5.", "PS5’e giden tek bir fiziksel Ethernet kartı bağlı olmalı.");
            if (!Lan.Up) return L.Text("Turn on your PS5 and connect it directly to the PC with an Ethernet cable.", "PS5’i aç ve Ethernet kablosunu doğrudan bilgisayara bağla.");
            if (Lan.HasGateway) return L.Text("Ethernet already has a gateway. Check that the cable goes directly to your PS5.", "Ethernet’te bir ağ geçidi var. Doğrudan PS5 kablosunu kontrol et.");
            if (Lan.Addresses.Count > 1) return L.Text("Ethernet has multiple IPv4 addresses. Settings left unchanged.", "Ethernet’te birden fazla IPv4 adresi var. Ayarlar korunuyor.");
            if (!Lan.Dhcp && (!Lan.Preferred || !V4.ValidMask(Lan.Mask)))
                return L.Text("The static Ethernet IPv4 address is not ready yet.", "Ethernet’in sabit IPv4 adresi henüz hazır değil.");
            if (!V4.Private(Gateway)) return L.Text("Windows could not determine the sharing subnet.", "Windows paylaşımının yerel IP aralığı belirlenemedi.");
            if (Conflict(Lan)) return L.Text("The sharing subnet overlaps another adapter. Settings left unchanged.", "Paylaşım ağı başka bir bağdaştırıcıyla çakışıyor. Ayarlar korunuyor.");
            return null;
        }

        internal bool Conflict(Nic lan)
        {
            return All.Any(n => n.Id != lan.Id && n.Up &&
                n.Addresses.Any(a => V4.Overlaps(a.Item1, a.Item2, Gateway)));
        }

        // A read-only route lookup. No traffic is sent to the documentation address.
        [DllImport("iphlpapi.dll")]
        static extern int GetBestInterface(uint destination, out int index);

        static HashSet<Guid> PhysicalIds()
        {
            var result = new HashSet<Guid>();
            using (var root = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}"))
            {
                if (root == null) throw new InvalidOperationException(L.Text("Could not read Windows network adapter details.", "Windows ağ kartı bilgileri okunamadı."));
                foreach (string sub in root.GetSubKeyNames())
                {
                    if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                    using (var k = root.OpenSubKey(sub))
                    {
                        Guid id;
                        // NCF_PHYSICAL separates a real NIC from VPNs, VM switches and filters.
                        if (k != null && ((int)k.GetValue("Characteristics", 0) & 4) != 0 &&
                            Guid.TryParse(k.GetValue("NetCfgInstanceId") as string, out id)) result.Add(id);
                    }
                }
            }
            return result;
        }

        static bool Running(string service)
        {
            using (var s = new System.ServiceProcess.ServiceController(service))
                return s.Status == System.ServiceProcess.ServiceControllerStatus.Running;
        }

        internal static NetworkView Read()
        {
            var view = new NetworkView();
            var hw = PhysicalIds();
            view.Saved = Backup.Read();
            view.Gateway = (string)Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters",
                "ScopeAddress", null) ?? "192.168.137.1";
            view.Disabled = (int)Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SharedAccess", "Start", 4) == 4;
            view.SharingService = Running("SharedAccess");
            view.Hotspot = Running("icssvc");
            if (GetBestInterface(BitConverter.ToUInt32(new byte[] { 203, 0, 113, 1 }, 0), out view.Route) != 0)
                view.Route = -1;

            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                Guid id;
                if (!Guid.TryParse(adapter.Id, out id) || !adapter.Supports(NetworkInterfaceComponent.IPv4)) continue;
                if (!hw.Contains(id) && adapter.OperationalStatus != OperationalStatus.Up) continue;
                var p = adapter.GetIPProperties();
                var v4 = p.GetIPv4Properties();
                if (v4 == null) continue;
                var nic = new Nic {
                    Id = id, Index = v4.Index, Name = adapter.Name, Description = adapter.Description,
                    Physical = hw.Contains(id), Up = adapter.OperationalStatus == OperationalStatus.Up,
                    Wifi = adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                    Ethernet = adapter.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT,
                    Dhcp = v4.IsDhcpEnabled, Speed = adapter.Speed,
                    HasGateway = p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !g.Address.Equals(IPAddress.Any))
                };
                foreach (var ip in p.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork))
                {
                    var addr = ip.Address.ToString();
                    var mask = ip.IPv4Mask.ToString();
                    nic.Addresses.Add(Tuple.Create(addr, mask));
                    if (nic.Preferred) continue;
                    nic.Ip = addr;
                    nic.Mask = mask;
                    nic.Preferred = ip.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Preferred &&
                        !addr.StartsWith("169.254.", StringComparison.Ordinal) && addr != "0.0.0.0";
                }
                view.All.Add(nic);
            }
            return view;
        }
    }
}
