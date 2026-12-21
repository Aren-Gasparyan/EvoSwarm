using UnityEngine;

namespace EvoSwarm.View
{
    public enum Ambience { Pollen, Leaves, Snow, Fireflies }

    /// <summary>Оформление карты: цвета, свет и то, что летает в воздухе. Тема зависит от номера карты.</summary>
    public sealed class Theme
    {
        public string Key;
        public Color Ground1, Ground2, Grass, Dirt, Sand, Water, Leaf1, Leaf2, Rock, Flower1, Flower2;
        public Color Sun, Sky, Equator, Shade, Haze;
        public float SunPower;
        public Ambience Air;
        public bool Round; // круглые кроны вместо елей

        private static Color C(string h) => Art.Hex(h);

        private static readonly Theme[] All =
        {
            new Theme
            {
                Key = "theme.meadow", Ground1 = C("5C9450"), Ground2 = C("669E58"), Grass = C("548A49"), Dirt = C("7A5A40"), Sand = C("DCC48E"), Water = C("2B87A3"),
                Leaf1 = C("2F7A45"), Leaf2 = C("58A24C"), Rock = C("8E979F"), Flower1 = C("FFD95A"), Flower2 = C("F08FB0"),
                Sun = C("FFF0D2"), Sky = C("8FB4CC"), Equator = C("72858A"), Shade = C("46524A"), Haze = C("5FA3B5"), SunPower = 1.2f, Air = Ambience.Pollen
            },
            new Theme
            {
                Key = "theme.autumn", Ground1 = C("9C7F3F"), Ground2 = C("A78A48"), Grass = C("937539"), Dirt = C("6B4A35"), Sand = C("CDB07C"), Water = C("2F6F80"),
                Leaf1 = C("C2502A"), Leaf2 = C("E0912F"), Rock = C("8D8A86"), Flower1 = C("F4E3B0"), Flower2 = C("C8452F"),
                Sun = C("FFDDB0"), Sky = C("A6A8AE"), Equator = C("84776C"), Shade = C("4A4038"), Haze = C("5C8A94"), SunPower = 1.2f, Air = Ambience.Leaves, Round = true
            },
            new Theme
            {
                Key = "theme.winter", Ground1 = C("9DB4C4"), Ground2 = C("A8BECD"), Grass = C("B4C8D5"), Dirt = C("6E7480"), Sand = C("C4D2DB"), Water = C("2E5F86"),
                Leaf1 = C("2C5E57"), Leaf2 = C("3D7468"), Rock = C("7F8C9B"), Flower1 = C("DCEBF5"), Flower2 = C("D65A5A"),
                Sun = C("F2F2FF"), Sky = C("93AECB"), Equator = C("7D8EA3"), Shade = C("505E70"), Haze = C("6F9BBB"), SunPower = .95f, Air = Ambience.Snow
            },
            new Theme
            {
                Key = "theme.dusk", Ground1 = C("4B6377"), Ground2 = C("546D82"), Grass = C("44596C"), Dirt = C("4B3F58"), Sand = C("96849C"), Water = C("28386F"),
                Leaf1 = C("3C6C7C"), Leaf2 = C("7A5C9E"), Rock = C("7B7C93"), Flower1 = C("8FE3FF"), Flower2 = C("F0A0E0"),
                Sun = C("FFC59A"), Sky = C("7A7FB5"), Equator = C("6A6390"), Shade = C("3B3A58"), Haze = C("3E4A84"), SunPower = 1.0f, Air = Ambience.Fireflies, Round = true
            }
        };

        public static Theme For(int seed) => All[seed % All.Length];
    }
}
