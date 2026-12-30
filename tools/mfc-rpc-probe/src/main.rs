use num_bigint::BigUint;
use serde_json::{json, Value};
use std::env;
fn rpc_call(client: &reqwest::blocking::Client, url: &str, method: &str, params: Value) -> Result<Value, String> {
    let body = json!({ "id": 1, "jsonrpc": "2.0", "method": method, "params": params });
    let res: Value = client.post(url).json(&body).send().map_err(|e| e.to_string())?.json().map_err(|e| e.to_string())?;
    if let Some(err) = res.get("error") { return Err(err.to_string()); }
    Ok(res["result"].clone())
}
fn decode_scale_free_balance(hex_str: &str) -> Option<f64> {
    let raw = hex_str.strip_prefix("0x")?;
    if raw.len() < 64 { return None; }
    let mut bytes = [0u8; 16];
    for i in 0..16 {
        bytes[i] = u8::from_str_radix(&raw[32 + i * 2..32 + i * 2 + 2], 16).ok()?;
    }
    let free = u128::from_le_bytes(bytes);
    Some((free as f64) / 1e12)
}
fn main() {
    let url = env::args().nth(1).unwrap_or_else(|| "http://127.0.0.1:9944".to_string());
    let client = reqwest::blocking::Client::new();
    let health = rpc_call(&client, &url, "system_health", json!([])).unwrap_or_else(|e| { eprintln!("Node offline ({}): {}", url, e); std::process::exit(1); });
    let header = rpc_call(&client, &url, "chain_getHeader", json!([])).expect("Header failed");
    let work = rpc_call(&client, &url, "mfc_powWork", json!([])).expect("PoW RPC failed");
    let block_hex = header["number"].as_str().unwrap_or("0x0").trim_start_matches("0x");
    let block_num = u64::from_str_radix(block_hex, 16).unwrap_or(0);
    let target_hex = work["target"].as_str().unwrap_or("0x0").trim_start_matches("0x");
    let target = BigUint::parse_bytes(target_hex.as_bytes(), 16).unwrap_or_default();
    let max_u256 = BigUint::from(1u8) << 256;
    let diff_th = if target > BigUint::from(0u8) {
        let diff: BigUint = &max_u256 / &target;
        diff.to_string().parse::<f64>().unwrap_or(0.0) / 1e12
    } else { 0.0 };
    println!("MFCoin 2.0 Node RPC Probe ({})", url);
    println!("  Peers:      {} (syncing: {})", health["peers"], health["isSyncing"]);
    println!("  Best Block: #{}", block_num);
    println!("  Difficulty: {:.2} TH", diff_th);
    if let Some(storage_key) = env::args().nth(2) {
        if let Ok(val) = rpc_call(&client, &url, "state_getStorage", json!([storage_key])) {
            if let Some(hex) = val.as_str() {
                if let Some(mfc) = decode_scale_free_balance(hex) {
                    println!("  Balance:    {:.6} MFC", mfc);
                }
            }
        }
    }
}


