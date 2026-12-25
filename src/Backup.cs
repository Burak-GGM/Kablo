using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Kablo
{
    // One machine-wide value, written before the first ICS operation. No user-writable
    // state, shell commands, connection names or file paths cross the elevation boundary.
    public sealed class Backup
    {
        const string Key = @"SOFTWARE\Kablo\Sharing";
        const string Value = "EthernetIPv4.v1";
        public Guid Source, Target;
        public bool Auto, Complete;
        public string Ip, Mask, SharedIp;
        public string[] Dns;

        internal static Backup Read()
        {
            object value = Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + Key, Value, null);
            if (value == null) return null;
            return Parse((string)value);
        }

        internal static Backup Parse(string json)
        {
            var b = new JavaScriptSerializer().Deserialize<Backup>(json);
            if (b == null || b.Source == Guid.Empty || b.Target == Guid.Empty || b.Source == b.Target ||
                !V4.Private(b.SharedIp) || (!b.Auto && (!V4.Valid(b.Ip) || !V4.ValidMask(b.Mask))) ||
                b.Dns == null || !b.Dns.All(V4.Valid))
                throw new InvalidOperationException(L.Text("Could not validate the Ethernet backup. No changes were made.", "Ethernet yedeği doğrulanamadı. Otomatik işlem durduruldu."));
            return b;
        }

        internal string Serialize()
        {
            return new JavaScriptSerializer().Serialize(this);
        }

        internal void Save()
        {
            string json = Serialize();
            Parse(json);
            using (var k = Registry.LocalMachine.CreateSubKey(Key))
            {
                k.SetValue(Value, json, RegistryValueKind.String);
                k.Flush();
            }
        }

        internal static void Clear()
        {
            using (var k = Registry.LocalMachine.OpenSubKey(Key, true))
                if (k != null) k.DeleteValue(Value, false);
        }

        static RegistryKey LocalSettings(Guid id)
        {
            var k = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id.ToString("B"));
            if (k == null) throw new InvalidOperationException(L.Text("Could not read the Ethernet configuration.", "Ethernet yapılandırması okunamadı."));
            return k;
        }

        static string[] ManualDns(RegistryKey k)
        {
            return ((string)k.GetValue("NameServer", "")).Split(new char[] { ' ', ',', ';', '\t' },
                StringSplitOptions.RemoveEmptyEntries);
        }

        static string[] Strings(RegistryKey k, string name)
        {
            return ((string[])k.GetValue(name, new string[0]))
                .Where(x => !String.IsNullOrWhiteSpace(x) && x != "0.0.0.0").ToArray();
        }

        internal static Backup Capture(NetworkView v)
        {
            var lan = v.Lan;
            using (var k = LocalSettings(lan.Id))
            {
                var b = new Backup {
                    Source = v.Wifi.Id, Target = lan.Id, Auto = lan.Dhcp,
                    Ip = lan.Dhcp ? "" : lan.Ip, Mask = lan.Dhcp ? "" : lan.Mask,
                    SharedIp = v.Gateway, Dns = ManualDns(k)
                };
                if (!b.Dns.All(V4.Valid) || !b.Matches(k))
                    throw new InvalidOperationException(L.Text("The active and saved Ethernet settings differ or the DNS configuration ", "Etkin ve kayıtlı Ethernet ayarları farklı veya özel bir DNS ") +
                        L.Text("is unsupported. Could not back up IPv4 settings.", "yapılandırması var. Güvenli bir IPv4 yedeği alınamadı."));
                return b;
            }
        }

        bool Matches(RegistryKey k)
        {
            bool dhcp = (int)k.GetValue("EnableDHCP", -1) == 1;
            return Auto == dhcp && ManualDns(k).SequenceEqual(Dns) &&
                (Auto || (Strings(k, "IPAddress").SequenceEqual(new[] { Ip }) &&
                    Strings(k, "SubnetMask").SequenceEqual(new[] { Mask }) &&
                    Strings(k, "DefaultGateway").Length == 0));
        }

        internal bool Restored(Nic n)
        {
            if (n == null || n.Id != Target) return false;
            using (var k = LocalSettings(n.Id))
                return Matches(k) && (!n.Up || (n.Dhcp == Auto && (Auto ||
                    (n.Preferred && n.Ip == Ip && n.Mask == Mask && n.Addresses.Count == 1 && !n.HasGateway))));
        }

        internal string[] Commands(int index)
        {
            if (index <= 0) throw new InvalidOperationException(L.Text("Invalid Ethernet interface.", "Geçersiz Ethernet arabirimi."));
            Parse(Serialize());
            string name = " name=" + index.ToString(CultureInfo.InvariantCulture);
            string address = "set address" + name + (Auto ? " source=dhcp" :
                " source=static address=" + Ip + " mask=" + Mask + " gateway=none");
            string dns = "set dnsservers" + name + (Dns.Length == 0 ? " source=dhcp" :
                " source=static address=" + Dns[0] + " validate=no");
            return new[] { address, dns }.Concat(Dns.Skip(1).Select((s, i) =>
                "add dnsservers" + name + " address=" + s + " index=" +
                (i + 2).ToString(CultureInfo.InvariantCulture) + " validate=no")).ToArray();
        }

        internal void RestoreAddress(Nic lan)
        {
            if (lan == null || Target != lan.Id || !lan.Physical || !lan.Ethernet)
                throw new InvalidOperationException(L.Text("The saved Ethernet adapter is missing.", "Yedekteki Ethernet kartı bulunamadı."));
            if (Restored(lan)) return;
            foreach (string command in Commands(lan.Index))
            {
                var info = new ProcessStartInfo {
                    FileName = System.IO.Path.Combine(Environment.SystemDirectory, "netsh.exe"),
                    Arguments = "interface ipv4 " + command,
                    UseShellExecute = false, CreateNoWindow = true,
                    WorkingDirectory = Environment.SystemDirectory
                };
                using (var proc = Process.Start(info))
                {
                    if (!proc.WaitForExit(30000))
                        throw new InvalidOperationException(L.Text("Windows did not respond. Backup retained.", "Windows ağ ayarı yanıt vermedi. Yedek korunuyor."));
                    if (proc.ExitCode != 0)
                        throw new InvalidOperationException(L.Text("Windows could not restore Ethernet settings (netsh ", "Windows Ethernet ayarını geri yükleyemedi (netsh ") +
                            proc.ExitCode + L.Text("). Backup retained.", "). Yedek korunuyor."));
                }
            }
        }
    }
}
