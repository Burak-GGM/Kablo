using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("Kablo")]
[assembly: AssemblyDescription("Share Wi-Fi over Ethernet with your PS5")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace Kablo
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                L.Load();
                if (args.Length != 0) return Elevated(args);
                var app = new Application();
                var page = new Dashboard();
                page.Start();
                return app.Run(page.Window);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, L.Text("Kablo  •  Could not complete the operation", "Kablo  •  İşlem tamamlanamadı"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return 10;
            }
        }

        static int Elevated(string[] args)
        {
            Guid wifi, lan;
            if (args.Length != 3 || (args[0] != "--share" && args[0] != "--restore") ||
                !Guid.TryParseExact(args[1], "D", out wifi) || !Guid.TryParseExact(args[2], "D", out lan)) return 2;
            if (!(new WindowsPrincipal(WindowsIdentity.GetCurrent())).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException(L.Text("Administrator permission is required.", "Windows yönetici izni gerekli."));
            using (var mutex = new Mutex(false, @"Global\Kablo.WifiEthernet.Change.v1"))
            {
                try
                {
                    if (!mutex.WaitOne(0)) throw new InvalidOperationException(L.Text("Another Kablo operation is in progress.", "Başka bir Kablo işlemi sürüyor."));
                }
                catch (AbandonedMutexException) { }
                try
                {
                    var sharing = new Sharing(new WindowsSystem());
                    if (args[0] == "--share") sharing.Start(wifi, lan);
                    else sharing.Stop(wifi, lan);
                }
                finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
    }

    internal sealed class Dashboard
    {
        internal readonly Window Window;
        readonly Button share, refresh, copy, language;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        NetworkView current;
        Peer peer = new Peer(Evidence.Waiting);
        bool changing, reading;

        T Item<T>(string name) where T : class { return (T)Window.FindName(name); }
        TextBlock Text(string name) { return Item<TextBlock>(name); }
        static Brush Ink(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }

        internal Dashboard()
        {
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Window = (Window)XamlReader.Load(xaml);
            Window.MaxHeight = SystemParameters.WorkArea.Height;
            Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
            share = Item<Button>("Share");
            refresh = Item<Button>("Refresh");
            copy = Item<Button>("Copy");
            language = Item<Button>("Language");
            Translate();
        }

        internal void Start()
        {
            Window.Loaded += async delegate { await Update(); timer.Start(); };
            Window.Closing += delegate(object sender, CancelEventArgs e)
            {
                if (changing) e.Cancel = true;
                else timer.Stop();
            };
            timer.Tick += async delegate { await Update(); };
            Window.KeyDown += async delegate(object o, KeyEventArgs e) { if (e.Key == Key.F5) await Update(); };
            language.Click += delegate
            {
                L.Toggle();
                Translate();
                if (current != null) Display(current, peer);
            };
            refresh.Click += async delegate { await Update(); };
            share.Click += async delegate { await Change(); };
            copy.Click += async delegate
            {
                string ip = peer.Address;
                if (ip == null) return;
                try
                {
                    Clipboard.SetText(ip);
                    copy.Content = L.Text("Copied", "Kopyalandı");
                    await Task.Delay(1800);
                    copy.Content = L.Text("Copy IP", "IP’yi kopyala");
                }
                catch (Exception) { MessageBox.Show(Window, L.Text("Clipboard unavailable. Wired IP ", "Pano kullanımda. Kablolu IP ") + ip, "Kablo"); }
            };
        }

        void Status(string title, string details, string color)
        {
            Text("Status").Text = title;
            Item<Ellipse>("StatusDot").Fill = Ink(color);
            Text("Details").Text = details;
        }

        void Translate()
        {
            Text("Header").Text = L.Text("Internet sharing for PS5", "PS5 için internet paylaşımı");
            Window.Title = "Kablo   •   " + Text("Header").Text;
            language.Content = L.Text("Türkçe", "English");
            Text("RefreshLabel").Text = L.Text("Refresh", "Yenile");
            share.ToolTip = L.Text("Windows will ask for administrator permission.", "Windows yönetici izni isteyecek.");
            copy.Content = L.Text("Copy IP", "IP’yi kopyala");
            Text("Setup").Text = L.Text("On your PS5", "PS5’te kurulum");
            Text("Step1").Text = L.Text("Start sharing, then select Set Up Wired LAN", "Paylaşımı açtıktan sonra Kablolu LAN Kur’u seç");
            Text("Help1").Text = L.Text("Settings   ›   Network   ›   Settings   ›   Set Up Internet Connection   ›   Set Up Wired LAN",
                "Ayarlar   ›   Ağ   ›   Ayarlar   ›   İnternet Bağlantısını Ayarla   ›   Kablolu LAN Kur");
            Text("Step2").Text = L.Text("Set IP Address Settings to Automatic", "IP adresi ayarlarını otomatik yap");
            Text("Help2").Text = L.Text("Use automatic DNS or your preferred DNS server. Select Connect and test the connection.",
                "DNS’i otomatik bırak veya kendi DNS sunucunu gir. Bağlan’ı seç ve bağlantıyı test et.");
            Text("Step3").Text = L.Text("Use the PS5’s wired IPv4 address for local transfers", "Yerel aktarım için PS5’in kablolu IPv4 adresini kullan");
            Text("Help3").Text = L.Text("Check it under Network   ›   Connection Status   ›   View Connection Status.",
                "Ağ   ›   Bağlantı Durumu   ›   Bağlantı Durumunu Görüntüle ekranından doğrula.");
            Text("Footer").Text = L.Text("Keep your PC awake and connected to Wi-Fi. Windows keeps sharing after you close Kablo.",
                "PC açık, uyanık ve Wi-Fi’a bağlı kalmalı. Kablo’yu kapatsan da Windows paylaşımı sürer.");
            Text("WifiSpeed").ToolTip = Text("Speed").ToolTip =
                L.Text("Windows link speed. Actual throughput varies.", "Windows bağlantı hızı. Gerçek aktarım hızı değişebilir.");
        }

        void SetPeer(Peer next, bool active)
        {
            if (next.Address != peer.Address) copy.Content = L.Text("Copy IP", "IP’yi kopyala");
            peer = next;
            bool found = next.Address != null;
            Item<Border>("AddressBar").Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            copy.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
            Text("Peer").Text = found ? next.Address : active ? L.Text("Waiting for IP", "IP bekleniyor") : L.Text("Wired LAN", "Kablolu LAN");
            Text("PeerAddress").Text = next.Address ?? "";
            Text("IpTitle").Text = found ? L.Text("PS5 wired IP", "PS5 kablolu IP") : L.Text("Waiting for PS5", "PS5 bekleniyor");
            Item<Ellipse>("IpDot").Fill = Ink(found && next.Source != Evidence.Cached ? "#88EAD9" : "#FFD483");
            string message;
            switch (next.Source)
            {
                case Evidence.Session:
                    message = L.Text("Active connection on the direct Ethernet cable.", "Doğrudan Ethernet kablosunda etkin bağlantı var.");
                    break;
                case Evidence.Recent:
                    message = L.Text("One device recently active on Ethernet. Confirm on the console.", "Kabloda tek cihaz etkin. Konsoldan doğrula.");
                    break;
                case Evidence.Cached:
                    Text("IpTitle").Text = L.Text("Last known IP", "Son görülen IP");
                    message = L.Text("Cached address. Verify it on your PS5 before connecting.", "Önbellekteki adresi bağlanmadan önce PS5’te doğrula.");
                    break;
                case Evidence.Ambiguous:
                    Text("IpTitle").Text = L.Text("Multiple addresses", "Birden fazla adres");
                    message = L.Text("Check View Connection Status on the console to identify its address.", "IP adresini PS5’in Bağlantı Durumu ekranından öğren.");
                    break;
                default:
                    message = L.Text("Connect via Wired LAN and run Test Internet Connection on your PS5.", "PS5’te kablolu LAN’a bağlan ve internet bağlantısını test et.");
                    break;
            }
            Text("Evidence").Text = message;
        }

        internal void Display(NetworkView v, Peer detected)
        {
            current = v;
            Nic wifi = v.Wifi, lan = v.Lan;
            string offline = L.Text("Offline", "Bağlı değil");
            Text("WifiIp").Text = wifi == null || !wifi.Up || !wifi.Preferred ? offline : wifi.Ip;
            Text("LanIp").Text = lan == null || !lan.Up || !lan.Preferred ? L.Text("Waiting for IP", "IP bekleniyor") : lan.Ip;
            Item<StackPanel>("WifiNode").ToolTip = wifi == null ? null : wifi.Name + "  •  " + wifi.Description;
            Item<StackPanel>("LanNode").ToolTip = lan == null ? null : lan.Name + "  •  " + lan.Description;
            Text("WifiSpeed").Text = wifi == null || !wifi.Up ? offline : wifi.SpeedLabel;
            Text("Speed").Text = lan == null || !lan.Up ? offline : lan.SpeedLabel;
            Item<Grid>("CableLine").Opacity = lan != null && lan.Up ? 1 : 0.18;
            SetPeer(v.Active ? detected : new Peer(Evidence.Waiting), v.Active);
            share.Background = Ink(v.Saved == null ? "#2356DD" : "#254071");
            Text("ActionLabel").Text = v.Saved == null ? L.Text("Start sharing", "Paylaşımı aç") :
                v.Active ? L.Text("Stop sharing", "Paylaşımı kapat") : L.Text("Restore settings", "Geri yükle");
            if (v.Saved != null)
            {
                share.IsEnabled = lan != null;
                string original = v.Saved.Auto ? L.Text("automatic IPv4", "otomatik IP ayarı") : v.Saved.Ip;
                if (!v.Active)
                    Status(L.Text("Ethernet backup saved", "Ethernet yedeği var"),
                        lan == null ? L.Text("Reconnect the original Ethernet adapter.", "Yedekteki kartı yeniden bağla.") :
                        L.Text("Sharing could not be verified. Restore the previous setting of " + original + ".",
                            "Paylaşım doğrulanamadı. Geri yüklenecek ayar " + original + "."), "#D48D11");
                else if (wifi == null || !wifi.Up || !wifi.HasGateway || wifi.Id != v.Saved.Source)
                    Status(L.Text("Wi-Fi disconnected", "Wi-Fi bağlantısı kesildi"),
                        L.Text("Sharing is configured. Reconnect your PC to Wi-Fi.", "Paylaşım ayarlı. Bilgisayarı tekrar Wi-Fi’a bağla."), "#D48D11");
                else if (v.Route != wifi.Index)
                    Status(L.Text("Internet route changed", "İnternet çıkışı değişti"),
                        L.Text("Kablo shares Wi-Fi. A VPN or another route may affect PS5 internet access.",
                            "Kablo Wi-Fi’ı paylaşıyor. VPN veya başka bir ağ PS5’in internet erişimini etkileyebilir."), "#D48D11");
                else
                    Status(L.Text("Internet sharing is on", "Windows paylaşımı açık"),
                        L.Text("Your PC shares Wi-Fi over Ethernet. Local transfers use the cable directly.",
                            "Bilgisayar Wi-Fi bağlantısını Ethernet’ten paylaşıyor. Yerel aktarım doğrudan kablodan geçer."), "#109A7D");
                return;
            }
            string block = v.BlockReason();
            share.IsEnabled = block == null;
            if (block != null) Status(L.Text("Check your connection", "Bağlantıyı kontrol et"), block, "#D48D11");
            else
            {
                string original = lan.Dhcp ? L.Text("automatic IPv4", "otomatik IP ayarı") : lan.Ip;
                Status(L.Text("Ready to share", "Paylaşım için hazır"),
                    L.Text("Windows may set Ethernet to " + v.Gateway + ". Stopping sharing restores " + original + ".",
                        "Windows, Ethernet’e " + v.Gateway + " adresini verebilir. Paylaşımı kapatınca " + original + " geri yüklenir."), "#4970E9");
            }
        }

        async Task Update()
        {
            if (changing || reading) return;
            reading = true;
            try
            {
                var result = await Task.Run(delegate
                {
                    var v = NetworkView.Read();
                    return Tuple.Create(v, Cable.Detect(v));
                });
                if (!changing) Display(result.Item1, result.Item2);
            }
            catch (Exception ex)
            {
                if (!changing)
                {
                    current = null;
                    share.IsEnabled = false;
                    SetPeer(new Peer(Evidence.Waiting), false);
                    Status(L.Text("Network unavailable", "Ağ bilgisi okunamadı"), ex.Message, "#D48D11");
                }
            }
            finally { reading = false; }
        }

        async Task Change()
        {
            if (changing || current == null) return;
            bool start = current.Saved == null;
            if (start && current.BlockReason() != null) return;
            Guid wifi = start ? current.Wifi.Id : current.Saved.Source;
            Guid lan = start ? current.Lan.Id : current.Saved.Target;
            var args = (start ? "--share " : "--restore ") + wifi.ToString("D") + " " + lan.ToString("D");
            changing = true;
            share.IsEnabled = refresh.IsEnabled = language.IsEnabled = copy.IsEnabled = false;
            Text("ActionLabel").Text = L.Text("Please wait…", "Bekle…");
            Status(start ? L.Text("Starting sharing", "Paylaşım açılıyor") : L.Text("Restoring settings", "Geri yükleniyor"),
                L.Text("Approve the Windows prompt and wait for verification.", "Windows izin penceresini onayla ve ağ ayarları doğrulanana kadar bekle."), "#4970E9");
            try
            {
                int exit = await Task.Run(delegate
                {
                    var info = new ProcessStartInfo {
                        FileName = Assembly.GetExecutingAssembly().Location,
                        WorkingDirectory = Environment.SystemDirectory, UseShellExecute = true,
                        Verb = "runas", Arguments = args
                    };
                    using (var process = Process.Start(info)) { process.WaitForExit(); return process.ExitCode; }
                });
                if (exit != 0 && exit != 10)
                    MessageBox.Show(Window, L.Text("Windows could not finish. Check your connection.", "Windows işlemi tamamlamadı. Ağ durumunu kontrol et."), "Kablo");
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) MessageBox.Show(Window, ex.Message, "Kablo");
            }
            catch (Exception ex) { MessageBox.Show(Window, ex.Message, "Kablo"); }
            finally
            {
                changing = false;
                refresh.IsEnabled = language.IsEnabled = copy.IsEnabled = true;
            }
            await Update();
        }
    }
}
