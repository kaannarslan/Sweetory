using Sweetory.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweetory.Game
{
    // Fare/klavye girdisini World çağrılarına çevirir: sol tuş bant koyar, sağ tuş siler, R yönü döndürür.
    // Kuralları (hücre dolu mu, grid dışı mı) bilmez; onları World kontrol eder.
    public class BuildInput : MonoBehaviour
    {
        [SerializeField] private GameRunner runner;

        // Bir sonraki bandın yönü.
        private Direction direction = Direction.Right;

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
                direction = direction.RotateClockwise();

            if (mouse == null || cam == null) return;

            // isPressed: basılı olduğu sürece true; böylece sürükleyerek art arda bant çizilebilir.
            if (mouse.leftButton.isPressed)
                runner.World.TryPlace(new Belt(CellUnderMouse(mouse), direction));
            else if (mouse.rightButton.isPressed)
                runner.World.Remove(CellUnderMouse(mouse));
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
