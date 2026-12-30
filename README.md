# MFCoin 2.0 - High-Speed OpenCL Solo Miner & Command Center
Open-source C++/OpenCL SHA-256 solo miner and Windows All-in-One monitoring dashboard built for **MFCoin 2.0 (Main Net MFC20)** and tuned for AMD Radeon GPUs (RDNA1/RDNA2, e.g. RX 5700 XT).
## Key Features
### 1. C++ / OpenCL Solo Miner (`miner/`)
- **CPU Midstate Precalculation:** Computes the first 8 rounds of SHA-256 on the CPU so the GPU only evaluates the remaining rounds per nonce, cutting GPU ALU work nearly in half.
- **Native AMD `bitselect()` Kernel (`kernel_exact.cl`):** Uses hardware ternary bit-selection instructions on RDNA architectures (~4.0+ GH/s at ~98W on RX 5700 XT).
- **Early-Abort Polling (~42 ms batches):** Dedicated RPC poller thread (`TCP_NODELAY`) aborts stale GPU batches immediately when `mfc_powWork` updates on 6-second blocks.
- **Built-in OpenSSL Self-Test:** Verifies OpenCL SHA-256 output against OpenSSL on startup (`SELF-TEST PASSED`).
### 2. Solo Mining Command Center (`dashboard/MfcDashboard.cs`)
- **Live Telemetry & ADL2 Sensors:** Real-time hashrate chart, efficiency (MH/W), GPU Edge/HotSpot temperatures, power draw, and CPU load.
- **WSL2 Node Integration & Watchdog 24/7:** Monitors local Substrate node (`system_health`, `chain_getHeader`, `mfc_powWork`), tracks confirmed on-chain balance via `state_getStorage`, logs `[ACCEPTED]` / `[STALE]` blocks, and supports clean WSL2 start/stop lifecycle.
## Quick Build
### Miner (Windows / MSYS2 / MinGW-w64)
```bash
g++ -O3 -std=c++17 miner/main.cpp -o mfcoin-miner.exe -lOpenCL -lcurl -lssl -lcrypto
```
### Dashboard (Windows .NET Framework 4.x)
1. Replace `YOUR_WSL_USER` and `YOUR_SYSTEM_ACCOUNT_STORAGE_KEY` in `dashboard/MfcDashboard.cs`.
2. Compile with built-in C# compiler:
```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /optimize+ /out:MFCoinDashboard.exe dashboard\MfcDashboard.cs /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Numerics.dll
```
## License
MIT

### 3. Rust Node RPC Probe (`tools/mfc-rpc-probe/`)
Lightweight Rust CLI utility querying local Substrate JSON-RPC (`system_health`, `chain_getHeader`, `mfc_powWork`, `state_getStorage`) and decoding SCALE-encoded free balances:
```bash
cd tools/mfc-rpc-probe && cargo run -- http://127.0.0.1:9944
```
### 4. Windows + WSL2 Setup Guide (`docs/WSL2-SETUP.md`)
Step-by-step instructions for 24/7 WSL2 background node operation (`vmIdleTimeout=-1`), P2P port forwarding (`30333`), and `build.bat` one-click compilation.
