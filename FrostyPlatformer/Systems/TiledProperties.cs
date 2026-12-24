#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Läser och skriver "properties" i en banfil: egna värden på banan eller på ett objekt.
    /// Ett värde är ett namn, en sort och själva värdet, precis som Tiled skriver det.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Adapter
    ///
    /// MOTIVERING:
    /// Samlar namnen på ett ställe och håller formatet borta från TiledMapRepository.
    /// Läsningen är förlåtande: ett värde som inte går att förstå räknas som att det saknas.
    /// Annars skulle en egen bana med konstiga värden sluta gå att öppna. De inbyggda
    /// banorna säger själva till om något de behöver saknas, se LevelMap.
    ///
    /// ANVÄNDNING:
    /// TiledMapRepository anropar Read när en bana läses och Write när den sparas.
    /// </remarks>
    internal sealed class TiledProperties
    {
        // På banan
        public const string StageNumber = "stageNumber";
        public const string IsIcy       = "isIcy";
        public const string IsBossArena = "isBossArena";

        // På ett objekt
        public const string CoinId  = "coinId";
        public const string FromCor = "fromCor";
        public const string ToCor   = "toCor";
        public const string TargetX = "targetX";
        public const string TargetY = "targetY";

        // Fälten i Tileds eget format
        private const string ListField  = "properties";
        private const string NameField  = "name";
        private const string TypeField  = "type";
        private const string ValueField = "value";

        private readonly Dictionary<string, JsonElement> _values = new();

        private TiledProperties() { }

        /// <summary>Läser listan. Allt som inte är ett namn med ett värde hoppas över.</summary>
        public static TiledProperties Read(JsonElement list)
        {
            var properties = new TiledProperties();
            if (list.ValueKind != JsonValueKind.Array) return properties;

            foreach (var item in list.EnumerateArray()) properties.TryAdd(item);
            return properties;
        }

        /// <summary>Heltalet med det namnet, eller null om det saknas eller inte är ett heltal.</summary>
        public int? Int(string name)
            => IsNumber(name, out var value) && value.TryGetInt32(out int number) ? number : null;

        /// <summary>Talet med det namnet, eller null om det saknas eller inte är ett rimligt tal.</summary>
        public float? Float(string name)
            => IsNumber(name, out var value) && value.TryGetSingle(out float number) && float.IsFinite(number) ? number : null;

        /// <summary>Sant bara om värdet finns och är true.</summary>
        public bool Bool(string name)
            => _values.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.True;

        /// <summary>
        /// Skriver värdena till banan eller objektet. Null och false skrivs inte, och utan
        /// värden skrivs ingen lista alls, så att en bana utan dem sparas som förut.
        /// </summary>
        public static void Write(JsonObject owner, params (string Name, object? Value)[] values)
        {
            var list = new JsonArray();
            foreach (var (name, value) in values)
                if (ToJson(name, value) is { } item) list.Add(item);

            if (list.Count > 0) owner[ListField] = list;
        }

        private static JsonObject? ToJson(string name, object? value) => value switch
        {
            int number   => ToJson(name, "int",   JsonValue.Create(number)),
            float number => ToJson(name, "float", JsonValue.Create(number)),
            true         => ToJson(name, "bool",  JsonValue.Create(true)),
            _            => null,
        };

        private static JsonObject ToJson(string name, string type, JsonValue value)
            => new() { [NameField] = name, [TypeField] = type, [ValueField] = value };

        private void TryAdd(JsonElement item)
        {
            if (item.ValueKind != JsonValueKind.Object) return;
            try
            {
                if (item.TryGetProperty(NameField, out var name) && name.ValueKind == JsonValueKind.String
                    && item.TryGetProperty(ValueField, out var value))
                    _values[name.GetString()!] = value;
            }
            catch (InvalidOperationException) { } // Trasiga tecken i en text, t.ex. "\ud800".
        }

        private bool IsNumber(string name, out JsonElement value)
            => _values.TryGetValue(name, out value) && value.ValueKind == JsonValueKind.Number;
    }
}
