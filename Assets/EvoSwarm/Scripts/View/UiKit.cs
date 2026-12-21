using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EvoSwarm.View
{
    /// <summary>Кнопка чуть растёт под курсором.</summary>
    public sealed class HoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private float _to = 1;
        public void OnPointerEnter(PointerEventData e) { var b = GetComponent<Button>(); _to = b == null || b.interactable ? 1.035f : 1; }
        public void OnPointerExit(PointerEventData e) => _to = 1;
        private void OnDisable() { _to = 1; transform.localScale = Vector3.one; }
        private void Update()
        {
            float s = Mathf.Lerp(transform.localScale.x, _to, 1 - Mathf.Exp(-20 * Time.unscaledDeltaTime));
            transform.localScale = new Vector3(s, s, 1);
        }
    }

    /// <summary>Панель плавно появляется при включении.</summary>
    public sealed class Appear : MonoBehaviour
    {
        private CanvasGroup _group;
        private float _t;
        private void OnEnable()
        {
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
            _t = 0; _group.alpha = 0;
        }
        private void Update()
        {
            if (_t >= 1) return;
            _t = Mathf.Min(1, _t + Time.unscaledDeltaTime / .18f);
            _group.alpha = _t;
        }
    }

    /// <summary>Сообщает, когда курсор вошёл и вышел: для подсказок.</summary>
    public sealed class HoverTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<bool> Changed;
        public void OnPointerEnter(PointerEventData e) => Changed?.Invoke(true);
        public void OnPointerExit(PointerEventData e) => Changed?.Invoke(false);
        private void OnDisable() => Changed?.Invoke(false);
    }

    /// <summary>Маленький набор для сборки интерфейса кодом: все экраны собраны из этих деталей.</summary>
    public static class UiKit
    {
        // ----- Шрифт -----

        private static Font _system;
        private static readonly Dictionary<string, Font> Rubik = new Dictionary<string, Font>();

        /// <summary>Системный шрифт: в нём есть армянские буквы, которых нет в Rubik.</summary>
        public static Font OsFont
        {
            get
            {
                if (_system != null) return _system;
                _system = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Noto Sans Armenian", "Arial", "Helvetica", "DejaVu Sans" }, 24);
                if (_system == null) _system = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _system;
            }
        }

        private static Font Face(string weight)
        {
            if (Rubik.TryGetValue(weight, out var f) && f != null) return f;
            return Rubik[weight] = Resources.Load<Font>("EvoSwarm/Fonts/Rubik-" + weight);
        }

        /// <summary>Назначает надписи шрифт. У Rubik жирность — отдельный файл, у системного — стиль.</summary>
        public static void SetFont(Text t, bool bold, bool system = false, string weight = null, bool latin = false)
        {
            var f = system || Loc.Current == Lang.Hy && !latin ? null : Face(weight ?? (bold ? "SemiBold" : "Regular"));
            t.font = f != null ? f : OsFont;
            t.fontStyle = f == null && bold ? FontStyle.Bold : FontStyle.Normal;
        }

        // ----- Фигуры: девятичастные спрайты, рисуются один раз -----

        private static readonly Dictionary<string, Sprite> Shapes = new Dictionary<string, Sprite>();
        private const int Corner = 16;

        /// <summary>Скруглённая плашка, сверху чуть светлее, чем снизу.</summary>
        public static Sprite Round => Shape("round", 48, 18, (x, y, d) => new Color(1, 1, 1, Mathf.Clamp01(.5f - d)) * Shade(y / 47f));
        /// <summary>Тонкая рамка по краю плашки.</summary>
        public static Sprite Ring => Shape("ring", 48, 18, (x, y, d) => new Color(1, 1, 1, Mathf.Clamp01(.5f - d) * Mathf.Clamp01(d + 3f)));
        /// <summary>Мягкая тень: шире плашки на 20 точек с каждой стороны.</summary>
        public static Sprite Soft => Shape("soft", 96, 44, (x, y, d) => { float k = Mathf.Clamp01(1 - (d + 18) / 34f); return new Color(0, 0, 0, k * k * (3 - 2 * k)); }, 20);

        /// <summary>Ровный кружок: цветные метки в списках.</summary>
        public static Sprite Spot => Shape("dot", 32, 0, (x, y, d) => new Color(1, 1, 1, Mathf.Clamp01(15.5f - new Vector2(x - 15.5f, y - 15.5f).magnitude)));

        private static Color Shade(float up) { float v = Mathf.Lerp(.9f, 1f, Mathf.Clamp01((up - .35f) / .3f)); return new Color(v, v, v, 1); }

        private static Sprite Shape(string key, int n, int border, Func<int, int, float, Color> paint, int inset = 0)
        {
            if (Shapes.TryGetValue(key, out var s) && s != null) return s;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = n / 2f - inset;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // Расстояние со знаком до скруглённого прямоугольника: внутри отрицательное.
                    float qx = Mathf.Abs(x + .5f - n / 2f) - half + Corner, qy = Mathf.Abs(y + .5f - n / 2f) - half + Corner;
                    float d = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - Corner;
                    t.SetPixel(x, y, paint(x, y, d));
                }
            t.Apply();
            return Shapes[key] = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        /// <summary>Плавный переход слева направо: фон под меню.</summary>
        public static Sprite Fade
        {
            get
            {
                if (Shapes.TryGetValue("fade", out var s) && s != null) return s;
                const int n = 64;
                var t = new Texture2D(n, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int x = 0; x < n; x++)
                {
                    float k = Mathf.Clamp01(1.25f - 1.25f * x / (n - 1f));
                    for (int y = 0; y < 4; y++) t.SetPixel(x, y, new Color(1, 1, 1, k * k * (3 - 2 * k)));
                }
                t.Apply();
                return Shapes["fade"] = Sprite.Create(t, new Rect(0, 0, n, 4), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, Vector4.zero);
            }
        }

        /// <summary>anchor — точка родителя и одновременно опорная точка элемента: (0,0) — левый нижний угол, (1,1) — правый верхний.</summary>
        public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        public static RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color c, bool round = true) =>
            Panel(name, parent, anchor, pos, size, c, round ? Round : null);

        public static RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color c, Sprite sprite)
        {
            var r = Rect(name, parent, anchor, pos, size);
            var i = r.gameObject.AddComponent<Image>();
            i.color = c;
            i.sprite = sprite;
            if (sprite != null && sprite != Fade && sprite != Spot) i.type = Image.Type.Sliced;
            return r;
        }

        /// <summary>Плашка с мягкой тенью. Содержимое кладётся прямо в неё.</summary>
        public static RectTransform Card(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color c)
        {
            var root = Rect(name, parent, anchor, pos, size);
            Stretch(Panel("shadow", root, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color(1, 1, 1, .5f), Soft), 20);
            Stretch(Panel("face", root, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, c, Round), 0);
            return root;
        }

        /// <summary>Растягивает элемент на всего родителя с запасом extra за его края.</summary>
        public static void Stretch(RectTransform r, float extra)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = new Vector2(2 * extra, 2 * extra);
        }

        public static Image Outline(Transform parent, Color c)
        {
            var r = Panel("outline", parent, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, c, Ring);
            Stretch(r, 0);
            var i = r.GetComponent<Image>();
            i.raycastTarget = false;
            return i;
        }

        public static RectTransform Full(string name, Transform parent, Color c)
        {
            var r = Panel(name, parent, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, c, false);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            return r;
        }

        public static Text Label(Transform parent, string text, int size, Color c, Vector2 anchor, Vector2 pos, Vector2 box, TextAnchor align = TextAnchor.UpperLeft, bool bold = false)
        {
            var r = Rect("label", parent, anchor, pos, box);
            var t = r.gameObject.AddComponent<Text>();
            SetFont(t, bold);
            t.text = text; t.fontSize = size; t.color = c; t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static Button Btn(Transform parent, string text, int size, Color back, Color fore, Vector2 anchor, Vector2 pos, Vector2 box, Action onClick)
        {
            var r = Panel("button", parent, anchor, pos, box, back);
            var b = r.gameObject.AddComponent<Button>();
            var cb = ColorBlock.defaultColorBlock;
            cb.highlightedColor = new Color(.86f, .86f, .86f);
            cb.pressedColor = new Color(.7f, .7f, .7f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(.55f, .55f, .55f, .6f);
            b.colors = cb;
            // Пробел начинает волну, поэтому кнопки не должны перехватывать клавиатуру.
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => onClick());
            r.gameObject.AddComponent<HoverScale>();
            if (text != null)
            {
                var t = Label(r, text, size, fore, new Vector2(.5f, .5f), Vector2.zero, box - new Vector2(12, 4), TextAnchor.MiddleCenter, true);
                t.gameObject.name = "text";
                Fit(t, 12);
            }
            return b;
        }

        /// <summary>Кнопка со значком, а при желании и с подписью справа от него.</summary>
        public static Button IconBtn(Transform parent, string icon, string text, Color back, Color fore, Vector2 anchor, Vector2 pos, Vector2 box, Action onClick, int size = 21)
        {
            var b = Btn(parent, null, 0, back, fore, anchor, pos, box, onClick);
            float s = Mathf.Min(box.y * .5f, 30);
            if (text == null) { Icon(b.transform, icon, fore, new Vector2(.5f, .5f), Vector2.zero, s).gameObject.name = "icon"; return b; }
            Icon(b.transform, icon, fore, new Vector2(0, .5f), new Vector2(18, 0), s).gameObject.name = "icon";
            var t = Label(b.transform, text, size, fore, new Vector2(0, .5f), new Vector2(28 + s, 0), new Vector2(box.x - s - 40, box.y - 6), TextAnchor.MiddleLeft, true);
            t.gameObject.name = "text";
            Fit(t, 12);
            return b;
        }

        /// <summary>Ряд взаимоисключающих вариантов на общей подложке.</summary>
        public static Button[] Choice(Transform parent, Vector2 pos, float width, float height, string[] names, int size, Action<int> pick)
        {
            var track = Panel("choice", parent, new Vector2(0, 1), pos, new Vector2(width, height), new Color(.04f, .055f, .08f, .72f));
            var b = new Button[names.Length];
            float w = (width - 8) / names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                b[i] = Btn(track, names[i], size, Color.clear, Art.Text, new Vector2(0, .5f), new Vector2(4 + i * w, 0), new Vector2(w, height - 8), () => pick(k));
            }
            return b;
        }

        /// <summary>Длинная надпись ужимается, а не вылезает за рамку: у языков слова разной длины.</summary>
        public static Text Fit(Text t, int min)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = min;
            t.resizeTextMaxSize = t.fontSize;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        public static void SetText(Button b, string s)
        {
            var t = b.transform.Find("text");
            if (t != null) t.GetComponent<Text>().text = s;
        }

        public static RectTransform Bar(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color c, out RectTransform fill)
        {
            var back = Panel("bar", parent, anchor, pos, size, new Color(1, 1, 1, .08f));
            fill = Panel("fill", back, new Vector2(0, .5f), Vector2.zero, size, c);
            return back;
        }

        // ----- Значки -----

        private static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>();

        public static Image Icon(Transform parent, string name, Color c, Vector2 anchor, Vector2 pos, float size)
        {
            var r = Rect("icon", parent, anchor, pos, new Vector2(size, size));
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = IconSprite(name);
            i.color = c;
            i.raycastTarget = false;
            return i;
        }

        private static Sprite IconSprite(string name)
        {
            if (Icons.TryGetValue(name, out var s) && s != null) return s;
            const int n = 64, sub = 4;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int hit = 0;
                    for (int k = 0; k < sub * sub; k++)
                    {
                        float u = (x + (k % sub + .5f) / sub) / n * 2 - 1, v = (y + (k / sub + .5f) / sub) / n * 2 - 1;
                        if (Inside(name, u, v)) hit++;
                    }
                    t.SetPixel(x, y, new Color(1, 1, 1, hit / (float)(sub * sub)));
                }
            t.Apply();
            return Icons[name] = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, Vector4.zero);
        }

        /// <summary>Фигуры значков заданы неравенствами на квадрате [−1, 1]².</summary>
        private static bool Inside(string name, float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
            switch (name)
            {
                case "coin": return r < .9f && (r > .72f || Mathf.Abs(x) < .13f && Mathf.Abs(y) < .42f);
                case "heart":
                    float hx = x * 1.28f, hy = y * 1.28f + .12f, q = hx * hx + hy * hy - 1;
                    return q * q * q - hx * hx * hy * hy * hy <= 0;
                case "flag": return x > -.72f && x < -.54f && y > -.9f && y < .9f || x >= -.54f && x < .8f && Mathf.Abs(y - .38f - .1f * Mathf.Sin(x * 5)) < .42f;
                case "star": return r < .42f + .5f * Mathf.Pow(Mathf.Abs(Mathf.Cos(2.5f * (a - Mathf.PI / 2))), 2.2f);
                case "gear": return r > .3f && r < (Mathf.Cos(a * 8) > 0 ? .92f : .68f);
                case "pause": return Mathf.Abs(y) < .68f && Mathf.Abs(Mathf.Abs(x) - .34f) < .19f;
                case "play": return x > -.56f && x < .84f && Mathf.Abs(y) < (.84f - x) * .6f;
                case "versus": // скрещённые мечи
                    float vx = Mathf.Abs(x);
                    return Segment(x, y, -.46f, -.46f, .74f, .74f) < .12f || Segment(x, y, .46f, -.46f, -.74f, .74f) < .12f
                        || Segment(vx, y, .2f, -.56f, .56f, -.2f) < .1f || Segment(vx, y, .46f, -.46f, .74f, -.74f) < .13f;
                case "cup":
                    if (y > -.12f) return Mathf.Abs(x) < .5f && y < .82f || y > .18f && y < .7f && Mathf.Abs(Mathf.Abs(x) - .62f) < .24f && !(y > .34f && y < .54f && Mathf.Abs(x) < .72f);
                    return y > -.42f ? x * x + (y + .12f) * (y + .12f) * 2.6f < .25f : y > -.66f ? Mathf.Abs(x) < .13f : y > -.86f && Mathf.Abs(x) < .46f;
                case "eye": return x * x / .86f + y * y / .3f < 1 && !(r < .4f && r > .22f);
                case "power": return r > .6f && r < .84f && !(y > 0 && Mathf.Abs(x) < .3f) || Mathf.Abs(x) < .12f && y > -.02f && y < .9f;
                case "help": return Mathf.Abs(x) < .12f && Mathf.Abs(y + .74f) < .12f || Segment(x, y, 0, -.34f, 0, -.12f) < .11f || Segment(x, y, 0, -.12f, .3f, .22f) < .11f
                    || y > .1f && Mathf.Abs(Mathf.Sqrt(x * x + (y - .38f) * (y - .38f)) - .36f) < .11f || x < 0 && Mathf.Abs(Mathf.Sqrt(x * x + (y - .38f) * (y - .38f)) - .36f) < .11f && y > .3f;
                case "back": return Segment(x, y, .3f, .62f, -.36f, 0) < .14f || Segment(x, y, -.36f, 0, .3f, -.62f) < .14f;
                case "dice":
                    if (Mathf.Abs(x) > .74f || Mathf.Abs(y) > .74f) return false;
                    float px = Mathf.Abs(x) - .38f, py = Mathf.Abs(y) - .38f;
                    return px * px + py * py > .03f && r > .17f;
                case "bulb": return x * x + (y - .24f) * (y - .24f) < .34f || Mathf.Abs(x) < .3f && y > -.46f && y < 0 || Mathf.Abs(x) < .26f && y > -.86f && y < -.56f;
                case "path": return Segment(x, y, -.7f, -.6f, -.1f, -.6f) < .11f || Segment(x, y, -.1f, -.6f, .1f, .5f) < .11f || Segment(x, y, .1f, .5f, .5f, .5f) < .11f || x > .42f && x < .9f && Mathf.Abs(y - .5f) < (.9f - x) * .8f;
                case "fire":
                    float fy = y + .15f, w = .56f * Mathf.Sqrt(Mathf.Max(0, 1 - fy * fy / .58f)) * (fy > 0 ? 1 - fy * .72f : 1);
                    return y > -.88f && y < .88f && Mathf.Abs(x - (y > .2f ? .22f * (y - .2f) : 0)) < Mathf.Max(w, y > .3f ? .34f * (.88f - y) : 0) && x * x * 4 + (y + .5f) * (y + .5f) * 2.4f > .14f;
                case "up": return Mathf.Abs(x) < .18f && y > -.7f && y < .2f || y > .06f && y < .78f && Mathf.Abs(x) < (.78f - y) * .85f;
                case "brain": return Mathf.Abs(x) > .05f && (Dot2(x, y, .3f, .42f, .34f) || Dot2(x, y, .52f, .02f, .36f) || Dot2(x, y, .32f, -.42f, .36f));
                case "down": return Segment(x, y, -.5f, .22f, 0, -.28f) < .13f || Segment(x, y, 0, -.28f, .5f, .22f) < .13f;
                case "check": return Segment(x, y, -.62f, .02f, -.18f, -.46f) < .17f || Segment(x, y, -.18f, -.46f, .64f, .5f) < .17f;
                case "endless":
                    float l = Mathf.Sqrt((Mathf.Abs(x) - .46f) * (Mathf.Abs(x) - .46f) + y * y);
                    return l > .26f && l < .48f;
                default: return r < .8f;
            }
        }

        private static bool Dot2(float x, float y, float cx, float cy, float rad) { x = Mathf.Abs(x) - cx; y -= cy; return x * x + y * y < rad * rad; }

        private static float Segment(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            float ex = ax + t * dx - x, ey = ay + t * dy - y;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }

        // ----- График -----

        public static Texture2D Chart(int w, int h, float[][] series, Color[] colors, float max, int thickness = 2)
        {
            var px = new Color32[w * h];
            Color32 back = Art.Ink, grid = Art.Line;
            for (int i = 0; i < px.Length; i++) px[i] = back;
            for (int g = 0; g <= 4; g++)
            {
                int y = Mathf.Min(h - 1, g * (h - 1) / 4);
                for (int x = 0; x < w; x++) px[y * w + x] = grid;
            }
            for (int s = 0; s < series.Length; s++)
            {
                var v = series[s];
                for (int i = 0; i < v.Length; i++)
                {
                    Vector2 b = Point(v, i, w, h, max);
                    Vector2 a = i > 0 ? Point(v, i - 1, w, h, max) : b;
                    int steps = Mathf.CeilToInt((b - a).magnitude) + 1;
                    for (int k = 0; k <= steps; k++) Dot(px, w, h, Vector2.Lerp(a, b, k / (float)steps), thickness, colors[s]);
                    Dot(px, w, h, b, thickness + 2, colors[s]);
                }
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        private static Vector2 Point(float[] v, int i, int w, int h, float max) =>
            new Vector2(12 + (v.Length < 2 ? 0 : i * (w - 24f) / (v.Length - 1)), 6 + Mathf.Clamp01(v[i] / max) * (h - 13));

        private static void Dot(Color32[] px, int w, int h, Vector2 p, int r, Color32 c)
        {
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                {
                    int X = (int)p.x + x, Y = (int)p.y + y;
                    if (x * x + y * y <= r * r && X >= 0 && Y >= 0 && X < w && Y < h) px[Y * w + X] = c;
                }
        }
    }
}
