using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace MakuTweakerNew
{
    public static unsafe class GpuBenchmark
    {
        private const string ComputeShaderCode = @"
RWStructuredBuffer<uint> data : register(u0);
[numthreads(64,1,1)]
void CSMain(uint3 id : SV_DispatchThreadID)
{
    uint idx = id.x;
    uint v = data[idx];
    for (int i = 0; i < 512; i++)
    {
        v = v * 1664525u + 1013904223u;
        v ^= v >> 13;
        v = v * 22695477u + 1u;
        v ^= v << 7;
    }
    data[idx] = v;
}";

        private const string CopyShaderCode = @"
StructuredBuffer<uint> src : register(t0);
RWStructuredBuffer<uint> dst : register(u0);
[numthreads(64,1,1)]
void CSMain(uint3 id : SV_DispatchThreadID)
{
    uint idx = id.x;
    dst[idx] = src[idx] ^ 0x5A5A5A5Au;
}";

        private static string LuidString(Vortice.Luid luid) =>
            $"luid_0x{(uint)luid.HighPart:x8}_0x{luid.LowPart:x8}".ToLowerInvariant();

        public static List<(string name, string luid)> GetAdapters()
        {
            var list = new List<(string, string)>();
            try
            {
                using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
                for (uint i = 0; ; i++)
                {
                    if (factory.EnumAdapters1(i, out IDXGIAdapter1 adapter).Failure) break;
                    var desc = adapter.Description1;
                    string name = desc.Description?.Trim() ?? $"GPU {i + 1}";
                    if (!name.Contains("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase))
                        list.Add((name, LuidString(desc.Luid)));
                    adapter.Dispose();
                }
            }
            catch { }
            return list;
        }

        public static Task<GpuBenchmarkResult> RunAsync(string preferredLuid = "", IProgress<string> progress = null)
        {
            return Task.Run(() =>
            {
                var res = new GpuBenchmarkResult();
                try
                {
                    IDXGIAdapter1 selected = null;
                    string selectedName = "";
                    using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
                    for (uint i = 0; ; i++)
                    {
                        if (factory.EnumAdapters1(i, out IDXGIAdapter1 adapter).Failure) break;
                        var d = adapter.Description1;
                        string name = d.Description?.Trim() ?? "";
                        bool isBasic = name.Contains("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase);
                        bool match = !string.IsNullOrEmpty(preferredLuid) && LuidString(d.Luid) == preferredLuid;
                        if (!isBasic && (selected == null || match))
                        {
                            selected?.Dispose();
                            selected = adapter;
                            selectedName = name;
                            if (match) break;
                        }
                        else adapter.Dispose();
                    }
                    if (selected == null) { res.Error = "GPU not found"; return res; }
                    res.AdapterName = selectedName;

                    D3D11.D3D11CreateDevice(selected, DriverType.Hardware, DeviceCreationFlags.None,
                        new[] { FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 },
                        out ID3D11Device device, out FeatureLevel level, out ID3D11DeviceContext context);
                    using (device)
                    using (context)
                    {
                        byte[] csBytecode = Array.Empty<byte>(), cpBytecode = Array.Empty<byte>();
                        try
                        {
                            csBytecode = Compiler.Compile(ComputeShaderCode, "CSMain", "compute.hlsl", "cs_5_0").ToArray();
                            cpBytecode = Compiler.Compile(CopyShaderCode, "CSMain", "copy.hlsl", "cs_5_0").ToArray();
                        }
                        catch { }
                        if (csBytecode.Length == 0 || cpBytecode.Length == 0)
                        { res.Error = "Shader compilation failed"; return res; }

                        using var csCompute = device.CreateComputeShader(csBytecode, null);
                        using var csCopy = device.CreateComputeShader(cpBytecode, null);
                        {
                            const int count = 1 << 20; // 4 MB
                            using var buf = device.CreateBuffer((uint)(count * 4),
                                BindFlags.UnorderedAccess | BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None,
                                ResourceOptionFlags.BufferStructured, 4);
                            using var bufUav = device.CreateUnorderedAccessView(buf);
                            using var bufSrv = device.CreateShaderResourceView(buf);
                            var init = Enumerable.Range(0, count).Select(i => (uint)i).ToArray();
                            context.UpdateSubresource(init, buf);
                            using var staging = device.CreateBuffer((uint)16, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read, ResourceOptionFlags.None, 0);

                            double totalGFlops = 0;
                            for (int run = 0; run < 3; run++)
                            {
                                progress?.Report("compute");
                                var sw = Stopwatch.StartNew();
                                for (int iter = 0; iter < 8; iter++)
                                {
                                    context.CSSetShader(csCompute);
                                    context.CSSetUnorderedAccessView(0, bufUav, 0);
                                    context.Dispatch(count / 64, 1, 1);
                                }
                                context.CopyResource(staging, buf);
                                context.Map(staging, MapMode.Read);
                                context.Unmap(staging, 0);
                                sw.Stop();
                                double ops = 8.0 * count * 512.0 * 12.0;
                                totalGFlops += ops / sw.Elapsed.TotalSeconds / 1e9;
                            }
                            double gflopsAvg = totalGFlops / 3.0;
                            res.ComputeGFlops = gflopsAvg;

                            const int bwBytes = 128 * 1024 * 1024;
                            const int bwCount = bwBytes / 4;
                            using var srcBuf = device.CreateBuffer((uint)bwBytes, BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4);
                            using var dstBuf = device.CreateBuffer((uint)bwBytes, BindFlags.UnorderedAccess, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4);
                            using var srcSrv = device.CreateShaderResourceView(srcBuf);
                            using var dstUav = device.CreateUnorderedAccessView(dstBuf);
                            double totalBw = 0;
                            for (int run = 0; run < 3; run++)
                            {
                                progress?.Report("memory");
                                var sw = Stopwatch.StartNew();
                                for (int iter = 0; iter < 4; iter++)
                                {
                                    context.CSSetShader(csCopy);
                                    context.CSSetShaderResource(0, srcSrv);
                                    context.CSSetUnorderedAccessView(0, dstUav, 0);
                                    context.Dispatch(bwCount / 64, 1, 1);
                                }
                                context.CopyResource(staging, dstBuf);
                                context.Map(staging, MapMode.Read);
                                context.Unmap(staging, 0);
                                sw.Stop();
                                totalBw += (4.0 * bwBytes * 2.0) / sw.Elapsed.TotalSeconds / 1e9;
                            }
                            res.MemoryBandwidthGBs = totalBw / 3.0;

                            double computeScore = Math.Round(Math.Clamp(gflopsAvg / 40.0, 0, 100), 1);
                            double bwScore = Math.Round(Math.Clamp(res.MemoryBandwidthGBs / 6.0, 0, 100), 1);
                            res.ComputeScore = computeScore;
                            res.AverageScore = Math.Round((computeScore + bwScore) / 2.0, 1);
                            res.Success = true;
                        }
                    }
                    selected.Dispose();
                }
                catch (Exception ex)
                {
                    res.Error = ex.Message;
                }
                return res;
            });
        }
    }
}
