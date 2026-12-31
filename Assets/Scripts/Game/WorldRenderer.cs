using System;
using System.Collections.Generic;
using Sweetory.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweetory.Game
{
    // Dünyayı tek bir Mesh olarak çizer: zemin, bantlar, oklar, eşyalar, binalar.
    // Her şey renkli kare/üçgen; her karede mesh baştan kurulur. Tek GameObject, tek çizim çağrısı.
    // Hücre (x, y) dünya koordinatında [x, x+1] × [y, y+1] karesini kaplar.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class WorldRenderer : MonoBehaviour
    {
        // Inspector'da düzenlenebilir "id → renk" satırı. [Serializable] olmadan Unity bunu gösteremez.
        [Serializable]
        private struct ColorEntry
        {
            public string id;
            public Color color;
        }

        [SerializeField] private GameRunner runner;
        [SerializeField] private BuildInput buildInput;

        [SerializeField] private Color groundA = new Color32(246, 231, 207, 255);
        [SerializeField] private Color groundB = new Color32(241, 222, 194, 255);
        [SerializeField] private Color beltColor = new Color32(140, 106, 85, 255);
        [SerializeField] private Color arrowColor = new Color32(110, 80, 64, 255);
        [SerializeField] private Color progressColor = new Color32(255, 255, 255, 200);
        [SerializeField] private Color blockedColor = new Color32(214, 64, 64, 130);

        // Önizlemenin saydamlığı (0 = görünmez, 255 = opak).
        private const byte PreviewAlpha = 130;

        // Bina ve eşya renkleri. Listede olmayan id'ler için isimden türetilmiş bir renk kullanılır.
        [SerializeField]
        private ColorEntry[] colors =
        {
            new ColorEntry { id = "wheat_field", color = new Color32(201, 212, 106, 255) },
            new ColorEntry { id = "mill", color = new Color32(185, 164, 138, 255) },
            new ColorEntry { id = "oven", color = new Color32(217, 119, 59, 255) },
            new ColorEntry { id = "depot", color = new Color32(196, 120, 140, 255) },
            new ColorEntry { id = "wheat", color = new Color32(232, 193, 74, 255) },
            new ColorEntry { id = "flour", color = new Color32(251, 248, 240, 255) },
            new ColorEntry { id = "bread", color = new Color32(181, 105, 46, 255) },
        };

        private Mesh mesh;
        private readonly Dictionary<string, Color32> colorLookup = new Dictionary<string, Color32>();

        // Inspector renklerinin mesh'e yazılacak (renk uzayı düzeltilmiş) halleri.
        private Color32 groundAVertex, groundBVertex, beltVertex, arrowVertex, progressVertex, blockedVertex;

        // Her karede yeniden doldurulan listeler; yeniden kullanılıyor ki her karede çöp (GC) üretmesin.
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Color32> vertexColors = new List<Color32>();
        private readonly List<int> triangles = new List<int>();

        private void Start()
        {
            if (runner == null) runner = GetComponent<GameRunner>();
            if (buildInput == null) buildInput = GetComponent<BuildInput>();

            mesh = new Mesh { name = "WorldMesh", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic(); // sık değişeceğini GPU tarafına bildirir
            GetComponent<MeshFilter>().mesh = mesh;

            foreach (var entry in colors)
                colorLookup[entry.id] = ToVertexColor(entry.color);

            groundAVertex = ToVertexColor(groundA);
            groundBVertex = ToVertexColor(groundB);
            beltVertex = ToVertexColor(beltColor);
            arrowVertex = ToVertexColor(arrowColor);
            progressVertex = ToVertexColor(progressColor);
            blockedVertex = ToVertexColor(blockedColor);

            FitCamera();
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
            triangles.Clear();

            // Sıra önemli: aynı mesh içinde sonra eklenen üçgen öncekinin üstüne çizilir.
            for (int y = 0; y < world.Height; y++)
                for (int x = 0; x < world.Width; x++)
                    AddRect(x, y, x + 1, y + 1, (x + y) % 2 == 0 ? groundAVertex : groundBVertex);

            foreach (var belt in world.Belts)
                DrawBelt(belt.Position, belt.Direction, beltVertex, arrowVertex);

            foreach (var belt in world.Belts)
                DrawItems(belt, world.TickCount, runner.TickProgress);

            // Binalar eşyalardan sonra: eşya binanın altından çıkıyor / altına giriyor gibi görünür.
            foreach (var building in world.Buildings)
                DrawBuilding(building);

            DrawPreview(world);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(vertexColors);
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

        private void DrawItem(Vector3 pos, Item item) => AddSquare(pos, 0.4f, ColorFor(item.TypeId));

        private void DrawBuilding(Building building)
        {
            var p = building.Position;
            DrawBuildingBody(p, ColorFor(building.TypeId));

            // Üretim ilerleme çubuğu (binanın alt kenarında).
            if (building.IsCrafting)
            {
                float t = (float)building.Progress / building.Recipe.DurationTicks;
                AddRect(p.X + 0.1f, p.Y + 0.1f, p.X + 0.1f + 0.8f * t, p.Y + 0.18f, progressVertex);
            }
        }

        private void DrawBuildingBody(GridPos p, Color32 color) =>
            AddRect(p.X + 0.05f, p.Y + 0.05f, p.X + 0.95f, p.Y + 0.95f, color);

        // İmlecin altındaki hücre: boşsa konacak bina/bandın yarı saydam hali, doluysa kırmızı kare.
        private void DrawPreview(World world)
        {
            if (buildInput == null || !buildInput.ShowPreview) return;

            var p = buildInput.HoverCell;
            if (!world.InBounds(p)) return;

            if (!world.CanPlace(p))
                AddRect(p.X, p.Y, p.X + 1, p.Y + 1, blockedVertex);
            else if (buildInput.SelectedBuilding != null)
                DrawBuildingBody(p, WithAlpha(ColorFor(buildInput.SelectedBuilding.Id), PreviewAlpha));
            else
                DrawBelt(p, buildInput.Direction, WithAlpha(beltVertex, PreviewAlpha), WithAlpha(arrowVertex, PreviewAlpha));
        }

        private static Color32 WithAlpha(Color32 color, byte alpha) => new Color32(color.r, color.g, color.b, alpha);

        private void DrawBelt(GridPos p, Direction direction, Color32 baseColor, Color32 arrow)
        {
            AddRect(p.X + 0.08f, p.Y + 0.08f, p.X + 0.92f, p.Y + 0.92f, baseColor);

            // Yön oku: ucu bant yönünde olan bir üçgen.
            var offset = direction.ToOffset();
            var dir = new Vector3(offset.X, offset.Y);
            var side = new Vector3(-dir.y, dir.x); // dir'e dik
            var c = CellCenter(p);
            AddTriangle(c + dir * 0.32f, c - dir * 0.12f + side * 0.25f, c - dir * 0.12f - side * 0.25f, arrow);
        }

        private static Vector3 CellCenter(GridPos p) => new Vector3(p.X + 0.5f, p.Y + 0.5f);

        private void AddSquare(Vector3 center, float size, Color32 color)
        {
            float h = size / 2f;
            AddRect(center.x - h, center.y - h, center.x + h, center.y + h, color);
        }

        // Eksen hizalı dikdörtgen = 4 köşe, 2 üçgen.
        private void AddRect(float xMin, float yMin, float xMax, float yMax, Color32 color)
        {
            int i = vertices.Count;
            vertices.Add(new Vector3(xMin, yMin));
            vertices.Add(new Vector3(xMin, yMax));
            vertices.Add(new Vector3(xMax, yMax));
            vertices.Add(new Vector3(xMax, yMin));
            for (int k = 0; k < 4; k++) vertexColors.Add(color);

            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
        }

        private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Color32 color)
        {
            int i = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            for (int k = 0; k < 3; k++) vertexColors.Add(color);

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
