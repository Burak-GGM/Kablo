<p align="center">
  <img src="kablo.svg" width="100%" alt="Kablo · Windows üzerinden PS5 için internet paylaşımı">
</p>

<p align="center"><strong>PS5 internete bağlı kalırken doğrudan Ethernet kablosuyla dosya aktar.</strong><br>
<a href="../README.md">English</a> · <a href="#kurulum">Kurulum</a> · <a href="#sorun-giderme">Sorun giderme</a></p>

Kablo, Windows bilgisayarının Wi-Fi bağlantısını Ethernet kablosuyla bağlı PS5’e paylaşır. PS5 yalnızca kablolu LAN bağlantısını kullanır. Yerel aktarım doğrudan kablodan, internet trafiği ise bilgisayarın Wi-Fi bağlantısından geçer.

<p align="center">
  <img src="turkish.png" width="720" alt="Kablo’nun Türkçe ekranında PS5’in kablolu IP adresi ve kopyalama düğmesi"><br>
  <sub>Uygulamadan alınan görüntüde örnek IP adresleri kullanıldı.</sub>
</p>

## Kurulum

1. Windows 10 veya 11 x64 bilgisayarını Wi-Fi’a bağla. PS5’i aç ve Ethernet kablosunu doğrudan bilgisayara tak. IP adresi değişebileceği için önce devam eden aktarımları tamamla.
2. **Kablo.exe** dosyasını aç. İlk açılışta arayüz İngilizcedir. Üstten **Türkçe** seçeneğine bas. Dil tercihin kaydedilir.
3. **Paylaşımı aç** düğmesini kullan ve Windows yönetici iznini onayla. **Windows paylaşımı açık** mesajını bekle.
4. PS5’te **Ayarlar → Ağ → Ayarlar → İnternet Bağlantısını Ayarla → Kablolu LAN Kur** yolunu izle. IP adresini otomatik yap. DNS’i otomatik bırakabilir veya kablolu profilde kendi DNS sunucunu seçebilirsin. **Bağlan** düğmesine bas. [PlayStation kurulum kılavuzu](https://www.playstation.com/tr-tr/support/connectivity/internet-connect-playstation/)
5. PS5’te **İnternet Bağlantısını Test Et** işlemini çalıştır. Kablo’da **IP’yi kopyala** düğmesiyle konsolun kablolu adresini al ve yerel aktarım uygulamana gir. Kablo ağ bağlantısını yönetir. Dosyaları kendi aktarım yazılımınla gönderirsin.

> [!TIP]
> Kablo penceresini kapatabilirsin. Bilgisayar açık, uyanık ve Wi-Fi’a bağlı kalmalı. Önceki Ethernet ayarlarına dönmek için **Paylaşımı kapat** düğmesine bas.

## Sorun giderme

| Durum | Ne yapabilirsin? |
|---|---|
| Adres görünmüyor | PS5’te **Ağ → Bağlantı Durumu → Bağlantı Durumunu Görüntüle** ekranına bak. Bağlantıyı test edip uygulamada **F5** tuşuna bas. |
| Son görülen IP | Adres önbellekte kalmış olabilir. Konsol ekranından doğrula. |
| Birden fazla adres | Kablo, yanlış adresi kopyalamamak için tek bir adres seçmez. Doğrudan kabloyu kontrol et. |
| İnternet yavaş | Bilgisayarın Wi-Fi hızı sınırlayıcı olabilir. Uygulama bağlantı hızlarını gösterir. Gerçek indirme ve aktarım hızları farklıdır. |
| Windows’ta VPN açık | Kablo fiziksel Wi-Fi kartını paylaşır. PS5 trafiğinin VPN üzerinden geçtiğini garanti etmez. |
| İşlem yarıda kaldı | Aynı ağ kartlarını bağla. **Geri yükle** ile önceki Ethernet IPv4 ve DNS ayarlarına dön. |

Kablo, Windows’un yerel bağlantı kayıtlarını iki saniyede bir okur. Doğrudan kablodaki tek cihazın PS5 olduğunu varsayar. Ağ taraması yapmaz. Yedek bilgisayarda saklanır ve geri yükleme doğrulandıktan sonra temizlenir.

## Kaynak koddan derleme

.NET Framework 4.8 ve .NET Framework 4.8 SDK kurulu bir Windows x64 bilgisayarında proje klasörünü PowerShell ile açıp aşağıdaki komutları çalıştır.

```powershell
.\build.ps1 -Test
.\build\Kablo.exe
```

Çalıştırmak için uyumlu bir bilgisayarda yalnızca `build\Kablo.exe` dosyası yeterli. [Derleme ve test ayrıntıları](../README.md#build-from-source)
