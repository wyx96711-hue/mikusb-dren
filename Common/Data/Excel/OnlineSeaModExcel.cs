using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MikuSB.Data.Excel;

/// <summary>
/// 激浪联航 (OnlineSea) 战备表 (online/Sea/onlinesea_mod.json). The client reads the same row
/// through OnlineSea.GetModConfig(nId): UnlockType is [kind, value, ...] where kind 1 = cost,
/// 2 = battle-pass level, 3 = buy for value units of the online activity's 战备币 (CustomData[4]).
/// </summary>
[ResourceEntity("online/Sea/onlinesea_mod.json")]
public class OnlineSeaModExcel : ExcelResource
{
    [JsonProperty("Id")] public uint Id { get; set; }
    [JsonProperty("Name")] public string? Name { get; set; }
    [JsonProperty("UnlockType")] public JArray? UnlockType { get; set; }
    [JsonProperty("Cost")] public JToken? CostRaw { get; set; }
    [JsonProperty("MaxLevel")] public JToken? MaxLevelRaw { get; set; }
    [JsonProperty("ModType")] public JToken? ModTypeRaw { get; set; }

    [JsonIgnore] public uint UnlockKind => ReadAt(UnlockType, 0);
    [JsonIgnore] public uint UnlockValue => ReadAt(UnlockType, 1);

    public override uint GetId() => Id;

    public override void Loaded() => GameData.OnlineSeaModData[Id] = this;

    internal static uint ReadUInt(JToken? token) => token?.Type switch
    {
        JTokenType.Integer => (uint)Math.Clamp(token.Value<long>(), 0, uint.MaxValue),
        JTokenType.Float => (uint)Math.Clamp((long)Math.Floor(token.Value<double>()), 0, uint.MaxValue),
        JTokenType.String when uint.TryParse(token.Value<string>()?.Trim(), out var v) => v,
        _ => 0
    };

    private static uint ReadAt(JArray? array, int index) =>
        array is { Count: > 0 } && index < array.Count ? ReadUInt(array[index]) : 0;
}
