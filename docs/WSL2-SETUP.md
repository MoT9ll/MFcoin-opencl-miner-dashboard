# Running an MFCoin 2.0 Solo Node on Windows + WSL2 (24/7 Guide)
## 1. Prevent WSL2 from Sleeping (`%USERPROFILE%\.wslconfig`)
Create or edit `C:\Users\<YourUser>\.wslconfig` so Windows does not suspend the background node when terminal windows close:
```ini
[wsl2]
memory=3GB
processors=4
swap=0
vmIdleTimeout=-1
```
Apply changes with `wsl --shutdown`.
## 2. Node Startup Loop (`start.sh` & `start_bg.sh`)
```bash
#!/bin/bash
# start.sh - auto-restart wrapper with stale LOCK cleanup
cd ~/mfcoin-2
while true; do
    find ./mfcoin-miner-data -name 'LOCK' -exec rm -f {} + 2>/dev/null || true
    rm -rf ./mfcoin-miner-data/chains/*/txpool* 2>/dev/null || true
    ./target/release/solochain-template-node \
      --validator \
      --pow-mining-threads 0 \
      --chain chain-spec-raw.json \
      --base-path ./mfcoin-miner-data \
      --state-pruning 64 \
      --db-cache 1024 \
      --rpc-methods safe \
      --no-mdns --no-prometheus --no-telemetry \
      --pow-payout-account YOUR_ACCOUNT_ID_HEX \
      --bootnodes \
        /ip4/132.243.165.2/tcp/30464/ws/p2p/12D3KooWNo4VnGRSA8NPX9j2NGg7mRktHD9Ha5BCck9zWJYUJaae \
        /ip4/213.207.149.6/tcp/30464/ws/p2p/12D3KooWQXjywsSggq4jHvZS7d3pARwB3iw9iWyg318rHjVVLtQL \
        /ip4/108.61.91.124/tcp/30333/ws/p2p/12D3KooWK5hnSWk2CHDTu6q5oWFnZg1gxx1D4UsY2KN8YfYYcpt2
    sleep 2
done
```
## 3. Forward P2P Port `30333` to WSL2 (Run as Administrator)
```powershell
$wslIp = (wsl -d Ubuntu -e hostname -I).Trim().Split(' ')[0]
netsh interface portproxy delete v4tov4 listenport=30333 listenaddress=0.0.0.0
netsh interface portproxy add v4tov4 listenport=30333 listenaddress=0.0.0.0 connectport=30333 connectaddress=$wslIp
```

