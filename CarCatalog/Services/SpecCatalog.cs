using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CarCatalog.Models;

namespace CarCatalog.Services;

public enum SpecDirection { None, HigherIsBetter, LowerIsBetter }

public record SpecDefinition(string Key, string Label, string? Unit = null, bool ZeroIsEmpty = false, SpecDirection Direction = SpecDirection.None);

public record SpecGroup(string Name, SpecDefinition[] Specs);

public record OptionDefinition(string Key, string Label, string Group);

/// <summary>Русские названия, единицы и порядок характеристик и опций.</summary>
public static class SpecCatalog
{
    public const string OtherGroup = "Прочее";

    public static readonly SpecGroup[] Groups =
    [
        new("Общее",
        [
            new("country", "Страна марки"),
            new("auto_class", "Класс автомобиля"),
            new("doors_count", "Количество дверей"),
            new("seats", "Количество мест", Direction: SpecDirection.HigherIsBetter),
            new("steering_wheel", "Расположение руля"),
        ]),
        new("Двигатель",
        [
            new("engine_type", "Тип двигателя"),
            new("displacement", "Объём двигателя", "см³", true),
            new("power", "Мощность", "л.с.", Direction: SpecDirection.HigherIsBetter),
            new("max_power", "Максимальная мощность", Direction: SpecDirection.HigherIsBetter),
            new("moment", "Максимальный крутящий момент", Direction: SpecDirection.HigherIsBetter),
            new("feeding", "Тип наддува"),
            new("engine_feeding", "Система питания"),
            new("engine_order", "Расположение двигателя"),
            new("cylinders_order", "Расположение цилиндров"),
            new("cylinders_value", "Количество цилиндров", null, true),
            new("valves", "Клапанов на цилиндр"),
            new("valvetrain", "ГРМ"),
            new("valvetrain_drive", "Привод ГРМ"),
            new("compression", "Степень сжатия"),
            new("diameter", "Диаметр цилиндра и ход поршня", "мм"),
            new("engine_list", "Код двигателя"),
            new("engine_list1", "Модель двигателя"),
        ]),
        new("Трансмиссия",
        [
            new("transmission", "Коробка передач"),
            new("gear_value", "Количество передач"),
            new("gear_type", "Привод"),
        ]),
        new("Динамика и расход",
        [
            new("max_speed", "Максимальная скорость", "км/ч", Direction: SpecDirection.HigherIsBetter),
            new("acceleration", "Разгон до 100 км/ч", "с", Direction: SpecDirection.LowerIsBetter),
            new("consumption", "Расход: город / трасса / смешанный", "л/100 км"),
            new("consumption_mixed", "Расход в смешанном цикле", "л/100 км", Direction: SpecDirection.LowerIsBetter),
            new("consumption_calc", "Методика расчёта расхода"),
            new("petrol_type", "Марка топлива"),
            new("emission_euro_class", "Экологический класс"),
            new("fuel_emission", "Выбросы CO₂", "г/км", Direction: SpecDirection.LowerIsBetter),
        ]),
        new("Батарея и зарядка",
        [
            new("battery_capacity", "Ёмкость батареи", "кВт⋅ч", Direction: SpecDirection.HigherIsBetter),
            new("battery_capacity_useful", "Доступная ёмкость батареи", "кВт⋅ч", Direction: SpecDirection.HigherIsBetter),
            new("ev_battery_type", "Тип батареи"),
            new("electric_range", "Запас хода на электричестве", "км", Direction: SpecDirection.HigherIsBetter),
            new("total_range", "Общий запас хода", "км", Direction: SpecDirection.HigherIsBetter),
            new("consumption_kwt", "Расход энергии", "кВт⋅ч/100 км", Direction: SpecDirection.LowerIsBetter),
            new("max_power_in", "Максимальная мощность зарядки", "кВт", Direction: SpecDirection.HigherIsBetter),
            new("quickcharge_time", "Время быстрой зарядки", "мин", Direction: SpecDirection.LowerIsBetter),
            new("quickcharge_description", "Условия быстрой зарядки"),
            new("charging_port_types", "Разъёмы для зарядки"),
        ]),
        new("Размеры и масса",
        [
            new("body_size", "Длина", "мм"),
            new("width", "Ширина", "мм"),
            new("height", "Высота", "мм"),
            new("wheel_base", "Колёсная база", "мм"),
            new("clearance", "Клиренс", "мм", Direction: SpecDirection.HigherIsBetter),
            new("front_wheel_base", "Ширина передней колеи", "мм"),
            new("back_wheel_base", "Ширина задней колеи", "мм"),
            new("boot_volume", "Объём багажника, мин/макс", "л", Direction: SpecDirection.HigherIsBetter),
            new("tank_volume", "Объём топливного бака", "л", Direction: SpecDirection.HigherIsBetter),
            new("weight", "Снаряжённая масса", "кг", Direction: SpecDirection.LowerIsBetter),
            new("full_weight", "Полная масса", "кг"),
        ]),
        new("Подвеска, тормоза, колёса",
        [
            new("front_suspension", "Передняя подвеска"),
            new("back_suspension", "Задняя подвеска"),
            new("front_brake", "Передние тормоза"),
            new("back_brake", "Задние тормоза"),
            new("origin_tires_size", "Размер шин"),
            new("disk_size", "Размер дисков"),
            new("landing_wheels_size", "Сверловка", "мм"),
        ]),
    ];

    public static readonly OptionDefinition[] Options = LoadOptions();

    private static readonly Dictionary<string, SpecDefinition> SpecsByKey = Groups.SelectMany(g => g.Specs).ToDictionary(s => s.Key);
    private static readonly Dictionary<string, OptionDefinition> OptionsByKey = Options.ToDictionary(o => o.Key);
    private static readonly HashSet<string> KnownSpecs = SpecsByKey.Keys.ToHashSet();
    private static readonly HashSet<string> KnownOptions = OptionsByKey.Keys.ToHashSet();
    private static readonly Regex RangePattern = new(@"^\s*(\d+(?:[.,]\d+)?)\s*(?:[-–/]\s*(\d+(?:[.,]\d+)?))?", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> BodyTypes = new()
    {
        ["SEDAN"] = "Седан",
        ["SEDAN_2_DOORS"] = "Седан 2 дв.",
        ["SEDAN_HARDTOP"] = "Седан-хардтоп",
        ["ALLROAD"] = "Внедорожник",
        ["ALLROAD_3_DOORS"] = "Внедорожник 3 дв.",
        ["ALLROAD_5_DOORS"] = "Внедорожник 5 дв.",
        ["ALLROAD_OPEN"] = "Внедорожник открытый",
        ["COUPE"] = "Купе",
        ["COUPE_HARDTOP"] = "Купе-хардтоп",
        ["WAGON"] = "Универсал",
        ["WAGON_3_DOORS"] = "Универсал 3 дв.",
        ["WAGON_5_DOORS"] = "Универсал 5 дв.",
        ["CABRIO"] = "Кабриолет",
        ["HATCHBACK"] = "Хэтчбек",
        ["HATCHBACK_3_DOORS"] = "Хэтчбек 3 дв.",
        ["HATCHBACK_4_DOORS"] = "Хэтчбек 4 дв.",
        ["HATCHBACK_5_DOORS"] = "Хэтчбек 5 дв.",
        ["ROADSTER"] = "Родстер",
        ["FASTBACK"] = "Фастбек",
        ["LIFTBACK"] = "Лифтбек",
        ["TARGA"] = "Тарга",
        ["SPEEDSTER"] = "Спидстер",
        ["LIMOUSINE"] = "Лимузин",
        ["COMPACTVAN"] = "Компактвэн",
        ["MINIVAN"] = "Минивэн",
        ["MICROVAN"] = "Микровэн",
        ["VAN"] = "Фургон",
        ["PICKUP_ONE"] = "Пикап, одинарная кабина",
        ["PICKUP_ONE_HALF"] = "Пикап, полуторная кабина",
        ["PICKUP_TWO"] = "Пикап, двойная кабина",
    };

    public static string BodyTypeLabel(string code) => BodyTypes.GetValueOrDefault(code, code);

    /// <summary>Все группы; ключи, которых нет в справочнике, попадают в «Прочее» под своим именем.</summary>
    public static IEnumerable<SpecGroup> GroupsFor(IEnumerable<string> keys)
    {
        var unknown = keys.Where(k => !KnownSpecs.Contains(k)).Distinct().Order()
            .Select(k => new SpecDefinition(k, k)).ToArray();
        return unknown.Length == 0 ? Groups : Groups.Append(new SpecGroup(OtherGroup, unknown));
    }

    public static IEnumerable<IGrouping<string, OptionDefinition>> OptionsFor(IEnumerable<string> keys)
    {
        var present = keys.ToHashSet();
        return Options.Where(o => present.Contains(o.Key))
            .Concat(present.Where(k => !KnownOptions.Contains(k)).Order().Select(k => new OptionDefinition(k, k, OtherGroup)))
            .GroupBy(o => o.Group);
    }

    public static string SpecLabel(string key) => SpecsByKey.TryGetValue(key, out var spec) ? spec.Label : key;

    public static string OptionLabel(string key) => OptionsByKey.TryGetValue(key, out var opt) ? opt.Label : key;

    public static bool TryParseRange(JsonElement value, out double min, out double max)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var n))
        {
            min = max = n;
            return true;
        }
        return TryParseRange(RawValue(value), out min, out max);
    }

    public static bool TryParseRange(string? text, out double min, out double max)
    {
        min = max = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var match = RangePattern.Match(text);
        if (!match.Success) return false;
        if (!double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var first))
            return false;
        if (match.Groups[2].Success &&
            double.TryParse(match.Groups[2].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var second))
        {
            min = Math.Min(first, second);
            max = Math.Max(first, second);
            return true;
        }
        min = max = first;
        return true;
    }

    public static bool MatchesSpecRange(JsonElement root, string key, double? from, double? to)
    {
        if (from is null && to is null) return true;
        if (!root.TryGetProperty(key, out var val)) return false;
        if (!TryParseRange(val, out var min, out var max)) return false;
        if (from is not null && max < from.Value) return false;
        if (to is not null && min > to.Value) return false;
        return true;
    }

    public static IReadOnlyList<bool>? BestFlags(SpecDefinition spec, IReadOnlyList<Dictionary<string, JsonElement>> specsList)
    {
        if (spec.Direction == SpecDirection.None) return null;
        var nums = specsList.Select(v =>
        {
            if (!v.TryGetValue(spec.Key, out var el)) return (double?)null;
            if (!TryParseRange(el, out var min, out var max)) return null;
            if (spec.ZeroIsEmpty && min == 0 && max == 0) return null;
            return spec.Direction == SpecDirection.HigherIsBetter ? max : min;
        }).ToList();
        return BestFlags(nums, spec.Direction);
    }

    public static IReadOnlyList<bool>? BestFlags(IReadOnlyList<double?> values, SpecDirection direction)
    {
        if (direction == SpecDirection.None) return null;
        var present = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        if (present.Count < 2) return null;
        var best = direction == SpecDirection.HigherIsBetter ? present.Max() : present.Min();
        var worst = direction == SpecDirection.HigherIsBetter ? present.Min() : present.Max();
        if (Math.Abs(best - worst) < 1e-9) return null;
        return values.Select(v => v.HasValue && Math.Abs(v.Value - best) < 1e-9).ToList();
    }

    public static string? RawValue(JsonElement value)
    {
        var text = value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDecimal(out var n) => n.ToString("0.###", CultureInfo.InvariantCulture),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(e => e.ToString())),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => value.ToString(),
        };
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    public static string? RawValue(SpecDefinition spec, IReadOnlyDictionary<string, JsonElement> values)
    {
        if (!values.TryGetValue(spec.Key, out var value)) return null;
        var raw = RawValue(value);
        if (raw is null || (spec.ZeroIsEmpty && raw == "0")) return null;
        return raw;
    }

    public static string FormatRawValue(string key, string rawValue)
    {
        var text = rawValue switch
        {
            "true" => "да",
            "false" => "нет",
            _ when decimal.TryParse(rawValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) => n.ToString("0.###"),
            _ => rawValue,
        };
        return SpecsByKey.TryGetValue(key, out var spec) && spec.Unit is not null ? $"{text} {spec.Unit}" : text;
    }

    public static bool MatchesSpec(string specsJson, string key, string expected)
    {
        using var doc = JsonDocument.Parse(specsJson);
        if (!doc.RootElement.TryGetProperty(key, out var val)) return false;
        var raw = RawValue(val);
        return raw is not null && string.Equals(raw, expected, StringComparison.OrdinalIgnoreCase);
    }

    public static string? Format(SpecDefinition spec, IReadOnlyDictionary<string, JsonElement> values)
    {
        if (!values.TryGetValue(spec.Key, out var value)) return null;
        var text = value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDecimal(out var n) => n.ToString("0.###"),
            JsonValueKind.True => "да",
            JsonValueKind.False => "нет",
            JsonValueKind.Array => string.Join(", ", value.EnumerateArray()),
            _ => value.ToString(),
        };
        if (string.IsNullOrWhiteSpace(text) || (spec.ZeroIsEmpty && text == "0")) return null;
        return spec.Unit is null ? text : $"{text} {spec.Unit}";
    }

    public static Dictionary<string, JsonElement> ReadSpecs(this Car car) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(car.SpecsJson)!;

    public static List<string> ReadOptions(this Car car) =>
        JsonSerializer.Deserialize<List<string>>(car.OptionsJson)!;

    private static OptionDefinition[] LoadOptions()
    {
        using var stream = typeof(SpecCatalog).Assembly.GetManifestResourceStream("options.json")!;
        return JsonSerializer.Deserialize<OptionDefinition[]>(stream, JsonSerializerOptions.Web)!;
    }
}
