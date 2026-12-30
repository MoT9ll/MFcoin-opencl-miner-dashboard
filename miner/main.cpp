#include <CL/cl.h>
#include <curl/curl.h>
#include <openssl/sha.h>
#include <array>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <iostream>
#include <mutex>
#include <sstream>
#include <string>
#include <thread>
#include <vector>
static size_t write_cb(void* p, size_t s, size_t n, void* u) { ((std::string*)u)->append((char*)p, s * n); return s * n; }
static std::string rpc_post(CURL* c, const std::string& body) {
    std::string out;
    curl_easy_setopt(c, CURLOPT_POSTFIELDS, body.c_str());
    curl_easy_setopt(c, CURLOPT_POSTFIELDSIZE, (long)body.size());
    curl_easy_setopt(c, CURLOPT_WRITEDATA, &out);
    if (curl_easy_perform(c) != CURLE_OK) return "";
    return out;
}
static std::string jstr(const std::string& j, const std::string& k) {
    auto p = j.find("\"" + k + "\""); if (p == std::string::npos) return "";
    p = j.find(':', p); if (p == std::string::npos) return "";
    p = j.find('"', p); if (p == std::string::npos) return "";
    auto e = j.find('"', p + 1); return e == std::string::npos ? "" : j.substr(p + 1, e - p - 1);
}
static std::vector<uint8_t> hex2b(std::string h) {
    if (h.rfind("0x", 0) == 0) h = h.substr(2);
    std::vector<uint8_t> b(h.size() / 2);
    for (size_t i = 0; i < b.size(); ++i) b[i] = (uint8_t)std::stoul(h.substr(i * 2, 2), nullptr, 16);
    return b;
}
static std::string b2hex(const uint8_t* b, size_t n) {
    static const char* d = "0123456789abcdef"; std::string s = "0x";
    for (size_t i = 0; i < n; ++i) { s.push_back(d[b[i] >> 4]); s.push_back(d[b[i] & 15]); }
    return s;
}
static inline uint32_t rotr32(uint32_t x, uint32_t n) { return (x >> n) | (x << (32u - n)); }
static void calc_midstate(const uint32_t p[8], uint32_t m[8]) {
    static const uint32_t K8[8] = {0x428a2f98u,0x71374491u,0xb5c0fbcfu,0xe9b5dba5u,0x3956c25bu,0x59f111f1u,0x923f82a4u,0xab1c5ed5u};
    uint32_t a=0x6a09e667u,b=0xbb67ae85u,c=0x3c6ef372u,d=0xa54ff53au,e=0x510e527fu,f=0x9b05688cu,g=0x1f83d9abu,h=0x5be0cd19u;
    for(int i=0;i<8;++i){
        uint32_t S1=rotr32(e,6u)^rotr32(e,11u)^rotr32(e,25u), ch=(e&f)^((~e)&g), t1=h+S1+ch+K8[i]+p[i];
        uint32_t S0=rotr32(a,2u)^rotr32(a,13u)^rotr32(a,22u), maj=(a&b)^(a&c)^(b&c), t2=S0+maj;
        h=g; g=f; f=e; e=d+t1; d=c; c=b; b=a; a=t1+t2;
    }
    m[0]=a; m[1]=b; m[2]=c; m[3]=d; m[4]=e; m[5]=f; m[6]=g; m[7]=h;
}
std::mutex g_mtx;
std::string g_best, g_target;
std::atomic<uint64_t> g_gen{0};
std::atomic<bool> g_run{true};
void poller_thread() {
    CURL* c = curl_easy_init();
    struct curl_slist* hdrs = curl_slist_append(nullptr, "Content-Type: application/json");
    curl_easy_setopt(c, CURLOPT_URL, "http://127.0.0.1:9944");
    curl_easy_setopt(c, CURLOPT_HTTPHEADER, hdrs);
    curl_easy_setopt(c, CURLOPT_WRITEFUNCTION, write_cb);
    curl_easy_setopt(c, CURLOPT_TCP_KEEPALIVE, 1L);
    curl_easy_setopt(c, CURLOPT_TCP_NODELAY, 1L);
    curl_easy_setopt(c, CURLOPT_TIMEOUT, 3L);
    curl_easy_setopt(c, CURLOPT_CONNECTTIMEOUT, 2L);
    while (g_run.load()) {
        std::string r = rpc_post(c, "{\"id\":1,\"jsonrpc\":\"2.0\",\"method\":\"mfc_powWork\",\"params\":[]}");
        std::string bh = jstr(r, "bestHash"), tg = jstr(r, "target");
        if (!bh.empty() && !tg.empty()) {
            std::lock_guard<std::mutex> lk(g_mtx);
            if (bh != g_best || tg != g_target) { g_best = bh; g_target = tg; g_gen.fetch_add(1); }
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(60));
    }
}
int main() {
    std::cout.setf(std::ios::unitbuf);
    std::cout.setf(std::ios::unitbuf);
    cl_uint np = 0; clGetPlatformIDs(0, nullptr, &np);
    std::vector<cl_platform_id> plats(np); clGetPlatformIDs(np, plats.data(), nullptr);
    cl_device_id dev = nullptr;
    for (auto p : plats) if (clGetDeviceIDs(p, CL_DEVICE_TYPE_GPU, 1, &dev, nullptr) == CL_SUCCESS) break;
    char dname[128] = {0}; clGetDeviceInfo(dev, CL_DEVICE_NAME, sizeof(dname), dname, nullptr);
    std::cout << "GPU: " << dname << " (Early-Abort + CPU Midstate)\n";
    std::ifstream kf("C:\\mfcoin-gpu\\kernel_exact.cl");
    std::stringstream ss; ss << kf.rdbuf(); std::string src = ss.str();
    const char* sptr = src.c_str(); size_t slen = src.size();
    cl_int err = 0;
    cl_context ctx = clCreateContext(nullptr, 1, &dev, nullptr, nullptr, &err);
    cl_command_queue q = clCreateCommandQueue(ctx, dev, 0, &err);
    cl_program prog = clCreateProgramWithSource(ctx, 1, &sptr, &slen, &err);
    if (clBuildProgram(prog, 1, &dev, "-cl-std=CL2.0 -cl-mad-enable -cl-fast-relaxed-math", nullptr, nullptr) != CL_SUCCESS) {
        size_t lsz = 0; clGetProgramBuildInfo(prog, dev, CL_PROGRAM_BUILD_LOG, 0, nullptr, &lsz);
        std::string log(lsz, '\0'); clGetProgramBuildInfo(prog, dev, CL_PROGRAM_BUILD_LOG, lsz, &log[0], nullptr);
        std::cerr << log << "\n"; return 1;
    }
    cl_kernel krn = clCreateKernel(prog, "mineKernel", &err);
    cl_mem resBuf = clCreateBuffer(ctx, CL_MEM_READ_WRITE, 12, nullptr, &err);
    {
        uint32_t z[8]={0}, mz[8], tw0[8]={0x12345678u,0}; calc_midstate(z, mz);
        for(int i=0;i<8;++i) clSetKernelArg(krn,20+i,4,&mz[i]);
        uint32_t b0=0, b1=0, it1=1, o0[3]={0xffffffffu,0,0};
        clEnqueueWriteBuffer(q, resBuf, CL_TRUE, 0, 12, o0, 0, nullptr, nullptr);
        for(int i=0;i<8;++i){clSetKernelArg(krn,i,4,&z[i]);clSetKernelArg(krn,8+i,4,&tw0[i]);}
        clSetKernelArg(krn,16,4,&b0);clSetKernelArg(krn,17,4,&b1);clSetKernelArg(krn,18,4,&it1);clSetKernelArg(krn,19,sizeof(cl_mem),&resBuf);
        size_t g1=1; clEnqueueNDRangeKernel(q,krn,1,nullptr,&g1,nullptr,0,nullptr,nullptr);
        clEnqueueReadBuffer(q,resBuf,CL_TRUE,0,12,o0,0,nullptr,nullptr);
        if(o0[1]!=0x2c34ce1du){std::cerr<<"SELF-TEST FAILED\n";return 1;}
        std::cout<<"SELF-TEST PASSED: 0x2c34ce1d (100% Exact SHA-256)\n";
    }
    std::thread(poller_thread).detach();
    CURL* c = curl_easy_init();
    struct curl_slist* hdrs = curl_slist_append(nullptr, "Content-Type: application/json");
    curl_easy_setopt(c, CURLOPT_URL, "http://127.0.0.1:9944");
    curl_easy_setopt(c, CURLOPT_HTTPHEADER, hdrs);
    curl_easy_setopt(c, CURLOPT_WRITEFUNCTION, write_cb);
    curl_easy_setopt(c, CURLOPT_TCP_KEEPALIVE, 1L);
    curl_easy_setopt(c, CURLOPT_TCP_NODELAY, 1L);
    curl_easy_setopt(c, CURLOPT_TIMEOUT, 3L);
    const size_t gs = 10485760, ls = 64;
    const uint32_t sub_it = 16; // ~0.28 сек на шаг для мгновенного прерывания при смене блока
    uint64_t nonce = 0, totalHashes = 0, curGen = 0;
    std::string best, target;
    auto t0 = std::chrono::steady_clock::now();
    while (true) {
        uint64_t gen = g_gen.load();
        if (gen == 0) { std::this_thread::sleep_for(std::chrono::milliseconds(100)); continue; }
        if (gen != curGen) {
            std::lock_guard<std::mutex> lk(g_mtx);
            best = g_best; target = g_target; curGen = gen;
        }
        auto pb = hex2b(best), tb = hex2b(target);
        if (pb.size() != 32 || tb.size() != 32) { std::this_thread::sleep_for(std::chrono::milliseconds(100)); continue; }
        std::array<uint32_t, 8> pw, tw;
        for (int i = 0; i < 8; ++i) {
            pw[i] = ((uint32_t)pb[i*4]<<24)|((uint32_t)pb[i*4+1]<<16)|((uint32_t)pb[i*4+2]<<8)|pb[i*4+3];
            tw[i] = ((uint32_t)tb[i*4]<<24)|((uint32_t)tb[i*4+1]<<16)|((uint32_t)tb[i*4+2]<<8)|tb[i*4+3];
        }
        uint32_t ms[8]; calc_midstate(pw.data(), ms);
        for (int i = 0; i < 8; ++i) {
            clSetKernelArg(krn, i, 4, &pw[i]); clSetKernelArg(krn, 8+i, 4, &tw[i]); clSetKernelArg(krn, 20+i, 4, &ms[i]);
        }
        clSetKernelArg(krn, 18, 4, &sub_it); clSetKernelArg(krn, 19, sizeof(cl_mem), &resBuf);
        // До 16 микро-шагов по 0.28с с прерыванием при смене блока
        for (int step = 0; step < 32; ++step) {
            if (g_gen.load() != curGen) break;
            uint32_t out[3] = {0xffffffffu, 0, 0};
            clEnqueueWriteBuffer(q, resBuf, CL_FALSE, 0, 12, out, 0, nullptr, nullptr);
            uint32_t bLo = (uint32_t)(nonce & 0xffffffffULL), bHi = (uint32_t)(nonce >> 32);
            clSetKernelArg(krn, 16, 4, &bLo); clSetKernelArg(krn, 17, 4, &bHi);
            clEnqueueNDRangeKernel(q, krn, 1, nullptr, &gs, &ls, 0, nullptr, nullptr);
            clEnqueueReadBuffer(q, resBuf, CL_TRUE, 0, 12, out, 0, nullptr, nullptr);
            uint64_t stepH = (uint64_t)gs * sub_it;
            nonce += stepH; totalHashes += stepH;
            if (out[0] == 1u) {
                uint64_t win = ((uint64_t)out[2] << 32) | (uint64_t)out[1];
                uint8_t seal[8]; std::memcpy(seal, &win, 8);
                std::string shex = b2hex(seal, 8);
                std::string sub = rpc_post(c, "{\"id\":2,\"jsonrpc\":\"2.0\",\"method\":\"mfc_submitPowSeal\",\"params\":[\"" + best + "\",\"" + shex + "\"]}");
                bool ok = (sub.find("true") != std::string::npos);
                std::time_t now = std::time(nullptr); char tbuf[32]; std::strftime(tbuf, sizeof(tbuf), "%Y-%m-%d %H:%M:%S", std::localtime(&now));
                std::string msg = std::string(tbuf) + (ok ? " [ACCEPTED] " : " [STALE] ") + best + " seal=" + shex;
                std::cout << msg << "\n";
                std::ofstream lf("C:\\mfcoin-gpu\\blocks.log", std::ios::app); lf << msg << "\n";
                break;
            }
        }
        double dt = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
        if (dt >= 3.0) {
            std::cout << "Speed: " << (totalHashes / dt / 1e9) << " GH/s | Hashes: " << nonce << "\n";
            totalHashes = 0; t0 = std::chrono::steady_clock::now();
        }
    }
}




