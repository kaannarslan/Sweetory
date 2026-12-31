using Sweetory.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweetory.Game
{
    // Fare/klavye girdisini World çağrılarına çevirir:
    // sayı tuşları ne konacağını seçer, sol tuş koyar, sağ tuş siler, R bant yönünü döndürür.
    // Kuralları (hücre dolu mu, grid dışı mı) bilmez; onları World kontrol eder.
    public class BuildInput : MonoBehaviour
    {
        private const string BeltId = "belt";

        [SerializeField] private GameRunner runner;

        // Sayı tuşlarının seçtiği şeyler: 1 → ilk satır, 2 → ikinci... (en fazla 9).
        // "belt" bant demek; diğerleri gamedata.json'daki bina id'leri.
        [SerializeField] private string[] hotbar = { "wheat_field", "mill", "oven", BeltId, "depot" };

        // Konacak bina tipi; null ise bant seçili.
        public BuildingType SelectedBuilding { get; private set; }

        // Bir sonraki bandın yönü.
        public Direction Direction { get; private set; } = Direction.Right;

        // İmlecin altındaki hücre; grid dışında da olabilir. WorldRenderer önizlemeyi buraya çizer.
        public GridPos HoverCell { get; private set; }

        // Tuş basılıyken önizleme gizli; yoksa bant çizerken yeni konan her hücre kırmızı yanıp söner.
        public bool ShowPreview { get; private set; }

        private Camera cam;

        private void Start()
        {
            if (runner == null) runner = GetComponent<GameRunner>();
            cam = Camera.main;
        }

        private void Update()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;

            // wasPressedThisFrame: sadece basıldığı karede true; basılı tutunca sürekli dönmesin.
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
                Direction = Direction.RotateClockwise();

            if (keyboard != null) UpdateSelection(keyboard);

            if (mouse == null || cam == null) return;

            HoverCell = CellUnderMouse(mouse);
            ShowPreview = !mouse.leftButton.isPressed && !mouse.rightButton.isPressed;

            // isPressed: basılı olduğu sürece true; böylece sürükleyerek art arda bant çizilebilir.
            if (mouse.leftButton.isPressed)
                runner.World.TryPlace(CreateSelected(HoverCell));
            else if (mouse.rightButton.isPressed)
                runner.World.Remove(HoverCell);
        }

        private void UpdateSelection(Keyboard keyboard)
        {
            for (int i = 0; i < hotbar.Length && i < 9; i++)
            {
                // Key.Digit1..Digit9 enum'da ardışık olduğu için i ekleyerek ilgili tuşa ulaşıyoruz.
                if (keyboard[Key.Digit1 + i].wasPressedThisFrame) Select(hotbar[i]);
            }
        }

        private void Select(string id)
        {
            if (id == BeltId)
                SelectedBuilding = null;
            else if (runner.Data.BuildingTypes.TryGetValue(id, out var type))
                SelectedBuilding = type;
            else
                Debug.LogWarning($"Hotbar'daki '{id}' gamedata.json'da tanımlı değil");
        }

        private Structure CreateSelected(GridPos cell)
        {
            if (SelectedBuilding != null) return SelectedBuilding.CreateAt(cell);
            return new Belt(cell, Direction);
        }

        // Ekran pikseli → dünya koordinatı → hücre.
        // Hücre (x, y) dünyada [x, x+1] aralığını kapladığı için aşağı yuvarlamak yeterli.
        private GridPos CellUnderMouse(Mouse mouse)
        {
            var world = cam.ScreenToWorldPoint(mouse.position.ReadValue());
            return new GridPos(Mathf.FloorToInt(world.x), Mathf.FloorToInt(world.y));
        }
    }
}
