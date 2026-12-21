using EvoSwarm.Core;
using UnityEngine;

namespace EvoSwarm.View
{
    using Terrain = EvoSwarm.Core.Terrain;

    /// <summary>Постройки и рельеф карты: мосты, тоннели, ущелья, хребты, холмы. Всё помещается в свою клетку.</summary>
    public static class Structures
    {
        public const float HillHeight = .16f, WaterLevel = -.11f;
        /// <summary>Цвет фонарей у парных входа и выхода тоннеля.</summary>
        public static readonly Color[] Lamp = { Art.Hex("FFB84D"), Art.Hex("5FE0D0"), Art.Hex("FF7FB0"), Art.Hex("9BE86A"), Art.Hex("8FA8FF") };

        /// <summary>Мост через реку: вода течёт вдоль Z, враги идут вдоль X.</summary>
        public static void Bridge(Transform root)
        {
            if (Art.TryPrefab("Bridge", root)) return;
            for (int i = 0; i < 6; i++)
                Art.Box(root, i % 2 == 0 ? Art.Wood : Art.Wood * .86f, new Vector3(-.4125f + i * .165f, .035f, 0), new Vector3(.15f, .05f, .78f));
            for (int s = -1; s <= 1; s += 2)
            {
                Art.Box(root, Art.Wood * .7f, new Vector3(0, .235f, s * .42f), new Vector3(.98f, .05f, .05f));
                for (int i = -1; i <= 1; i++)
                    Art.Part(root, Art.Prism(5, .045f, .04f, .5f), Art.Solid(Art.Wood * .62f), new Vector3(i * .42f, -.2f, s * .42f), Vector3.one);
            }
        }

        /// <summary>Ущелье: каменные ворота между горами.</summary>
        public static void Pass(Transform root, Theme th)
        {
            if (Art.TryPrefab("Pass", root)) return;
            var stone = Art.Solid(th.Rock);
            for (int s = -1; s <= 1; s += 2)
            {
                Art.Part(root, Art.Prism(5, .13f, .10f, .95f), stone, new Vector3(0, 0, s * .36f), Vector3.one);
                Art.Part(root, Art.Prism(6, .05f, 0, .1f), Art.Shine(Art.Accent), new Vector3(-.17f, .7f, s * .36f), Vector3.one);
            }
            Art.Box(root, Color.Lerp(th.Rock, Color.white, .12f), new Vector3(0, 1.02f, 0), new Vector3(.22f, .15f, .98f));
        }

        /// <summary>Тоннель: кольцо камней вокруг тёмной ямы, сзади арка с фонарём. У пары одинаковый цвет фонаря.</summary>
        public static void Tunnel(Transform root, Theme th, Color lamp, bool entrance)
        {
            if (Art.TryPrefab(entrance ? "TunnelIn" : "TunnelOut", root)) return;
            Art.Part(root, Art.Prism(10, .34f, .34f, .012f), Art.Solid(Art.Ink * .6f), Vector3.zero, Vector3.one, default, false);
            for (int i = 0; i < 10; i++)
            {
                float a = i * 36;
                // Со стороны, откуда приходят, в кольце оставлен проход.
                if (Mathf.Abs(Mathf.DeltaAngle(a, entrance ? 270 : 90)) < 30) continue;
                Art.Part(root, Art.Prism(5, .10f, .075f, .13f), Art.Solid(i % 2 == 0 ? th.Rock : Color.Lerp(th.Rock, th.Dirt, .35f)), Quaternion.Euler(0, a, 0) * new Vector3(0, 0, .385f), Vector3.one, new Vector3(0, a, 0));
            }
            for (int i = 0; i < 7; i++)
            {
                float a = -90 + i * 30;
                Art.Box(root, i % 2 == 0 ? th.Rock * .92f : th.Rock * 1.06f, Quaternion.Euler(0, 0, -a) * new Vector3(0, .38f, 0) + new Vector3(0, .13f, .2f), new Vector3(.19f, i % 2 == 0 ? .15f : .17f, i % 2 == 0 ? .2f : .235f), new Vector3(0, 0, -a));
            }
            Art.Part(root, Art.Prism(6, .07f, 0, .16f), Art.Shine(lamp), new Vector3(0, .6f, .2f), Vector3.one);
            // Выход отличается от входа двумя фонарями по бокам.
            if (entrance) return;
            for (int s = -1; s <= 1; s += 2) Art.Part(root, Art.Prism(6, .05f, 0, .12f), Art.Shine(lamp), new Vector3(s * .38f, .24f, .2f), Vector3.one);
        }

        public static void Mountain(Transform root, Theme th, int seed)
        {
            if (Art.TryPrefab("Mountain", root)) return;
            var rng = new Rng(seed);
            float s = rng.Range(.35f, .385f), tall = rng.Range(.62f, .95f);
            int shape = 1 + rng.Range(0, 5);
            var turn = new Vector3(0, rng.Range(0, 8) * 45, 0);
            Art.Part(root, Art.Prism(7, .49f, .40f, .22f), Art.Solid(Color.Lerp(th.Rock, th.Dirt, .4f)), Vector3.zero, Vector3.one, turn);
            Art.Part(root, Art.Ball(shape, .28f), Art.Solid(Art.Shade(th.Rock, rng)), new Vector3(0, tall * .5f, 0), new Vector3(s, tall * .72f, s), turn);
            if (tall > .74f || th.Air == Ambience.Snow)
                Art.Part(root, Art.Ball(shape, .28f), Art.Solid(Art.Snow), new Vector3(0, tall * .5f + tall * .72f * .74f, 0), new Vector3(s * .84f, tall * .3f, s * .84f), turn + new Vector3(0, 67, 0));
        }

        /// <summary>Холм: приподнятая площадка, башня на ней стреляет дальше.</summary>
        public static void Hill(Transform root, Theme th)
        {
            Art.Part(root, Art.Prism(8, .5f, .46f, HillHeight - .03f), Art.Solid(Color.Lerp(th.Dirt, th.Rock, .3f)), Vector3.zero, Vector3.one, new Vector3(0, 22.5f, 0));
            Art.Part(root, Art.Prism(8, .47f, .45f, .04f), Art.Solid(Color.Lerp(th.Ground2, Color.white, .16f)), new Vector3(0, HillHeight - .04f, 0), Vector3.one, new Vector3(0, 22.5f, 0));
        }
    }
}
