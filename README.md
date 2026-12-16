<div align="center">

<p align="center">
  <img src="docs/assets/banner.png" alt="Sahand Nama Header Banner" width="100%" style="border-radius: 12px; box-shadow: 0 10px 30px rgba(0,0,0,0.35); margin-bottom: 20px;" />
</p>

# 🖼️ Sahand Nama | BingWallpaperPro (v1.9.0)

<p align="center">
  <b>Comprehensive Enterprise Windows Wallpaper & Lock Screen Automation Platform with Frosted Glass Desktop Widget, Weather Telemetry & Self-Healing Diagnostics</b>
  <br />
  <i>Designed & developed by Sahand Electronic Solutions Co. (<a href="https://irres.ir">irres.ir</a>)</i>
</p>

<p align="center">
  <a href="README.fa.md"><b>🇮🇷 مطالعه به زبان فارسی (Persian)</b></a> •
  <a href="#-direct-downloads"><b>Downloads</b></a> •
  <a href="#-features"><b>Features</b></a> •
  <a href="#-architecture"><b>Architecture</b></a> •
  <a href="#-quick-start"><b>Quick Start</b></a>
</p>

<p align="center">
  <a href="https://github.com/taimazus/SetWinWallpaper/releases/latest">
    <img src="https://img.shields.io/github/v/release/taimazus/SetWinWallpaper?color=52d1b2&label=Latest%20Release&style=for-the-badge" alt="Latest Release" />
  </a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20%7C%20Server-0078D6?style=for-the-badge&logo=windows&logoColor=white" alt="Windows" />
  <img src="https://img.shields.io/badge/C%23-.NET%2010-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET" />
  <img src="https://img.shields.io/badge/Architecture-x64%20Standalone-orange?style=for-the-badge" alt="x64 Standalone" />
  <img src="https://img.shields.io/badge/License-MIT-green?style=for-the-badge" alt="MIT License" />
</p>

</div>

---

## 📥 Direct Downloads

You can run Sahand Nama out of the box with zero runtime dependencies (bundled self-contained .NET runtime):

| Package Type | GitHub Direct Download Link | Size | Recommended For |
| :--- | :--- | :---: | :--- |
| 🚀 **Standalone Executable (EXE)** | [**Download SahandNama-v1.9.0-win-x64.exe**](https://github.com/taimazus/SetWinWallpaper/releases/download/v1.9.0/SahandNama-v1.9.0-win-x64.exe) | See release assets | 1-Click instant launch without installation |
| 📦 **Portable ZIP Archive** | [**Download SahandNama-v1.9.0-win-x64.zip**](https://github.com/taimazus/SetWinWallpaper/releases/download/v1.9.0/SahandNama-v1.9.0-win-x64.zip) | See release assets | Complete bundle with PowerShell automation scripts & docs |
| 🔐 **SHA-256 Checksums** | [**Download SHA256SUMS.txt**](https://github.com/taimazus/SetWinWallpaper/releases/download/v1.9.0/SHA256SUMS.txt) | — | Verify downloaded release assets |
| 🏷️ **All Releases** | [**View GitHub Releases**](https://github.com/taimazus/SetWinWallpaper/releases) | — | Full changelog & release history |

---

## 🌟 Overview

**Sahand Nama** (formerly BingWallpaperPro) is an enterprise-grade Windows desktop customization suite. It automatically retrieves ultra-high-definition wallpapers (up to 4K / 3840px) from global photography and space archives, manages lock screens and Windows Spotlight, renders an elegant acrylic/frosted-glass widget with live weather, and provides 1-click self-healing repair routines for broken Windows Spotlight setups.

```mermaid
graph LR
    subgraph Sources ["Curated Global Image Sources"]
        B["Bing & Bing Global"]
        IR["Iran Beautiful Landscapes"]
        W4K["Wallhaven 4K Archives"]
        ART["Chicago Art Institute & Open Media"]
        GEO["Wildlife & Geographic Archives"]
        N["NASA Image of the Day"]
        H["ESA / Hubble & James Webb"]
    end
    
    subgraph Engine ["Sahand Nama Central Hub"]
        Core["High-Speed Caching, Color Palette & GPU Renderer"]
    end
    
    subgraph Outputs ["Features & System Integration"]
        D["Multi-Monitor Desktop Sync"]
        L["Lock Screen & Spotlight"]
        WID["Frosted Glass Desktop Widget"]
        CLR["Dynamic Windows Accent Sync"]
        HK["Global Hotkeys (Win+Alt+W)"]
        TRY["Silent System Tray Integration"]
    end

    Sources --> Core --> Outputs
```

---

## ✨ Features

- 🛰️ **Multi-Source 4K Fetching**: Automatic rotation across Bing, NASA, Wallhaven, USGS, and national heritage photography.
- 🖥️ **Multi-Monitor Awareness**: Distinct or synchronized wallpaper management across multi-display workstations.
- 🪟 **Frosted Glass Acrylic Widget**: Interactive weather with a four-day forecast, sunrise/sunset, UV, optional air quality, and configurable refresh interval/transparency.
- 📊 **Hardware Card**: CPU, memory, battery, system-drive space, and network rates with adjustable sampling, independent detail visibility, and card transparency.
- 🖼️ **Wallpaper Card**: Preview and metadata, archive navigation, favorites, validated source links, last-run status, and pause/resume controls for scheduled updates.
- 🔄 **Full Widget Refresh**: Refreshes clock, calendar, hardware, wallpaper, and weather from the widget or system-tray menu.
- 🎨 **Adaptive Accent Color Sync**: Automatically synchronizes the Windows accent color with the dominant color palette of the current wallpaper.
- 🛠️ **Windows Spotlight Self-Healing**: Diagnoses and automatically resets corrupted Windows Spotlight assets and registry configurations.
- ⚡ **Zero-Overhead Native Performance**: Built in high-performance C# with low CPU/RAM footprint.

---

## 🚀 Quick Start (Development & Building)

### Prerequisites
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download)
- Visual Studio 2022 or VS Code with C# Dev Kit

### Build from Source
```bash
git clone https://github.com/taimazus/SetWinWallpaper.git
cd SetWinWallpaper
dotnet restore
dotnet build -c Release
```

### Run Tests
```bash
dotnet run --project SahandNama.Tests/SahandNama.Tests.csproj
```

---

## 📄 License

Distributed under the **MIT License**. See [`LICENSE`](LICENSE) for terms.

---

<div align="center">
  <sub>Developed by <a href="https://irres.ir">Sahand Electronic Solutions Co.</a> • Maintainer <a href="https://github.com/taimazus">Taimaz</a></sub>
</div>
