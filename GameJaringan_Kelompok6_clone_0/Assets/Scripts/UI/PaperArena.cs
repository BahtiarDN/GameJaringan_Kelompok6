using UnityEngine;

[RequireComponent(typeof(Camera))]
public class PaperArena : MonoBehaviour
{
    public const float FlightHalfWidth = 8f;
    private const float TileWidth = 20;
    private const float EdgeMargin = .65f;
    private Camera arenaCamera;
    private Vector2Int viewportSize;
    private float height;
    private float scroll;
    private readonly Transform[] tiles = new Transform[3];
    private static Sprite city;

    private void Awake()
    {
        arenaCamera = GetComponent<Camera>();
        FitArena();
        if (city == null)
        {
            var texture = Resources.Load<Texture2D>("ArcadeArt/RuinedTransit");
            if (texture == null) return;
            city = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f),
                texture.width / TileWidth);
        }
        height = city.bounds.size.y;
        for (int i = 0; i < tiles.Length; i++)
        {
            var tile = new GameObject("Ruined transit tile", typeof(SpriteRenderer));
            tile.transform.SetParent(transform, false);
            var renderer = tile.GetComponent<SpriteRenderer>();
            renderer.sprite = city;
            renderer.sortingOrder = -50;
            tiles[i] = tile.transform;
        }
        PositionTiles();
    }

    private void Update()
    {
        FitArena();
        if (height <= 0) return;
        if (GameManager.Playing) scroll = (scroll + Time.deltaTime * .72f) % height;
        PositionTiles();
    }

    private void FitArena()
    {
        var size = new Vector2Int(Screen.width, Screen.height);
        if (size == viewportSize || size.x <= 0 || size.y <= 0) return;
        viewportSize = size;

        float screenAspect = (float)size.x / size.y;
        float arenaAspect = (FlightHalfWidth + EdgeMargin) / arenaCamera.orthographicSize;
        float visibleHeight = Mathf.Min(1f, screenAspect / arenaAspect);
        arenaCamera.rect = new Rect(0, (1f - visibleHeight) / 2, 1, visibleHeight);
        arenaCamera.aspect = screenAspect / visibleHeight;
    }

    private void PositionTiles()
    {
        for (int i = 0; i < tiles.Length; i++)
            tiles[i].localPosition = new Vector3(0, (i - 1) * height - scroll, 14);
    }
}
