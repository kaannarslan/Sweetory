using System.Collections.Generic;
using System.Text;
using Sweetory.Core;
using UnityEngine;

namespace Sweetory.Game
{
    // Sol üst köşede tüm depolardaki eşyaların toplamını yazar.
    public class StorageHud : MonoBehaviour
    {
        [SerializeField] private GameRunner runner;
        [SerializeField, Min(8)] private int fontSize = 22;

        private readonly SortedDictionary<string, int> totals = new SortedDictionary<string, int>();
        private readonly StringBuilder text = new StringBuilder();
        private GUIStyle style;

        private void Start()
        {
            if (runner == null) runner = GetComponent<GameRunner>();
        }

        // OnGUI: Unity'nin en basit yazı/arayüz yöntemi (IMGUI); sahnede ayrı nesne gerektirmez.
        // Geçici çözüm: gerçek arayüze geçince bu sınıf değişecek, Core etkilenmeyecek.
        private void OnGUI()
        {
            if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft };
            style.fontSize = fontSize;

            var content = new GUIContent(BuildText());
            GUI.Box(new Rect(new Vector2(10, 10), style.CalcSize(content)), content, style);
        }

        private string BuildText()
        {
            totals.Clear();
            foreach (var building in runner.World.Buildings)
            {
                if (building is not Storage storage) continue;
                foreach (var pair in storage.Contents)
                    totals[pair.Key] = (totals.TryGetValue(pair.Key, out var n) ? n : 0) + pair.Value;
            }

            text.Clear().Append("Depo");
            if (totals.Count == 0) text.Append(": boş");
            foreach (var pair in totals)
                text.Append('\n').Append(pair.Key).Append(": ").Append(pair.Value);
            return text.ToString();
        }
    }
}
