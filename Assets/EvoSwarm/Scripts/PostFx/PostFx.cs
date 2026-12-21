using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EvoSwarm.PostFx
{
    /// <summary>
    /// Свечение, виньетка и цветокоррекция. Отдельная сборка: если в проекте нет URP,
    /// она просто не компилируется, а игра работает без эффектов.
    /// </summary>
    public static class PostFx
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Setup()
        {
            if (GameObject.Find("EvoSwarm") == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(.92f);
            bloom.intensity.Override(.75f);
            bloom.scatter.Override(.62f);
            var tone = profile.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            var color = profile.Add<ColorAdjustments>();
            color.postExposure.Override(.32f);
            color.contrast.Override(9f);
            color.saturation.Override(8f);
            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(.2f);
            vignette.smoothness.Override(.45f);

            var volume = new GameObject("PostFx").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10;
            volume.profile = profile;
        }
    }
}
