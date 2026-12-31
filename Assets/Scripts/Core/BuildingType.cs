using System;

namespace Sweetory.Core
{
    // Bina tanımı (veriden gelir): "mill" = flour tarifini çalıştıran bina gibi.
    // Building ise bu tipin dünyaya yerleştirilmiş tek bir örneği.
    public class BuildingType
    {
        public string Id { get; }

        // null olabilir: tarifsiz bina (dekor vb.) hiçbir şey üretmez.
        public Recipe Recipe { get; }

        // true ise bina üretim yapmaz, gelen eşyaları depolar.
        public bool IsStorage { get; }

        public BuildingType(string id, Recipe recipe, bool isStorage = false)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Bina id'si boş olamaz", nameof(id));
            if (isStorage && recipe != null) throw new ArgumentException("Deponun tarifi olamaz", nameof(recipe));

            Id = id;
            Recipe = recipe;
            IsStorage = isStorage;
        }

        public Building CreateAt(GridPos position) =>
            IsStorage ? new Storage(position, Id) : new Building(position, Id, Recipe);
    }
}
