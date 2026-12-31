using System.Collections.Generic;

namespace Sweetory.Core
{
    // Depo: bantlardan gelen her eşyayı sınırsız kabul eder ve tipine göre sayar. Üretim zincirinin son durağı.
    // Tarifi olmayan bir Building olduğu için World ona özel bir şey yapmaz; bant onu sıradan bina gibi görür.
    public class Storage : Building
    {
        // eşya id → adet
        private readonly Dictionary<string, int> contents = new Dictionary<string, int>();

        public IReadOnlyDictionary<string, int> Contents => contents;

        public Storage(GridPos position, string typeId) : base(position, typeId) { }

        public int GetStoredCount(string itemId) => contents.TryGetValue(itemId, out var n) ? n : 0;

        public override bool CanAccept(string itemId) => true;

        public override bool TryInsert(Item item)
        {
            contents[item.TypeId] = GetStoredCount(item.TypeId) + 1;
            return true;
        }
    }
}
