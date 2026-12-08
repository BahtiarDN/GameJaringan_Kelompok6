using UnityEngine;

public static class ArcadeAircraft
{
    public static readonly Color32 Cyan = new(111, 226, 213, 255);
    public static readonly Color32 Amber = new(255, 188, 121, 255);

    // The same outline defines the picture and the collision boundary.
    internal static readonly Vector2[] Outline =
    {
        new(0, .55f), new(-.55f, -.29f), new(-.20f, -.17f), new(-.10f, -.44f),
        new(0, -.31f), new(.10f, -.44f), new(.20f, -.17f), new(.55f, -.29f),
    };

    private static Sprite paper;

    public static SpriteRenderer Apply(GameObject target, Color color, bool facesDown)
    {
        if (target.TryGetComponent<Renderer>(out var original)) original.enabled = false;
        var visual = new GameObject("Aircraft silhouette", typeof(SpriteRenderer)).transform;
        visual.SetParent(target.transform, false);
        visual.localRotation = Quaternion.Euler(0, 0, facesDown ? 180 : 0);
        var renderer = visual.GetComponent<SpriteRenderer>();
        renderer.sprite = paper != null ? paper : MakeSprite();
        renderer.color = color;
        renderer.sortingOrder = 2;

        if (target.TryGetComponent<PolygonCollider2D>(out var collider))
        {
            var points = new Vector2[Outline.Length];
            for (int i = 0; i < points.Length; i++) points[i] = facesDown ? -Outline[i] : Outline[i];
            collider.pathCount = 1;
            collider.SetPath(0, points);
        }
        return renderer;
    }

    internal static bool Contains(Vector2 p)
    {
        bool inside = false;
        for (int i = 0, previous = Outline.Length - 1; i < Outline.Length; previous = i++)
        {
            Vector2 a = Outline[i];
            Vector2 b = Outline[previous];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    private static Sprite MakeSprite()
    {
        const int size = 128;
        const float scale = 112;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Folded paper aircraft",
            filterMode = FilterMode.Bilinear,
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var point = new Vector2(x + .5f - size / 2, y + .5f - size / 2) / scale;
            if (!Contains(point)) continue;
            float edge = Mathf.Abs(point.x);
            float seam = Mathf.Max(0, .24f * (.55f - point.y));
            float light = point.x < 0 ? .99f : .80f;
            if (edge < seam && point.y > -.31f)
                light = point.x < 0 ? .87f : .65f;
            if (Mathf.Abs(edge - seam) < .012f || edge < .007f) light -= .16f;
            if (!Contains(point + Vector2.right * .013f) || !Contains(point + Vector2.up * .013f) ||
                !Contains(point + Vector2.left * .013f) || !Contains(point + Vector2.down * .013f)) light *= .62f;
            pixels[y * size + x] = new Color(light, light, light * .97f);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        paper = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), scale);
        return paper;
    }
}
