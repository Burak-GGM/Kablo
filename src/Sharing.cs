using System;
using System.Collections.Generic;
using System.Threading;
using NetSharing;

namespace Kablo
{
    internal enum Role { Off, Public, Private }

    internal sealed class Roles : Dictionary<Guid, Role>
    {
        internal void Check(Guid wifi, Guid lan, bool restore)
        {
            if (!ContainsKey(lan) || !ContainsKey(wifi))
                throw new InvalidOperationException(L.Text("Windows sharing must list both network adapters.", "Windows paylaşım listesinde iki ağ kartı da bulunmalı."));
            foreach (var item in this)
            {
                if (item.Value == Role.Off) continue;
                if (restore && ((item.Key == wifi && item.Value == Role.Public) ||
                    (item.Key == lan && item.Value == Role.Private))) continue;
                throw new InvalidOperationException(L.Text("Another Windows connection is already shared. ", "Windows’ta başka bir internet paylaşımı açık. ") +
                    L.Text("Existing sharing settings left unchanged.", "Mevcut paylaşıma dokunulmadı."));
            }
        }
    }

    internal interface ISystem
    {
        NetworkView Read();
        Roles Inspect();
        void SetRole(Guid id, Role role);
        Backup Capture(NetworkView v);
        void Save(Backup b);
        void PutBack(Backup b, Nic lan);
        bool IsRestored(Backup b, Nic lan);
        void Clear();
        void Wait();
    }

    internal sealed class WindowsSystem : ISystem
    {
        // The helper runs in an STA and exits after one operation. Read a fresh
        // configuration at each transition because ICS can change both roles.
        static Dictionary<Guid, INetSharingConfiguration> Connections()
        {
            var manager = new NetSharingManager();
            var map = new Dictionary<Guid, INetSharingConfiguration>();
            foreach (INetConnection connection in manager.EnumEveryConnection)
            {
                var p = manager.NetConnectionProps[connection];
                Guid id = Guid.Parse(p.Guid);
                var configuration = manager.INetSharingConfigurationForINetConnection[connection];
                if (configuration != null) map.Add(id, configuration);
            }
            if (map.Count == 0)
                throw new InvalidOperationException(L.Text("Windows did not list any adapters for Internet Connection Sharing. ", "Windows, İnternet Bağlantısı Paylaşımı için ağ kartı ") +
                    L.Text("Check administrator permissions and the SharedAccess service.", "listelemedi. Yönetici iznini ve SharedAccess hizmetini kontrol et."));
            return map;
        }

        public Roles Inspect()
        {
            var result = new Roles();
            foreach (var pair in Connections())
                result[pair.Key] = !pair.Value.SharingEnabled ? Role.Off :
                    pair.Value.SharingConnectionType == tagSHARINGCONNECTIONTYPE.ICSSHARINGTYPE_PUBLIC
                        ? Role.Public : Role.Private;
            return result;
        }

        public void SetRole(Guid id, Role role)
        {
            var config = Connections()[id];
            if (role == Role.Off) config.DisableSharing();
            else config.EnableSharing(role == Role.Public ?
                tagSHARINGCONNECTIONTYPE.ICSSHARINGTYPE_PUBLIC : tagSHARINGCONNECTIONTYPE.ICSSHARINGTYPE_PRIVATE);
        }

        public NetworkView Read() { return NetworkView.Read(); }
        public Backup Capture(NetworkView v) { return Backup.Capture(v); }
        public void Save(Backup b) { b.Save(); }
        public void PutBack(Backup b, Nic lan) { b.RestoreAddress(lan); }
        public bool IsRestored(Backup b, Nic lan) { return b.Restored(lan); }
        public void Clear() { Backup.Clear(); }
        public void Wait() { Thread.Sleep(500); }
    }

    internal sealed class Sharing
    {
        readonly ISystem system;
        internal Sharing(ISystem system) { this.system = system; }

        internal void Start(Guid wifi, Guid lan)
        {
            var before = system.Read();
            string block = before.BlockReason();
            if (block != null) throw new InvalidOperationException(block);
            if (wifi != before.Wifi.Id || lan != before.Lan.Id || wifi == lan)
                throw new InvalidOperationException(L.Text("Network adapters changed. Refresh and retry.", "Ağ kartları değişti. Listeyi yenile."));
            system.Inspect().Check(wifi, lan, false);
            var backup = system.Capture(before);
            system.Save(backup);
            try
            {
                system.SetRole(wifi, Role.Public);
                var assigned = system.Inspect();
                assigned.Check(wifi, lan, true);
                if (assigned[lan] == Role.Off) system.SetRole(lan, Role.Private);
                for (int i = 0; i < 40; ++i)
                {
                    system.Wait();
                    var state = system.Read();
                    if (!state.Ready(state.Lan) || state.Lan.Id != lan || state.Wifi == null ||
                        state.Wifi.Id != wifi || state.Route != state.Wifi.Index ||
                        !V4.Private(state.Gateway) || state.Conflict(state.Lan)) continue;
                    var roles = system.Inspect();
                    roles.Check(wifi, lan, true);
                    if (roles[wifi] != Role.Public || roles[lan] != Role.Private) continue;
                    backup.SharedIp = state.Gateway;
                    backup.Complete = true;
                    system.Save(backup);
                    return;
                }
                throw new InvalidOperationException(L.Text("Windows could not verify the wired IPv4 address within 20 seconds.", "Windows, kablolu paylaşım adresini 20 saniyede doğrulayamadı."));
            }
            catch (Exception problem)
            {
                try { Stop(wifi, lan); }
                catch (Exception recovery)
                {
                    throw new InvalidOperationException(problem.Message + L.Text("\n\nCould not finish restoring Ethernet. ", "\n\nGeri yükleme tamamlanamadı. ") +
                        L.Text("Backup retained. ", "Yedek saklandı. ") + recovery.Message);
                }
                throw new InvalidOperationException(problem.Message + L.Text("\n\nPrevious Ethernet settings restored.", "\n\nÖnceki Ethernet ayarları geri yüklendi."));
            }
        }

        internal void Stop(Guid wifi, Guid lan)
        {
            var state = system.Read();
            var backup = state.Saved;
            if (backup == null || backup.Target != lan || backup.Source != wifi ||
                state.Lan == null || state.Lan.Id != lan)
                throw new InvalidOperationException(L.Text("Saved connection unavailable. Check the original Ethernet adapter.", "Kayıtlı bağlantı bulunamadı. Yedekteki Ethernet kartını kontrol et."));
            // A running mobile hotspot service need not mean a hotspot is active.
            // Verify exact ICS roles below before undoing our own configuration.
            if (backup.Complete && (state.Lan.HasGateway || state.Lan.Addresses.Count > 1 ||
                (!state.Lan.Dhcp && state.Lan.Preferred && state.Lan.Ip != backup.SharedIp &&
                 state.Lan.Ip != backup.Ip)))
                throw new InvalidOperationException(L.Text("Ethernet settings have changed. The new configuration and backup were preserved.", "Ethernet ayarları sonradan değiştirilmiş. Yeni ayar ve yedek korundu."));
            var roles = system.Inspect();
            roles.Check(wifi, lan, true);
            if (roles[lan] == Role.Private) system.SetRole(lan, Role.Off);
            roles = system.Inspect();
            roles.Check(wifi, lan, true);
            if (roles[wifi] == Role.Public) system.SetRole(wifi, Role.Off);
            for (int i = 0; i < 12; ++i)
            {
                system.Wait();
                roles = system.Inspect();
                roles.Check(wifi, lan, true);
                if (roles[lan] != Role.Off || roles[wifi] != Role.Off) continue;
                system.PutBack(backup, system.Read().Lan);
                for (int j = 0; j < 20; ++j)
                {
                    system.Wait();
                    if (!system.IsRestored(backup, system.Read().Lan)) continue;
                    system.Clear();
                    return;
                }
                throw new InvalidOperationException(L.Text("Could not verify the restored Ethernet settings. Backup retained.", "Önceki Ethernet ayarı doğrulanamadı. Yedek korunuyor."));
            }
            throw new InvalidOperationException(L.Text("Windows did not turn off sharing. Backup retained.", "Windows paylaşımı kapatmadı. Yedek korunuyor."));
        }
    }
}
