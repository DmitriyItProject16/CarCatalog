using System.Globalization;
using System.Text.Json;
using CarCatalog.Models;

namespace CarCatalog.Services;

public record SpecDefinition(string Key, string Label, string? Unit = null, bool ZeroIsEmpty = false);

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
            new("seats", "Количество мест"),
            new("steering_wheel", "Расположение руля"),
        ]),
        new("Двигатель",
        [
            new("engine_type", "Тип двигателя"),
            new("displacement", "Объём двигателя", "см³", true),
            new("power", "Мощность", "л.с."),
            new("max_power", "Максимальная мощность"),
            new("moment", "Максимальный крутящий момент"),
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
            new("max_speed", "Максимальная скорость", "км/ч"),
            new("acceleration", "Разгон до 100 км/ч", "с"),
            new("consumption", "Расход: город / трасса / смешанный", "л/100 км"),
            new("consumption_mixed", "Расход в смешанном цикле", "л/100 км"),
            new("consumption_calc", "Методика расчёта расхода"),
            new("petrol_type", "Марка топлива"),
            new("emission_euro_class", "Экологический класс"),
            new("fuel_emission", "Выбросы CO₂", "г/км"),
        ]),
        new("Батарея и зарядка",
        [
            new("battery_capacity", "Ёмкость батареи", "кВт⋅ч"),
            new("battery_capacity_useful", "Доступная ёмкость батареи", "кВт⋅ч"),
            new("ev_battery_type", "Тип батареи"),
            new("electric_range", "Запас хода на электричестве", "км"),
            new("total_range", "Общий запас хода", "км"),
            new("consumption_kwt", "Расход энергии", "кВт⋅ч/100 км"),
            new("max_power_in", "Максимальная мощность зарядки", "кВт"),
            new("quickcharge_time", "Время быстрой зарядки", "мин"),
            new("quickcharge_description", "Условия быстрой зарядки"),
            new("charging_port_types", "Разъёмы для зарядки"),
        ]),
        new("Размеры и масса",
        [
            new("body_size", "Длина", "мм"),
            new("width", "Ширина", "мм"),
            new("height", "Высота", "мм"),
            new("wheel_base", "Колёсная база", "мм"),
            new("clearance", "Клиренс", "мм"),
            new("front_wheel_base", "Ширина передней колеи", "мм"),
            new("back_wheel_base", "Ширина задней колеи", "мм"),
            new("boot_volume", "Объём багажника, мин/макс", "л"),
            new("tank_volume", "Объём топливного бака", "л"),
            new("weight", "Снаряжённая масса", "кг"),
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
    private static readonly HashSet<string> KnownSpecs = SpecsByKey.Keys.ToHashSet();
    private static readonly HashSet<string> KnownOptions = Options.Select(o => o.Key).ToHashSet();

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
