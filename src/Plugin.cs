using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace NatsunoAtoNoMosaic
{
    /// <summary>
    /// ナツノアト ～年上幼なじみとの田舎暮らし～ 去码插件。
    ///
    /// 原理：游戏用一个自定义着色器 Custom/MosaicCensorSimple 做马赛克，
    /// 靠材质属性 _PixelSize（屏幕像素块大小）控制粗细，实测原值为 21.9 / 26.0。
    /// 把 _PixelSize 压到 1 就等于 1 像素块 → 视觉上无马赛克。
    ///
    /// 关键：游戏每帧会重写 _PixelSize，普通脚本里改无效（只会闪一下）。
    /// 因此挂钩 UniversalRenderPipeline.Render，在每帧渲染开始前写入。
    /// </summary>
    [BepInPlugin(Guid, "NatsunoAto NoMosaic", "1.2.0")]
    public class NoMosaicPlugin : BasePlugin
    {
        public const string Guid = "local.natsunoato.nomosaic";
        internal const string RunnerObjectName = "NMRunner";
        internal static ManualLogSource L;

        public override void Load()
        {
            L = Log;
            L.LogInfo("[NoMosaic] load v1.2.0 (render-time override)");

            // 注入一个常驻对象，避免被场景卸载回收
            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<NoMosaicRunner>();
                var go = new GameObject(RunnerObjectName);
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<NoMosaicRunner>();
            }
            catch (Exception e) { L.LogWarning("[NoMosaic] runner inject failed: " + e.Message); }

            // 每帧脉搏：Time.deltaTime 被大量调用，用它驱动低频任务
            try
            {
                var harmony = new Harmony(Guid);
                harmony.PatchAll(typeof(DeltaTimeProbe));
                L.LogInfo("[NoMosaic] probe patched");
            }
            catch (Exception e) { L.LogWarning("[NoMosaic] probe patch failed: " + e.Message); }

            // 核心：挂在 URP 渲染入口，保证写入晚于游戏自身逻辑
            try
            {
                var harmony = new Harmony(Guid + ".urp");
                int hooked = 0;
                var t = typeof(UniversalRenderPipeline);
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (m.Name != "Render") continue;
                    try
                    {
                        harmony.Patch(m, prefix: new HarmonyMethod(typeof(NoMosaicPlugin).GetMethod(nameof(BeforeRender), BindingFlags.Static | BindingFlags.Public)));
                        hooked++;
                    }
                    catch (Exception pe) { L.LogWarning("[NoMosaic] patch Render failed: " + pe.Message); }
                }
                L.LogInfo("[NoMosaic] URP Render hooks = " + hooked);
            }
            catch (Exception e) { L.LogWarning("[NoMosaic] URP patch failed: " + e.Message); }

            MosaicKiller.WarmUp();
            L.LogInfo("[NoMosaic] init done");
        }

        public static void BeforeRender() => MosaicKiller.ApplyNow();
    }

    public class NoMosaicRunner : MonoBehaviour
    {
        public NoMosaicRunner(IntPtr ptr) : base(ptr) { }
    }

    [HarmonyPatch]
    public static class DeltaTimeProbe
    {
        [HarmonyPatch(typeof(Time), "get_deltaTime")]
        [HarmonyPrefix]
        public static void Prefix() => MosaicKiller.Pulse();
    }

    internal static class MosaicKiller
    {
        private static readonly List<Material> Mats = new List<Material>();
        private static readonly HashSet<string> Logged = new HashSet<string>();
        private static float _nextPulse, _nextSweep;
        private static int _sweeps;

        /// <summary>目标像素块尺寸：1 = 无马赛克</summary>
        internal const float TargetPixelSize = 1f;

        public static void WarmUp() { Sweep(); }

        /// <summary>每帧渲染前调用，写入后不会再被游戏覆盖</summary>
        public static void ApplyNow()
        {
            if (Mats.Count == 0) return;
            for (int i = 0; i < Mats.Count; i++)
            {
                var m = Mats[i];
                if (m == null) continue;
                try
                {
                    if (m.HasProperty("_PixelSize")) m.SetFloat("_PixelSize", TargetPixelSize);
                    if (m.HasProperty("_TintStrength")) m.SetFloat("_TintStrength", 0f);
                }
                catch { }
            }
            try { Shader.SetGlobalFloat("_PixelSize", TargetPixelSize); } catch { }
        }

        public static void Pulse()
        {
            float now;
            try { now = Time.realtimeSinceStartup; } catch { return; }
            if (now < _nextPulse) return;
            _nextPulse = now + 0.5f;

            // 材质被销毁后重新扫描
            bool anyAlive = false;
            for (int i = 0; i < Mats.Count; i++) { if (Mats[i] != null) { anyAlive = true; break; } }
            if (!anyAlive) Mats.Clear();

            // 注意：全量扫描很贵（上万材质），必须低频，否则每隔几秒卡一下
            if (Mats.Count == 0 && now >= _nextSweep)
            {
                _nextSweep = now + 15f;
                Sweep();
            }
        }

        /// <summary>
        /// 必须用全局枚举：目标材质常挂在 visible=false 的渲染器上，
        /// 只扫场景里可见 Renderer 会漏掉。
        /// </summary>
        private static void Sweep()
        {
            Mats.Clear();
            _sweeps++;
            int total = 0, hits = 0;
            try
            {
                var objs = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Material>());
                if (objs != null)
                {
                    total = objs.Length;
                    foreach (var o in objs)
                    {
                        if (o == null) continue;
                        Material mat = null;
                        try { mat = o.TryCast<Material>(); } catch { }
                        if (mat == null) continue;

                        string shn = null;
                        try { if (mat.shader != null) shn = mat.shader.name; } catch { }
                        bool shOk = shn != null && shn.IndexOf("mosaic", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool nmOk = mat.name != null && mat.name.IndexOf("mosaic", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!shOk && !nmOk) continue;

                        bool hasPixel = false;
                        try { hasPixel = mat.HasProperty("_PixelSize"); } catch { }
                        if (!hasPixel) continue;

                        hits++;
                        Mats.Add(mat);
                        if (Logged.Add("m:" + mat.name + "|" + shn))
                            NoMosaicPlugin.L.LogInfo("[NoMosaic] mat=" + mat.name + " shader=" + shn + " pixel=" + SafeGet(mat));
                    }
                }
            }
            catch (Exception e) { NoMosaicPlugin.L.LogWarning("[NoMosaic] sweep failed: " + e.Message); }

            NoMosaicPlugin.L.LogInfo("[NoMosaic] sweep#" + _sweeps + " materials=" + total + " mosaic=" + hits);
        }

        private static string SafeGet(Material m)
        {
            try { return m.HasProperty("_PixelSize") ? m.GetFloat("_PixelSize").ToString("0.0") : "n/a"; }
            catch { return "err"; }
        }
    }
}