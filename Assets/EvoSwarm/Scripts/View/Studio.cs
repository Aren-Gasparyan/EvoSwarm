using System.Collections.Generic;
using EvoSwarm.Core;
using UnityEngine;

namespace EvoSwarm.View
{
    /// <summary>
    /// Маленькая «фотостудия» далеко под полем: снимает башни для кнопок
    /// и по очереди показывает врагов каждого вида из следующей волны.
    /// </summary>
    public sealed class Studio : MonoBehaviour
    {
        public readonly RenderTexture[] Towers = new RenderTexture[Balance.TowerKinds];
        public RenderTexture Swarm { get; private set; }

        private readonly Camera[] _cams = new Camera[Balance.TowerKinds];
        private Transform _swarmRoot;
        private readonly List<Art.EnemyModel> _models = new List<Art.EnemyModel>();
        private readonly List<Transform> _stands = new List<Transform>();
        private readonly List<EnemyKind> _kinds = new List<EnemyKind>();
        private const float ShowTime = 2.4f;
        /// <summary>Кто сейчас на портрете.</summary>
        public EnemyKind Shown { get; private set; }
        private int _frames;

        private void Awake()
        {
            transform.position = new Vector3(0, -300, 0);
            for (int i = 0; i < Towers.Length; i++)
            {
                var spot = Art.Node("Tower " + i, transform, new Vector3(i * 8, 0, 0));
                var model = Art.Node("model", spot);
                var head = Art.Tower((TowerType)i, 1, model);
                if (head != null) head.localEulerAngles = new Vector3(0, 0, 0);
                Towers[i] = Texture(192);
                _cams[i] = Shoot(spot, Towers[i], i == (int)TowerType.Wall ? .26f : .46f, i == (int)TowerType.Wall ? .52f : .66f);
            }
            var stage = Art.Node("Swarm", transform, new Vector3(-12, 0, 0));
            _swarmRoot = Art.Node("enemy", stage);
            Swarm = Texture(256);
            Shoot(stage, Swarm, .33f, .52f);
        }

        private static RenderTexture Texture(int n) => new RenderTexture(n, n, 24) { antiAliasing = 4, name = "Studio" };

        private static Camera Shoot(Transform spot, RenderTexture to, float height, float size)
        {
            var go = new GameObject("camera");
            go.transform.SetParent(spot, false);
            var rot = Quaternion.Euler(26, 205, 0);
            go.transform.localRotation = rot;
            go.transform.localPosition = new Vector3(0, height, 0) - rot * Vector3.forward * 3;
            var c = go.AddComponent<Camera>();
            c.orthographic = true;
            c.orthographicSize = size;
            c.nearClipPlane = .1f;
            c.farClipPlane = 7;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = Art.Ink;
            c.targetTexture = to;
            return c;
        }

        public void SetSwarm(WavePlan plan)
        {
            for (int i = _swarmRoot.childCount - 1; i >= 0; i--) Destroy(_swarmRoot.GetChild(i).gameObject);
            _models.Clear(); _stands.Clear(); _kinds.Clear();
            for (int k = 0; k < Balance.Kinds; k++)
            {
                var kind = (EnemyKind)k;
                int n = plan.CountKind(kind);
                if (n == 0) continue;
                var g = new Genome { Kind = kind }; // средний представитель вида
                foreach (var x in plan.Genomes)
                    if (x.Kind == kind) for (int i = 0; i < Genome.Shares; i++) g.W[i] += x.W[i] / n;
                var stand = Art.Node(kind.ToString(), _swarmRoot);
                _models.Add(Art.Enemy(g, false, stand));
                _stands.Add(stand);
                _kinds.Add(kind);
                stand.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            // Башни снимаются один раз: через несколько кадров их камеры больше не нужны.
            if (_frames < 6 && ++_frames == 6) foreach (var c in _cams) c.enabled = false;
            if (_models.Count == 0) return;
            float t = Time.time;
            int now = (int)(t / ShowTime) % _models.Count;
            for (int i = 0; i < _stands.Count; i++) if (_stands[i].gameObject.activeSelf != (i == now)) _stands[i].gameObject.SetActive(i == now);
            Shown = _kinds[now];
            var m = _models[now];
            _swarmRoot.localEulerAngles = new Vector3(0, 25 + 35 * Mathf.Sin(t * .6f), 0);
            for (int i = 0; i < m.Legs.Length; i++) m.Legs[i].localRotation = Quaternion.Euler(24 * Mathf.Sin(t * 6 + (i % 2) * Mathf.PI), 0, 0);
            for (int i = 0; i < m.Wings.Length; i++) m.Wings[i].localRotation = Quaternion.Euler(0, 0, (i == 0 ? 1 : -1) * (12 + 34 * Mathf.Sin(t * 13)));
            m.Body.localScale = Vector3.one * (1 + .04f * Mathf.Sin(t * 6));
        }

        private void OnDestroy()
        {
            foreach (var t in Towers) if (t != null) t.Release();
            if (Swarm != null) Swarm.Release();
        }
    }
}
