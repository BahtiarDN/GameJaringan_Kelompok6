using UnityEngine;

public class PaperEffects : MonoBehaviour
{
    private static Sprite fragmentSprite;
    private SpriteRenderer pulsing;
    private Color originalColor;
    private float pulseEnds;
    private SpriteRenderer[] fragments;
    private Vector2[] velocities;
    private Color paperColor;
    private float createdAt;

    public static void Hit(SpriteRenderer aircraft)
    {
        if (aircraft == null) return;
        if (!aircraft.TryGetComponent<PaperEffects>(out var effect))
            effect = aircraft.gameObject.AddComponent<PaperEffects>();
        if (effect.pulsing == null)
        {
            effect.pulsing = aircraft;
            effect.originalColor = aircraft.color;
        }
        effect.pulseEnds = Time.unscaledTime + .16f;
        aircraft.color = Color.Lerp(effect.originalColor, Color.white, .62f);
    }

    public static void Burst(Vector3 origin, Color tint)
    {
        var effect = new GameObject("Paper fragments").AddComponent<PaperEffects>();
        effect.transform.position = origin;
        effect.createdAt = Time.unscaledTime;
        effect.paperColor = tint;
        effect.fragments = new SpriteRenderer[10];
        effect.velocities = new Vector2[10];
        for (int i = 0; i < effect.fragments.Length; i++)
        {
            float angle = (i + .5f) * Mathf.PI * 2 / effect.fragments.Length;
            var shard = new GameObject("Fragment", typeof(SpriteRenderer));
            shard.transform.SetParent(effect.transform, false);
            shard.transform.localRotation = Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg);
            var renderer = shard.GetComponent<SpriteRenderer>();
            renderer.sprite = fragmentSprite != null ? fragmentSprite : MakeFragment();
            renderer.sortingOrder = 4;
            renderer.color = tint;
            effect.fragments[i] = renderer;
            effect.velocities[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (1.55f + i % 3 * .54f);
        }
    }

    private void Update()
    {
        if (pulsing != null && Time.unscaledTime >= pulseEnds) ResetTint();
        if (fragments == null) return;
        float t = (Time.unscaledTime - createdAt) / .48f;
        if (t >= 1)
        {
            Destroy(gameObject);
            return;
        }
        var fade = Color.Lerp(paperColor, new Color(paperColor.r, paperColor.g, paperColor.b, 0), t);
        for (int i = 0; i < fragments.Length; i++)
        {
            var shard = fragments[i];
            shard.transform.localPosition += (Vector3)velocities[i] * (Time.unscaledDeltaTime * (1f - t * .6f));
            shard.transform.Rotate(0, 0, (i % 2 == 0 ? 1 : -1) * Time.unscaledDeltaTime * 280);
            shard.color = fade;
        }
    }

    private void OnDisable() => ResetTint();

    private void ResetTint()
    {
        if (pulsing == null) return;
        pulsing.color = originalColor;
        pulsing = null;
    }

    private static Sprite MakeFragment()
    {
        var texture = new Texture2D(12, 12, TextureFormat.RGBA32, false);
        for (int y = 0; y < 12; y++)
        for (int x = 0; x < 12; x++)
            texture.SetPixel(x, y, x + y < 10 && x < 7 ? Color.white : Color.clear);
        texture.Apply(false, true);
        fragmentSprite = Sprite.Create(texture, new Rect(0, 0, 12, 12), new Vector2(.5f, .5f), 61);
        return fragmentSprite;
    }
}
