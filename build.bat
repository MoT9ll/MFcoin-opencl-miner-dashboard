@echo off
echo [1/2] Building OpenCL C++ Miner...
g++ -O3 -std=c++17 miner\main.cpp -o mfcoin-miner.exe -lOpenCL -lcurl -lssl -lcrypto
echo [2/2] Building Solo Mining Command Center...
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /optimize+ /out:MFCoinDashboard.exe dashboard\MfcDashboard.cs /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Numerics.dll
echo Done!
pause
