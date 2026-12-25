<p align="center">
  <img src="docs/kablo.svg" width="100%" alt="Kablo · Internet sharing for PS5 on Windows x64">
</p>

<p align="center">
  <strong>Keep your PS5 online while transferring files over a direct Ethernet cable.</strong><br>
  <a href="#quick-start">Quick start</a> · <a href="#which-ip-should-i-use">Find the PS5 IP</a> · <a href="#build-from-source">Build</a> · <a href="#troubleshooting">Troubleshooting</a> · <a href="docs/README.tr.md">Türkçe</a>
</p>

Kablo shares your Windows PC’s Wi-Fi connection with a PS5 plugged directly into its Ethernet port. The console uses **one wired connection**. Local transfers stay on the cable. Windows forwards internet traffic over Wi-Fi using [Internet Connection Sharing](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ics/shared-connections).

<p align="center">
  <img src="docs/active.png" alt="Kablo showing an active Ethernet connection, the console IPv4 address and the Copy IP button" width="720"><br>
  <sub>Kablo 1.1 • The screenshots use example addresses rendered by the app.</sub>
</p>

## Quick start

**What you need** · Windows 10 or 11 x64 with .NET Framework 4.8, a Wi-Fi connection, one physical Ethernet adapter connected to the console and an Ethernet cable. Administrator approval is required to change sharing.

1. **Connect the PC.** Join your home Wi-Fi, turn on the PS5 and connect the two devices directly with an Ethernet cable. Finish any transfers first. The Ethernet address can change during setup.
2. **Open Kablo.** If you have the source code, [build the executable](#build-from-source) first. Run `Kablo.exe`, check the two adapters and click **Start sharing**. Approve the Windows prompt and wait for **Internet sharing is on**.
3. **Set up the PS5.** Go to **Settings → Network → Settings → Set Up Internet Connection → Set Up Wired LAN**. Use **Automatic** for the IP address. Leave DNS automatic or enter your preferred DNS server in the wired profile. Choose **Connect**. [PlayStation’s wired setup guide](https://www.playstation.com/en-us/support/connectivity/internet-connect-playstation/)
4. **Check both connections.** Run **Test Internet Connection** on the PS5. In Kablo, select **Copy IP** and use that address in your local transfer app. Kablo handles networking. You still need your usual transfer software.

> [!TIP]
> Keep the PC awake and connected to Wi-Fi. You can close the Kablo window while Windows continues sharing. To return to your original PC settings, reopen Kablo and choose **Stop sharing**.

<details>
<summary><strong>Preview the first launch and the Turkish interface</strong></summary>

| Ready to share | Turkish interface |
|:---:|:---:|
| [![Start sharing on Windows](docs/ready.png)](docs/ready.png) | [![Kablo in Turkish](docs/turkish.png)](docs/turkish.png) |

English is the default. Select **Türkçe** or **English** in the top bar to switch. Kablo remembers the selection for the current Windows user.

</details>

## Which IP should I use?

| Example shown above | What it belongs to | Use in a transfer app |
|---|---|---|
| `192.168.1.24` | PC on home Wi-Fi | No |
| `192.168.137.1` | PC Ethernet gateway | No |
| **`192.168.137.42`** | **PS5 on the direct cable** | **Use your console’s actual address** |

Kablo checks the PC’s connection and neighbor tables every two seconds while sharing is active. It prioritizes an established local connection and recent Ethernet activity over stale entries. It sends no discovery packets. Press **F5** for an immediate refresh.

- **PS5 wired IP** means Kablo found a single peer on the direct link. It assumes the connected device is your console.
- **Last known IP** means Windows only has a cached address. Confirm it on the PS5.
- **Waiting for PS5** or **Multiple addresses** means there is no unique address to copy. On your PS5, open **Settings → Network → Connection Status → View Connection Status**. Run the internet test to generate traffic, then refresh.

## Build from source

Use a Windows x64 PC with **.NET Framework 4.8** and the **.NET Framework 4.8 SDK**. The build uses the Windows SDK’s x64 `TlbImp.exe` and the framework’s C# compiler. It requires no NuGet downloads.

From the project directory in PowerShell, run

```powershell
.\build.ps1 -Test
.\build\Kablo.exe
```

The portable output is **`build\Kablo.exe`**. Only this file is required on a compatible target PC. The SDK may emit TI3015 for an unused COM method. Kablo reads adapter properties via [INetSharingManager](https://learn.microsoft.com/en-us/windows/win32/api/netcon/nf-netcon-inetsharingmanager-get_netconnectionprops).

| Command | Purpose |
|---|---|
| `.\build.ps1` | Build the app and read-only inspector |
| `.\build.ps1 -Test` | Run simulated sharing, rollback, IP selection and UI checks |
| `.\build.ps1 -Screenshots` | Run checks and render the example screenshots into `docs` |
| `.\build\Inspect.exe` | Print local adapter and sharing details without changing settings |

## Troubleshooting

<details>
<summary><strong>Does a Windows VPN cover my PS5?</strong></summary>

Kablo shares the physical Wi-Fi adapter. Starting a VPN on Windows does not guarantee that the console uses the tunnel. VPN clients can change routes or block forwarding. Kablo warns when the IPv4 route it checks leaves Wi-Fi. It cannot verify the PS5’s public IP. For a predictable VPN path, use a router that supports VPN clients and route the console through it. [Windows VPN routing](https://learn.microsoft.com/en-us/windows/security/operating-system-security/network-security/vpn/vpn-routing)

</details>

<details>
<summary><strong>Why do downloads and local transfers run at different speeds?</strong></summary>

The displayed speeds are link rates reported by Windows. PS5 downloads depend on the laptop’s Wi-Fi, the internet service and the remote server. Direct transfers depend on Ethernet, storage and transfer software. If the laptop’s Wi-Fi is a bottleneck, wire both devices to the same gigabit router or to a gigabit switch connected to the router. That setup works independently of Kablo.

</details>

<details>
<summary><strong>Sharing will not start, or the PS5 has no internet</strong></summary>

Check Wi-Fi access on the PC. Disable any mobile hotspot you no longer need. Connect only one physical Ethernet adapter to the PS5. An existing share, an Ethernet gateway, multiple Ethernet IPv4 addresses or an overlapping subnet can block setup. Kablo protects those settings.

If Windows sharing is on, reconnect the PS5’s wired profile with automatic IP settings. Confirm that the PS5 gateway matches the PC Ethernet address. Check your DNS settings if the console gets an IP but cannot resolve names. A second layer of NAT can affect multiplayer connectivity.

</details>

<details>
<summary><strong>What changes on my PC? How do I undo them?</strong></summary>

Kablo saves the Ethernet IPv4 and DNS configuration under `HKLM\SOFTWARE\Kablo\Sharing` before changing Windows sharing. It checks the adapter identities and sharing roles, and attempts rollback if setup fails. **Stop sharing** restores the saved settings. If a change was interrupted, reconnect the original adapters and use **Restore settings**. The backup remains available until restoration is verified.

Language preference lives under `HKCU\Software\Kablo`. Kablo does not upload diagnostics. The optional inspector prints local network information, so redact it before posting publicly.

</details>

---

<sub>Independent Windows utility. PlayStation and PS5 are trademarks of their respective owners. This project is unaffiliated with Sony Interactive Entertainment.</sub>
