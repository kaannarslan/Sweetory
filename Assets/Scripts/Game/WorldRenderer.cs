using System;
using System.Collections.Generic;
using Sweetory.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

namespace Sweetory.Game
{
    // Dünyayı tek bir Mesh olarak çizer: zemin, bantlar, oklar, eşyalar, binalar.
    // Her karede mesh baştan kurulur. Tek GameObject, tek çizim çağrısı.
    // Resimler açılışta tek bir büyük resimde (atlas) birleştirilir; her kare atlas'ın kendi bölgesini gösterir (UV).
    // Hücre (x, y) dünya koordinatında [x, x+1] × [y, y+1] karesini kaplar.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class WorldRenderer : MonoBehaviour
    {
        // Inspector'da düzenlenebilir "id → görünüm" satırı. [Serializable] olmadan Unity bunu gösteremez.
        // Resim boşsa düz renk çizilir.
        [Serializable]
        private struct VisualEntry
        {
            public string id;
            public Color color;
            public Texture2D sprite;
        }

        [SerializeField] private GameRunner runner;
        [SerializeField] private BuildInput buildInput;

        [SerializeField] private Color groundA = new Color32(246, 231, 207, 255);
        [SerializeField] private Color groundB = new Color32(241, 222, 194, 255);
        [SerializeField] private Color beltColor = new Color32(140, 106, 85, 255);
        [SerializeField] private Color arrowColor = new Color32(110, 80, 64, 255);
        [SerializeField] private Color progressColor = new Color32(255, 255, 255, 200);
        [SerializeField] private Color blockedColor = new Color32(214, 64, 64, 130);

        // Sağa bakan bant resmi; diğer yönler döndürülerek çizilir. Boşsa düz renk + ok çizilir.
        [SerializeField] private Texture2D beltSprite;

        [SerializeField, Range(0.1f, 1f)] private float itemSize = 0.6f;

        // Önizlemenin saydamlığı (0 = görünmez, 255 = opak).
        private const byte PreviewAlpha = 130;

        private const float BuildingSize = 1f;

        // Bina ve eşya görünümleri. Listede olmayan id'ler için isimden türetilmiş bir renk kullanılır.
        // FormerlySerializedAs: alanın eski adı "colors"tı; sahnede kayıtlı değerler kaybolmasın.
        [SerializeField, FormerlySerializedAs("colors")]
        private VisualEntry[] visuals =
        {
            new VisualEntry { id = "wheat_field", color = new Color32(201, 212, 106, 255) },
            new VisualEntry { id = "mill", color = new Color32(185, 164, 138, 255) },
            new VisualEntry { id = "oven", color = new Color32(217, 119, 59, 255) },
            new VisualEntry { id = "depot", color = new Color32(196, 120, 140, 255) },
            new VisualEntry { id = "wheat", color = new Color32(232, 193, 74, 255) },
            new VisualEntry { id = "flour", color = new Color32(251, 248, 240, 255) },
            new VisualEntry { id = "bread", color = new Color32(181, 105, 46, 255) },
        };

        private Mesh mesh;
        private readonly Dictionary<string, Color32> colorLookup = new Dictionary<string, Color32>();

        // Atlas'taki bölgeler (0..1 arası UV koordinatları).
        private readonly Dictionary<string, Rect> spriteUvs = new Dictionary<string, Rect>();
        private Rect? beltUv;
        private Vector2 whiteUv; // düz renkli şekiller atlas'ın bu beyaz noktasını kullanır

        // Inspector renklerinin mesh'e yazılacak (renk uzayı düzeltilmiş) halleri.
        private Color32 groundAVertex, groundBVertex, beltVertex, arrowVertex, progressVertex, blockedVertex;

        // Her karede yeniden doldurulan listeler; yeniden kullanılıyor ki her karede çöp (GC) üretmesin.
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Color32> vertexColors = new List<Color32>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();

        private void Start()
        {
            if (runner == null) runner = GetComponent<GameRunner>();
            if (buildInput == null) buildInput = GetComponent<BuildInput>();

            mesh = new Mesh { name = "WorldMesh", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic(); // sık değişeceğini GPU tarafına bildirir
            GetComponent<MeshFilter>().mesh = mesh;

            foreach (var entry in visuals)
                colorLookup[entry.id] = ToVertexColor(entry.color);

            groundAVertex = ToVertexColor(groundA);
            groundBVertex = ToVertexColor(groundB);
            beltVertex = ToVertexColor(beltColor);
            arrowVertex = ToVertexColor(arrowColor);
            progressVertex = ToVertexColor(progressColor);
            blockedVertex = ToVertexColor(blockedColor);

            BuildAtlas();
            FitCamera();
        }

        // Tüm resimleri tek texture'da birleştirir. Böylece mesh tek materyalle, tek seferde çizilebilir.
        // Resimlerin import ayarında Read/Write açık olmalı; yoksa pikselleri okunamaz.
        private void BuildAtlas()
        {
            var white = new Texture2D(32, 32, TextureFormat.RGBA32, true);
            var pixels = new Color32[32 * 32];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            white.SetPixels32(pixels);
            white.Apply();

            var textures = new List<Texture2D> { white };
            if (beltSprite != null) textures.Add(beltSprite);
            foreach (var entry in visuals)
                if (entry.sprite != null) textures.Add(entry.sprite);

            // mipmap (true): uzaktan bakınca kullanılan küçültülmüş kopyalar; resimler titremez.
            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "WorldAtlas" };
            var rects = atlas.PackTextures(textures.ToArray(), 8, 4096);

            int next = 0;
            whiteUv = rects[next++].center;
            if (beltSprite != null) beltUv = Inset(rects[next++], atlas);
            foreach (var entry in visuals)
                if (entry.sprite != null) spriteUvs[entry.id] = Inset(rects[next++], atlas);

            Destroy(white);
            GetComponent<MeshRenderer>().material.mainTexture = atlas;
        }

        // Bölgeyi yarım piksel daraltır; kenarda atlas'taki komşu resmin rengi sızmasın.
        private static Rect Inset(Rect uv, Texture2D atlas)
        {
            float dx = 0.5f / atlas.width, dy = 0.5f / atlas.height;
            return Rect.MinMaxRect(uv.xMin + dx, uv.yMin + dy, uv.xMax - dx, uv.yMax - dy);
        }

        // Proje Linear renk uzayındaysa shader vertex rengini zaten linear sanar; Inspector'daki
        // (gamma/sRGB) rengi çevirmezsek her şey soluk görünür. SpriteRenderer bunu kendisi yapar, biz elle yapıyoruz.
        private static Color32 ToVertexColor(Color color) =>
            QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;

        // LateUpdate: tüm Update'lerden sonra çalışır; yani bu karenin tick'leri atıldıktan sonra çiziyoruz.
        private void LateUpdate()
        {
            Rebuild(runner.World);
        }

        private void Rebuild(World world)
        {
            vertices.Clear();
            vertexColors.Clear();
            uvs.Clear();
            triangles.Clear();

            // Sıra önemli: aynı mesh içinde sonra eklenen üçgen öncekinin üstüne çizilir.
            for (int y = 0; y < world.Height; y++)
                for (int x = 0; x < world.Width; x++)
                    AddRect(x, y, x + 1, y + 1, (x + y) % 2 == 0 ? groundAVertex : groundBVertex);

            foreach (var belt in world.Belts)
                DrawBelt(belt.Position, belt.Direction, 255);

            foreach (var belt in world.Belts)
                DrawItems(belt, world.TickCount, runner.TickProgress);

            // Binalar eşyalardan sonra: eşya binanın altından çıkıyor / altına giriyor gibi görünür.
            foreach (var building in world.Buildings)
                DrawBuilding(building);

            DrawPreview(world);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(vertexColors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        // Simülasyonda eşya hücreden hücreye zıplar. Son tick'te hareket ettiyse onu eski ve yeni yeri
        // arasında, tick'in geçen kısmı (t) kadar ilerlemiş çiziyoruz → akıcı kayma (interpolasyon).
        private void DrawItems(Belt belt, long tick, float t)
        {
            var center = CellCenter(belt.Position);

            if (belt.Item != null)
            {
                var pos = belt.ItemArrivalTick == tick ? Vector3.Lerp(CellCenter(belt.ItemFrom), center, t) : center;
                DrawItem(pos, belt.Item);
            }

            // Binaya yeni teslim edilen eşya artık bantta değil; binaya girişini burada çiziyoruz.
            if (belt.DeliveryTick == tick)
                DrawItem(Vector3.Lerp(center, CellCenter(belt.OutputPosition), t), belt.DeliveredItem);
        }

        private void DrawItem(Vector3 pos, Item item) => DrawVisual(item.TypeId, pos, itemSize, 255);

        private void DrawBuilding(Building building)
        {
            var p = building.Position;
            DrawVisual(building.TypeId, CellCenter(p), BuildingSize, 255);

            // Üretim ilerleme çubuğu (binanın alt kenarında).
            if (building.IsCrafting)
            {
                float t = (float)building.Progress / building.Recipe.DurationTicks;
                AddRect(p.X + 0.08f, p.Y + 0.02f, p.X + 0.92f, p.Y + 0.14f, arrowVertex); // koyu zemin
                AddRect(p.X + 0.1f, p.Y + 0.04f, p.X + 0.1f + 0.8f * t, p.Y + 0.12f, progressVertex);
            }
        }

        // Bina veya eşya: resmi varsa resmi, yoksa düz renkli kare.
        private void DrawVisual(string id, Vector3 center, float size, byte alpha)
        {
            if (spriteUvs.TryGetValue(id, out var uv))
                AddSprite(center, size, Vector3.right, uv, alpha);
            else
                AddSquare(center, size * 0.9f, WithAlpha(ColorFor(id), alpha));
        }

        // İmlecin altındaki hücre: boşsa konacak bina/bandın yarı saydam hali, doluysa kırmızı kare.
        private void DrawPreview(World world)
        {
            if (buildInput == null || !buildInput.ShowPreview) return;

            var p = buildInput.HoverCell;
            if (!world.InBounds(p)) return;

            if (!world.CanPlace(p))
                AddRect(p.X, p.Y, p.X + 1, p.Y + 1, blockedVertex);
            else if (buildInput.SelectedBuilding != null)
                DrawVisual(buildInput.SelectedBuilding.Id, CellCenter(p), BuildingSize, PreviewAlpha);
            else
                DrawBelt(p, buildInput.Direction, PreviewAlpha);
        }

        private static Color32 WithAlpha(Color32 color, byte alpha) => new Color32(color.r, color.g, color.b, alpha);

        private void DrawBelt(GridPos p, Direction direction, byte alpha)
        {
            var offset = direction.ToOffset();
            var dir = new Vector3(offset.X, offset.Y);
            var c = CellCenter(p);

            if (beltUv.HasValue)
            {
                AddSprite(c, 1f, dir, beltUv.Value, alpha);
                return;
            }

            // Resim yoksa: düz kare ve ucu bant yönünde olan bir üçgen.
            AddSquare(c, 0.84f, WithAlpha(beltVertex, alpha));
            var side = new Vector3(-dir.y, dir.x); // dir'e dik
            AddTriangle(c + dir * 0.32f, c - dir * 0.12f + side * 0.25f, c - dir * 0.12f - side * 0.25f, WithAlpha(arrowVertex, alpha));
        }

        private static Vector3 CellCenter(GridPos p) => new Vector3(p.X + 0.5f, p.Y + 0.5f);

        private void AddSquare(Vector3 center, float size, Color32 color)
        {
            float h = size / 2f;
            AddRect(center.x - h, center.y - h, center.x + h, center.y + h, color);
        }

        // Atlas'ın uv bölgesini gösteren kare. right: resmin sağ tarafının bakacağı yön (döndürme bununla yapılır).
        private void AddSprite(Vector3 center, float size, Vector3 right, Rect uv, byte alpha)
        {
            var r = right * (size / 2f);
            var u = new Vector3(-r.y, r.x); // resmin yukarısı: sağın 90° solu
            int i = vertices.Count;
            vertices.Add(center - r - u); uvs.Add(new Vector2(uv.xMin, uv.yMin));
            vertices.Add(center - r + u); uvs.Add(new Vector2(uv.xMin, uv.yMax));
            vertices.Add(center + r + u); uvs.Add(new Vector2(uv.xMax, uv.yMax));
            vertices.Add(center + r - u); uvs.Add(new Vector2(uv.xMax, uv.yMin));

            // Beyaz vertex rengi = resmin kendi rengi değişmez.
            for (int k = 0; k < 4; k++) vertexColors.Add(new Color32(255, 255, 255, alpha));
            AddQuadTriangles(i);
        }

        // Eksen hizalı dikdörtgen = 4 köşe, 2 üçgen.
        private void AddRect(float xMin, float yMin, float xMax, float yMax, Color32 color)
        {
            int i = vertices.Count;
            vertices.Add(new Vector3(xMin, yMin));
            vertices.Add(new Vector3(xMin, yMax));
            vertices.Add(new Vector3(xMax, yMax));
            vertices.Add(new Vector3(xMax, yMin));
            for (int k = 0; k < 4; k++) { vertexColors.Add(color); uvs.Add(whiteUv); }
            AddQuadTriangles(i);
        }

        // i'den başlayan 4 köşeyi 2 üçgenle birleştirir.
        private void AddQuadTriangles(int i)
        {
            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
        }

        private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Color32 color)
        {
            int i = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            for (int k = 0; k < 3; k++) { vertexColors.Add(color); uvs.Add(whiteUv); }

            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
        }

        private Color32 ColorFor(string id)
        {
            if (colorLookup.TryGetValue(id, out var color)) return color;

            // Bilinmeyen id: isimden sabit bir renk türet (her açılışta aynı renk çıksın diye kendi hash'imiz).
            uint hash = 2166136261;
            foreach (char ch in id) hash = (hash ^ ch) * 16777619;
            color = ToVertexColor(Color.HSVToRGB((hash % 360) / 360f, 0.45f, 0.9f));
            colorLookup[id] = color;
            return color;
        }

        // Kamerayı dünyanın ortasına alır ve tüm dünya ekrana sığacak kadar uzaklaştırır.
        private void FitCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;

            var world = runner.World;
            cam.transform.position = new Vector3(world.Width / 2f, world.Height / 2f, -10f);
            // orthographicSize = ekranın yarı yüksekliği (dünya biriminde).
            float halfHeight = world.Height / 2f;
            float halfWidth = world.Width / 2f / cam.aspect;
            cam.orthographicSize = Mathf.Max(halfHeight, halfWidth) + 0.5f;
        }
    }
}
