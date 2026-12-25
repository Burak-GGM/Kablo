using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kablo
{
    // Test double for all operations that could change the local PC.
    internal sealed class FakeSystem : ISystem
    {
        internal readonly NetworkView View = new NetworkView { Gateway = "192.168.137.1", Route = 12 };
        internal readonly Nic Wifi, Lan;
        internal readonly Roles Roles = new Roles();
        internal readonly List<string> Calls = new List<string>();
        internal bool FailPublic, FailPrivate, NoLease, RestoreFailed, VerifyFailed, AutomaticPair;

        internal static Nic Card(bool wifi, int index, string ip)
        {
            var n = new Nic { Id = Guid.NewGuid(), Index = index, Physical = true, Up = true,
                Wifi = wifi, Ethernet = !wifi, HasGateway = wifi, Dhcp = wifi, Preferred = true, Ip = ip,
                Name = wifi ? "Wi-Fi" : "Ethernet", Mask = "255.255.255.0", Speed = 1000000000 };
            n.Addresses.Add(Tuple.Create(ip, n.Mask));
            return n;
        }

        internal FakeSystem()
        {
            Wifi = Card(true, 12, "192.168.1.24");
            Wifi.Speed = 866000000;
            Lan = Card(false, 14, "10.20.30.1");
            var vm = Card(false, 17, "10.100.0.1");
            vm.Physical = false;
            View.All.AddRange(new[] { vm, Wifi, Lan });
            foreach (var n in View.All) Roles.Add(n.Id, Role.Off);
        }

        public NetworkView Read() { return View; }
        public Roles Inspect()
        {
            var result = new Roles();
            foreach (var r in Roles) result.Add(r.Key, r.Value);
            return result;
        }
        public void SetRole(Guid id, Role r)
        {
            if (id != Wifi.Id && id != Lan.Id) throw new Exception("Unrelated connection!");
            Calls.Add((id == Wifi.Id ? "wifi-" : "lan-") + r.ToString());
            if (r == Role.Public && FailPublic) throw new InvalidOperationException("Public error");
            Roles[id] = r;
            if (r == Role.Public && AutomaticPair) SetRole(Lan.Id, Role.Private);
            if (r == Role.Private)
            {
                View.SharingService = true;
                if (!NoLease)
                {
                    Lan.Ip = View.Gateway;
                    Lan.Addresses[0] = Tuple.Create(Lan.Ip, Lan.Mask);
                    Lan.Dhcp = false;
                }
                if (FailPrivate) throw new InvalidOperationException("Private error");
            }
            if (r == Role.Off && id == Wifi.Id) View.SharingService = false;
        }
        public Backup Capture(NetworkView v)
        {
            return new Backup { Source = Wifi.Id, Target = Lan.Id, Ip = Lan.Ip, Mask = Lan.Mask,
                Dns = new string[0], Auto = Lan.Dhcp, SharedIp = View.Gateway };
        }
        public void Save(Backup b)
        {
            Calls.Add(b.Complete ? "commit" : "backup");
            View.Saved = Backup.Parse(b.Serialize());
        }
        public void PutBack(Backup b, Nic lan)
        {
            Calls.Add("restore");
            if (RestoreFailed) throw new InvalidOperationException("Restore error");
            if (Roles.Any(r => r.Value != Role.Off)) throw new Exception("Restored before stopping sharing!");
            lan.Ip = b.Ip;
            lan.Mask = b.Mask;
            lan.Dhcp = b.Auto;
            lan.Addresses[0] = Tuple.Create(lan.Ip, lan.Mask);
        }
        public bool IsRestored(Backup b, Nic lan) { return !VerifyFailed && b.Ip == lan.Ip && b.Auto == lan.Dhcp; }
        public void Clear() { Calls.Add("clear"); View.Saved = null; }
        public void Wait() { }
        internal void Start() { new Sharing(this).Start(Wifi.Id, Lan.Id); }
        internal void Stop() { new Sharing(this).Stop(Wifi.Id, Lan.Id); }
    }

    internal static class Tests
    {
        static int passed;
        static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception("FAILED: " + description);
            Console.WriteLine("OK  " + description);
            ++passed;
        }

        static bool Refused(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return true; }
            return false;
        }

        static void Block(Action<FakeSystem> setup, string label)
        {
            var f = new FakeSystem();
            setup(f);
            Check(Refused(f.Start) && f.Calls.Count == 0, label);
        }

        static void Cases()
        {
            var f = new FakeSystem();
            Check(f.View.BlockReason() == null && f.View.Lan.Index == 14 && f.View.Wifi.Index == 12,
                "Only real Ethernet and Wi-Fi, despite virtual interface");
            Check(Refused(delegate { new Sharing(f).Start(f.Wifi.Id, Guid.NewGuid()); }) &&
                f.Calls.Count == 0, "Hardware change after confirmation is rejected");
            Block(x => x.View.Route = 17, "Different default route");
            Block(x => x.Wifi.Up = false, "No Wi-Fi");
            Block(x => x.Lan.Up = false, "Disconnected Ethernet");
            Block(x => x.Lan.HasGateway = true, "Existing Ethernet gateway");
            Block(x => x.View.Disabled = true, "ICS disabled");
            Block(x => x.View.Hotspot = true, "Mobile hotspot active");
            Block(x => x.View.All.Add(FakeSystem.Card(false, 15, "192.168.75.1")), "Multiple physical cables");
            Block(x => x.View.All[0].Addresses.Add(Tuple.Create("192.168.137.240", "255.255.255.240")), "Overlapping /28");
            Block(x => x.Wifi.Addresses[0] = Tuple.Create("192.168.1.24", "255.255.0.0"), "Overlapping /16");
            Block(x => x.Lan.Addresses.Add(Tuple.Create("192.168.3.8", "255.255.255.0")), "Several static IPs");
            Block(x => x.Roles[x.View.All[0].Id] = Role.Public, "Another share already in use");
            Block(x => x.Roles[x.Lan.Id] = Role.Private, "Unmanaged private connection");
            Block(x => x.Roles.Remove(x.Wifi.Id), "Missing COM entry");
            Block(x => x.View.Gateway = "192.168.999.10", "Invalid scope");
            Check(!V4.ValidMask("255.0.255.0") && !V4.ValidMask("0.0.0.0") &&
                V4.ValidMask("255.255.255.248"), "IPv4 mask validation");
            var b = f.Capture(f.View);
            Check(b.Commands(14).SequenceEqual(new[] {
                "set address name=14 source=static address=10.20.30.1 mask=255.255.255.0 gateway=none",
                "set dnsservers name=14 source=dhcp" }), "Exact static IPv4 and automatic DNS restore");
            b.Auto = true;
            b.Dns = new[] { "192.168.1.1", "192.168.1.2" };
            Check(b.Commands(14).SequenceEqual(new[] {
                "set address name=14 source=dhcp",
                "set dnsservers name=14 source=static address=192.168.1.1 validate=no",
                "add dnsservers name=14 address=192.168.1.2 index=2 validate=no" }), "Automatic IPv4 and ordered DNS restore");
            b.Dns[0] = "invalid";
            Check(Refused(delegate { b.Commands(14); }), "Reject malformed backup");
            Check(Refused(f.Stop) && f.Calls.Count == 0, "No changes without a backup");
            f.Start();
            Check(f.View.Active && f.Lan.Ip == "192.168.137.1" &&
                f.Calls.SequenceEqual(new[] {"backup", "wifi-Public", "lan-Private", "commit"}), "Snapshot before enabling, verify before commit");
            Check(Refused(f.Start) && f.Calls.Count == 4, "No second enable over backup");
            f.Stop();
            Check(f.View.Saved == null && f.Lan.Ip == "10.20.30.1" &&
                f.Calls.Skip(4).SequenceEqual(new[] { "lan-Off", "wifi-Off", "restore", "clear" }), "Disable only the pair, restore then clear");
            f = new FakeSystem { FailPublic = true };
            Check(Refused(f.Start) && f.View.Saved == null && f.Roles[f.Wifi.Id] == Role.Off, "Public sharing failure rolled back");
            f = new FakeSystem { FailPrivate = true };
            Check(Refused(f.Start) && f.View.Saved == null && f.Lan.Ip == "10.20.30.1" &&
                f.Roles.Values.All(r => r == Role.Off), "Partially applied sharing rolled back");
            f = new FakeSystem { NoLease = true };
            Check(Refused(f.Start) && f.View.Saved == null && !f.View.SharingService, "No private IP after timeout");
            f = new FakeSystem { AutomaticPair = true };
            f.Start();
            Check(f.View.Active && f.Calls.Count(c => c == "lan-Private") == 1, "Do not repeat an automatically assigned role");
            f.View.Hotspot = true;
            f.Stop();
            Check(f.View.Saved == null, "Restore owned pair if another Windows service started");
            f = new FakeSystem { RestoreFailed = true };
            f.Start();
            Check(Refused(f.Stop) && f.View.Saved != null, "Retain backup after restore failure");
            f.RestoreFailed = false;
            f.Stop();
            Check(f.View.Saved == null && f.Lan.Ip == "10.20.30.1", "Retry after restore failure");
            f = new FakeSystem { VerifyFailed = true };
            f.Start();
            Check(Refused(f.Stop) && f.View.Saved != null, "Retain backup if verification fails");
            f = new FakeSystem();
            f.Start();
            f.Roles[f.View.All[0].Id] = Role.Private;
            Check(Refused(f.Stop) && f.Calls.Count == 4, "Do not affect changed sharing roles");
            f = new FakeSystem();
            f.Start();
            f.Lan.Ip = "192.168.19.1";
            Check(Refused(f.Stop) && f.Calls.Count == 4, "Avoid overwriting a later manual address");
            f = new FakeSystem();
            f.Save(f.Capture(f.View));
            f.SetRole(f.Wifi.Id, Role.Public);
            f.Stop();
            Check(f.View.Saved == null && f.Roles[f.Wifi.Id] == Role.Off, "Recovery from interrupted launch");
            f = new FakeSystem();
            f.Lan.Dhcp = true;
            f.Start();
            f.Stop();
            Check(f.Lan.Dhcp, "DHCP restored");
        }

        static Cable.Neighbor Entry(string address, int state = 5, int index = 14)
        {
            return new Cable.Neighbor {
                Family = 2, State = state, Interface = index, PhysicalLength = 6,
                IPv4 = BitConverter.ToUInt32(IPAddress.Parse(address).GetAddressBytes(), 0)
            };
        }

        static void Cache()
        {
            const string ip = "192.168.137.42", other = "192.168.137.90";
            Func<string[], Cable.Neighbor[], Peer> choose =
                (sessions, entries) => Cable.Select(14, "192.168.137.1", sessions, entries);
            string[] empty = new string[0];
            Check(Marshal.SizeOf(typeof(Cable.Neighbor)) == 88, "Windows x64 IP neighbor layout");
            Check(choose(empty, new[] {Entry(ip), Entry(other, 5, 12)}).Address == ip, "Only the cable interface");
            Check(choose(empty, new[] {Entry("192.168.138.5")}).Address == null, "Only the local subnet");
            Check(choose(empty, new[] {Entry(ip), Entry(other)}).Source == Evidence.Ambiguous, "No guessing between two addresses");
            Check(choose(empty, new[] {Entry(ip, 0), Entry(other, 1)}).Source == Evidence.Waiting, "Ignore unresolved entries");
            Check(choose(empty, new[] {Entry(ip, 4)}).Source == Evidence.Cached, "Stale address marked as cached");
            Check(choose(empty, new[] {Entry(ip, 4), Entry(other, 3)}).Address == other, "Recent replaces stale");
            Check(choose(new[] {ip, ip}, new[] {Entry(other, 4)}).Address == ip, "Active session overrides old cache entries");
            Check(choose(new[] {ip}, new Cable.Neighbor[0]).Source == Evidence.Session, "Active connection without cache entry");
            Check(choose(new[] {ip, other}, new Cable.Neighbor[0]).Source == Evidence.Ambiguous, "Multiple established peers");
            Check(choose(new[] {ip}, new[] {Entry(other)}).Source == Evidence.Ambiguous, "Conflicting recent evidence");
            Check(choose(new[] {"192.168.137.1", "192.168.137.0", "192.168.137.255", "10.0.0.3", "::1"},
                new Cable.Neighbor[0]).Source == Evidence.Waiting, "Exclude gateway, network, broadcast and unrelated sessions");
            Check(choose(empty, new[] { Entry(ip, 6) }).Source == Evidence.Waiting, "Exclude permanent addresses");
        }

        static void Draw(FakeSystem system, string name, Peer hint, int width)
        {
            var dash = new Dashboard();
            var w = dash.Window;
            dash.Display(system.View, hint ?? new Peer(Evidence.Waiting));
            var ipText = (TextBlock)w.FindName("PeerAddress");
            var copy = (Button)w.FindName("Copy");
            var address = (system.View.Active && hint != null) ? hint.Address : null;
            Check(ipText.Text == (address ?? "") && (copy.Visibility == Visibility.Visible) == (address != null),
                "Address and copy control " + name);
            Check(((Button)w.FindName("Language")).Content.ToString() == (L.Turkish ? "English" : "Türkçe"),
                "Language control " + name);
            Check(((Button)w.FindName("Share")).IsEnabled == (system.View.Saved != null || system.View.BlockReason() == null),
                "Action state " + name);
            var main = (FrameworkElement)w.Content;
            var constraints = new Size(width, double.PositiveInfinity);
            main.Measure(constraints);
            int height = (int)Math.Ceiling(main.DesiredSize.Height);
            main.Arrange(new Rect(0, 0, width, height));
            main.UpdateLayout();
            var image = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
            var background = new DrawingVisual();
            using (var ctx = background.RenderOpen()) ctx.DrawRectangle(w.Background, null, new Rect(0, 0, width, height));
            image.Render(background);
            image.Render(main);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create("build/" + name + ".png")) encoder.Save(file);
            w.Close();
        }

        [STAThread]
        static int Main()
        {
            try
            {
                Cases();
                Cache();
                var f = new FakeSystem();
                Draw(f, "ready", null, 752);
                f.Start();
                var direct = new Peer(Evidence.Session, "192.168.137.42");
                Draw(f, "active", direct, 752);
                Draw(f, "ambiguous", new Peer(Evidence.Ambiguous), 624);
                Draw(f, "cached", new Peer(Evidence.Cached, direct.Address), 624);
                Draw(f, "waiting", new Peer(Evidence.Waiting), 624);
                L.Turkish = true;
                Draw(f, "turkish", direct, 752);
                L.Turkish = false;
                f.View.Route = 17;
                Draw(f, "route", direct, 624);
                f.Lan.Up = false;
                Draw(f, "restore", direct, 624);
                f = new FakeSystem();
                f.Lan.Up = false;
                Draw(f, "offline", null, 624);
                Console.WriteLine("Passed " + passed + " checks.");
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
        }
    }
}
