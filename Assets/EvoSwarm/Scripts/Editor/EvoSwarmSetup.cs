using System.Collections.Generic;
using System.IO;
using EvoSwarm.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace EvoSwarm.EditorTools
{
    /// <summary>
    /// При первом открытии проекта создаёт материалы и сцену, добавляет её в сборку.
    /// Повторить вручную: меню EvoSwarm → Настроить проект.
    /// </summary>
    [InitializeOnLoad]
    public static class EvoSwarmSetup
    {
        private const string Root = "Assets/EvoSwarm";
        private const string ScenePath = Root + "/Scenes/Main.unity";
        private const string LitPath = Root + "/Resources/EvoSwarm/Lit.mat";
        private const string GlowPath = Root + "/Resources/EvoSwarm/Glow.mat";

        static EvoSwarmSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(ScenePath)) Run();
            };
        }

        [MenuItem("EvoSwarm/Настроить проект")]
        public static void Run()
        {
            CreateMaterial(LitPath, false);
            CreateMaterial(GlowPath, true);

            Directory.CreateDirectory(Root + "/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera") { tag = "MainCamera" };
            cam.AddComponent<Camera>();
            cam.AddComponent<AudioListener>();
            new GameObject("EvoSwarm").AddComponent<GameApp>();
            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            EditorBuildSettings.scenes = scenes.ToArray();
            PlayerSettings.productName = "EvoSwarm";
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("EvoSwarm: сцена и материалы готовы. Нажми Play.");
        }

        /// <summary>Во время игры сразу запускает бесконечную партию, которую ведёт обученный агент.</summary>
        [MenuItem("EvoSwarm/Показать партию ИИ")]
        private static void Demo()
        {
            var app = Object.FindAnyObjectByType<GameApp>();
            if (app == null) return;
            app.WatchModel(EvoSwarm.Core.ModelKind.Dqn);
            app.Speed = 2;
        }

        [MenuItem("EvoSwarm/Показать партию ИИ", true)]
        private static bool CanDemo() => EditorApplication.isPlaying;

        [MenuItem("EvoSwarm/Показать турнир")]
        private static void CupDemo()
        {
            var app = Object.FindAnyObjectByType<GameApp>();
            if (app == null) return;
            var models = new System.Collections.Generic.List<EvoSwarm.Core.ModelKind>();
            for (int i = 0; i < EvoSwarm.Core.Brains.Count && models.Count < 6; i++)
                if (app.HasModel((EvoSwarm.Core.ModelKind)i)) models.Add((EvoSwarm.Core.ModelKind)i);
            app.Level = EvoSwarm.Core.Difficulty.Hard;
            app.StartCup(models, 3);
        }

        [MenuItem("EvoSwarm/Показать турнир", true)]
        private static bool CanCupDemo() => EditorApplication.isPlaying;

        [MenuItem("EvoSwarm/Показать игру против моделей")]
        private static void VersusDemo()
        {
            var app = Object.FindAnyObjectByType<GameApp>();
            if (app != null) app.NewGame(new System.Collections.Generic.List<EvoSwarm.Core.ModelKind> { EvoSwarm.Core.ModelKind.Ppo, EvoSwarm.Core.ModelKind.Dqn, EvoSwarm.Core.ModelKind.Evolved });
        }

        [MenuItem("EvoSwarm/Показать игру против моделей", true)]
        private static bool CanVersusDemo() => EditorApplication.isPlaying;

        private static void CreateMaterial(string path, bool glow)
        {
            var shader = Shader.Find(Art.LitShader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetFloat(m.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", .12f);
            if (glow)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.SetColor("_EmissionColor", Color.white);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }
    }
}
